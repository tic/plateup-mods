using System.Collections.Generic;
using FoodTruckFrenzy.Hatch;
using FoodTruckFrenzy.Lines;
using FoodTruckFrenzy.Recipes;
using Kitchen;
using KitchenData;
using KitchenLib.DevUI;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // Tab in KitchenLib's DevUI (Ctrl+Shift+T). In HQ: choose each truck's dish for the next dev match. During an FTF
    // match (host only): drive the reputation rules by hand, bring a customer to a truck's line, and see each truck's
    // crew, line, both patience bars, window and served/lost counts, and the recipe pool.
    public class FtfDevMenu : BaseUI
    {
        private readonly Dictionary<int, string> _typed = new Dictionary<int, string>();
        private string _status = "";
        private string _recipes = "";
        private List<Dish> _pool;

        public FtfDevMenu()
        {
            ButtonName = "Food Truck Frenzy";
        }

        public override void Setup()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            DevDishes();
            GUILayout.Label("Host only, during an FTF match ('Next run is an FTF match (dev)' on when the run started).");
            if (GUILayout.Button("Refresh truck status"))
            {
                _status = Describe(em);
            }
            foreach (KeyValuePair<int, Entity> truck in Trucks(em))
            {
                int i = truck.Key;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Truck {i}");
                if (GUILayout.Button("Served (+)"))
                {
                    Fire(em, new CFtfServedEvent { Truck = i });
                }
                // The reputation side of a lost customer only; nobody moves.
                if (GUILayout.Button($"Customer lost (-{FtfConfig.CustomerLostPenalty})"))
                {
                    Fire(em, new CFtfCustomerLostEvent { Truck = i, TransferredIn = false, MovedTo = -1 });
                }
                if (GUILayout.Button($"Transferred customer lost (-{FtfConfig.TransferredCustomerLostPenalty})"))
                {
                    Fire(em, new CFtfCustomerLostEvent { Truck = i, TransferredIn = true, MovedTo = -1 });
                }
                // Picked up by CustomerArrivals on its next update: only during the day, before closing, for a running truck.
                if (GUILayout.Button("Bring a customer"))
                {
                    Fire(em, new CFtfBringCustomerRequest { Truck = i });
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label("  Reputation");
                _typed.TryGetValue(i, out string typed);
                _typed[i] = GUILayout.TextField(typed ?? "", GUILayout.Width(50));
                if (GUILayout.Button("Set") && int.TryParse(_typed[i], out int value))
                {
                    SetReputation(em, truck.Value, i, value);
                }
                if (GUILayout.Button("+10"))
                {
                    SetReputation(em, truck.Value, i, Reputation(em, truck.Value) + 10);
                }
                if (GUILayout.Button("-10"))
                {
                    SetReputation(em, truck.Value, i, Reputation(em, truck.Value) - 10);
                }
                if (GUILayout.Button("Eliminate"))
                {
                    SetReputation(em, truck.Value, i, 0);
                }
                if (GUILayout.Button("Money +50"))
                {
                    Economy.TruckMoney.Set(em, i, Economy.TruckMoney.Get(em, i) + 50);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Label(_status);
            if (GUILayout.Button("List recipe pool"))
            {
                List<string> lines = new List<string>();
                foreach (Dish dish in Pool())
                {
                    lines.Add($"{dish.Difficulty}* {dish.Name} ({dish.ID})");
                }
                _recipes = string.Join("\n", lines);
                Debug.Log("[FTF] Recipe pool:\n" + _recipes);
            }
            GUILayout.Label(_recipes);
        }

        // Each truck's dish for the next dev match (FtfConfig.DevDish, read by StartDevMatch when the run starts), cycling
        // through "the run's dish" and the recipe pool. Lets one dev match have different dishes per truck to test the
        // per-truck menu filter without the lobby.
        private void DevDishes()
        {
            GUILayout.Label("Dev match dishes (set in HQ before starting the run):");
            for (int i = 0; i < FtfConfig.DevDishSlots; i++)
            {
                int current = FtfConfig.DevDish(i);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"  Truck {i}: {DishName(current)}");
                if (GUILayout.Button("Next dish"))
                {
                    List<Dish> pool = Pool();
                    int at = pool.FindIndex(d => d.ID == current);
                    int next = at + 1 < pool.Count ? pool[at + 1].ID : 0;
                    FtfConfig.SetDevDish(i, next);
                    Debug.Log($"[FTF] Dev: truck {i}'s dish for the next dev match is {DishName(next)}");
                }
                if (GUILayout.Button("Run's dish"))
                {
                    FtfConfig.SetDevDish(i, 0);
                }
                GUILayout.EndHorizontal();
            }
        }

        private List<Dish> Pool() => _pool ??= RecipePool.Build();

        private static string DishName(int dish)
        {
            if (dish == 0)
            {
                return "the run's dish";
            }
            return GameData.Main.TryGet(dish, out Dish d) ? $"{d.Name} ({d.Difficulty}*, {dish})" : $"unknown dish {dish}";
        }

        private static void Fire<T>(EntityManager em, T data) where T : struct, IComponentData
        {
            Entity e = em.CreateEntity();
            em.AddComponentData(e, data);
        }

        private static int Reputation(EntityManager em, Entity truck) =>
            em.HasComponent<CFtfReputation>(truck) ? em.GetComponentData<CFtfReputation>(truck).Value : 0;

        // Same as the reputation buttons, by truck index, for tests (the test harness's "call" command): false if there is
        // no such truck or it is already eliminated.
        public static bool SetReputation(int truck, int value)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity e = FtfTrucks.Find(em, truck);
            if (e == Entity.Null || em.HasComponent<CFtfEliminated>(e))
            {
                return false;
            }
            SetReputation(em, e, truck, value);
            return true;
        }

        // Test hook (the harness's "call"): dismisses every open popup the way its view would (CPopup.Dismiss, which vanilla
        // DestroyDismissedPopups acts on). Vanilla's end-of-day summary pauses the game until a player closes it from the
        // UI, which scripted players can't. In an FTF match it never opens (SkipEndOfDaySummary), so FTF scenarios assert
        // that instead; this is for normal runs. Returns how many were dismissed.
        public static int DismissPopups()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<CPopup>());
            using NativeArray<Entity> popups = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in popups)
            {
                CPopup popup = em.GetComponentData<CPopup>(e);
                popup.Dismiss = true;
                em.SetComponentData(e, popup);
            }
            Debug.Log($"[FTF] Dev: dismissed {popups.Length} popups");
            return popups.Length;
        }

        // Clamped like the rules clamp it. 0 eliminates the truck on the next frame (ApplyReputationEvents).
        private static void SetReputation(EntityManager em, Entity truck, int index, int value)
        {
            if (!em.Exists(truck) || !em.HasComponent<CFtfReputation>(truck) || em.HasComponent<CFtfEliminated>(truck))
            {
                return;
            }
            value = Mathf.Clamp(value, 0, FtfConfig.MaxReputation);
            CFtfReputation rep = em.GetComponentData<CFtfReputation>(truck);
            rep.Value = value;
            em.SetComponentData(truck, rep);
            Debug.Log($"[FTF] Dev: truck {index} reputation set to {value}");
        }

        // Truck entities by index, for whichever match is loaded (none outside a match).
        private static SortedDictionary<int, Entity> Trucks(EntityManager em)
        {
            var result = new SortedDictionary<int, Entity>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfTruck>(), ComponentType.ReadOnly<CFtfReputation>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                result[em.GetComponentData<CFtfTruck>(e).Index] = e;
            }
            return result;
        }

        private static string Describe(EntityManager em)
        {
            using EntityQuery matchQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SFtfMatch>());
            if (matchQuery.CalculateEntityCount() != 1)
            {
                return "No FTF match running";
            }
            SFtfMatch match = matchQuery.GetSingleton<SFtfMatch>();
            int day = 0;
            using (EntityQuery dayQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SDay>()))
            {
                if (dayQuery.CalculateEntityCount() == 1)
                {
                    day = dayQuery.GetSingleton<SDay>().Day;
                }
            }
            var crews = new Dictionary<int, List<string>>();
            using (EntityQuery players = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CFtfCrew>()))
            using (NativeArray<Entity> playerEntities = players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity p in playerEntities)
                {
                    CFtfCrew crew = em.GetComponentData<CFtfCrew>(p);
                    if (crew.MatchId != match.MatchId)
                    {
                        continue;
                    }
                    CPlayer player = em.GetComponentData<CPlayer>(p);
                    if (!crews.TryGetValue(crew.Truck, out List<string> list))
                    {
                        list = new List<string>();
                        crews[crew.Truck] = list;
                    }
                    list.Add($"player {player.ID} (index {player.Index})");
                }
            }
            string phase = FtfPhases.TryGet(em, out SFtfPhase ph) ? $"{ph.Phase} (day {ph.Day}, {ph.Remaining:0}s left)" : "no phase yet";
            List<string> lines = new List<string>
            {
                (match.Ended ? $"Match over, winner {match.Winner}" : "Match running") + $", day {day} of {match.FinalDay}"
                    + $"{(match.SuddenDeath ? ", sudden death" : "")}, phase {phase}",
            };
            foreach (KeyValuePair<int, Entity> truck in Trucks(em))
            {
                Entity e = truck.Value;
                int rep = em.GetComponentData<CFtfReputation>(e).Value;
                int dish = em.GetComponentData<CFtfTruck>(e).Dish;
                string state = em.HasComponent<CFtfEliminated>(e) ? " (eliminated)" : FtfTrucks.IsCrewed(em, e) ? "" : " (uncrewed, inert)";
                string crew = crews.TryGetValue(truck.Key, out List<string> list) ? string.Join(", ", list) : "nobody";
                lines.Add($"Truck {truck.Key}: {rep} rep{state}, dish {DishName(dish)}, customer weight {FtfLines.CustomerWeight(em, truck.Key):0.00}, reward x{FtfHandicap.RewardFactor(em, truck.Key):0.##}, money {Economy.TruckMoney.Get(em, truck.Key)} (reroll {Economy.TruckMoney.RerollCost(em, truck.Key)}), crew: {crew}");
                CFtfLine line = em.HasComponent<CFtfLine>(e) ? em.GetComponentData<CFtfLine>(e) : default;
                bool today = line.CountedDay == day;
                lines.Add($"  line {FtfLines.Length(em, truck.Key)} (window + {line.Length} waiting),"
                    + $" window bar {WindowBar(em, truck.Key, e)}, line bar {(line.BarRunning ? $"{line.BarRemaining * FtfPatience.LineSeconds(em, e):0}s of {FtfPatience.LineSeconds(em, e):0}s" : "idle")}");
                lines.Add($"  served {(today ? line.ServedToday : 0)} today / {line.ServedTotal} match, lost {(today ? line.LostToday : 0)} today / {line.LostTotal} match");
                lines.Add($"  window: {FtfWindow.Describe(em, truck.Key)}");
            }
            return string.Join("\n", lines);
        }

        // Seconds left on the window customer's bar, as a share of FtfPatience.WindowSeconds (ignores table modifiers
        // and dish time bonuses).
        private static string WindowBar(EntityManager em, int index, Entity truck)
        {
            Entity group = FtfWindow.Customer(em, index);
            if (group == Entity.Null || !em.HasComponent<CPatience>(group))
            {
                return "none";
            }
            CPatience patience = em.GetComponentData<CPatience>(group);
            if (!patience.Active)
            {
                return "not running yet";
            }
            float seconds = FtfPatience.WindowSeconds(em, truck);
            return $"{patience.RemainingTime * seconds:0}s of {seconds:0}s ({patience.Reason})";
        }
    }
}
