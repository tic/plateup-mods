using System.Collections.Generic;
using RollingRivals.Cards;
using RollingRivals.Hatch;
using RollingRivals.Lines;
using RollingRivals.Recipes;
using Kitchen;
using KitchenData;
using KitchenLib.DevUI;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Tab in KitchenLib's DevUI (Ctrl+Shift+T). In HQ: choose each truck's dish for the next dev match. During an RR
    // match (host only): drive the reputation rules by hand, bring a customer to a truck's line, and see each truck's
    // crew, line, both patience bars, window and served/lost counts, and the recipe pool.
    public class RrDevMenu : BaseUI
    {
        private readonly Dictionary<int, string> _typed = new Dictionary<int, string>();
        private string _status = "";
        private string _recipes = "";
        private List<Dish> _pool;
        private string _action = "";

        public RrDevMenu()
        {
            ButtonName = "Rolling Rivals";
        }

        public override void Setup()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            DevDishes();
            GUILayout.Label("Host only, during an RR match ('Next run is an RR match (dev)' on when the run started).");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(RrDevStats.Shown ? "Hide dev stats panel" : "Show dev stats panel"))
            {
                RrDevStats.Shown = !RrDevStats.Shown;
            }
            if (GUILayout.Button("Collapse trucks"))
            {
                for (int t = 0; t < Lot.RrLot.MaxTrucks; t++)
                {
                    RrDevStats.Collapsed.Add($"Truck {t}");
                }
            }
            if (GUILayout.Button("Expand all"))
            {
                RrDevStats.Collapsed.Clear();
            }
            GUILayout.EndHorizontal();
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
                    Fire(em, new CRrServedEvent { Truck = i });
                }
                // The reputation side of a lost customer only; nobody moves.
                if (GUILayout.Button($"Customer lost (-{RrConfig.CustomerLostPenalty})"))
                {
                    Fire(em, new CRrCustomerLostEvent { Truck = i, TransferredIn = false, MovedTo = -1 });
                }
                if (GUILayout.Button($"Transferred customer lost (-{RrConfig.TransferredCustomerLostPenalty})"))
                {
                    Fire(em, new CRrCustomerLostEvent { Truck = i, TransferredIn = true, MovedTo = -1 });
                }
                // Picked up by CustomerArrivals on its next update: only during the day, before closing, for a running truck.
                if (GUILayout.Button("Bring a customer"))
                {
                    Fire(em, new CRrBringCustomerRequest { Truck = i });
                }
                GUILayout.EndHorizontal();

                // The window customer, through the normal serve / walk-away paths (RrDevActions).
                GUILayout.BeginHorizontal();
                GUILayout.Label("  Window customer");
                if (GUILayout.Button("Served (pays)"))
                {
                    _action = RrDevActions.ServeWindow(i);
                }
                if (GUILayout.Button("Failed (walks away)"))
                {
                    _action = RrDevActions.FailWindow(i);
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
            if (GUILayout.Button("End the day now (customers leave without a reputation change; not in sudden death)"))
            {
                _action = RrDevActions.EndDay();
            }
            CardPicker(em);
            if (_action.Length > 0)
            {
                GUILayout.Label("Last action: " + _action);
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
                Debug.Log("[RR] Recipe pool:\n" + _recipes);
            }
            GUILayout.Label(_recipes);
        }

        // Each truck's dish for the next dev match (RrConfig.DevDish, read by StartDevMatch when the run starts), cycling
        // through "the run's dish" and the recipe pool. Lets one dev match have different dishes per truck to test the
        // per-truck menu filter without the lobby.
        private void DevDishes()
        {
            GUILayout.Label("Dev match dishes (set in HQ before starting the run):");
            for (int i = 0; i < RrConfig.DevDishSlots; i++)
            {
                int current = RrConfig.DevDish(i);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"  Truck {i}: {DishName(current)}");
                if (GUILayout.Button("Next dish"))
                {
                    List<Dish> pool = Pool();
                    int at = pool.FindIndex(d => d.ID == current);
                    int next = at + 1 < pool.Count ? pool[at + 1].ID : 0;
                    RrConfig.SetDevDish(i, next);
                    Debug.Log($"[RR] Dev: truck {i}'s dish for the next dev match is {DishName(next)}");
                }
                if (GUILayout.Button("Run's dish"))
                {
                    RrConfig.SetDevDish(i, 0);
                }
                GUILayout.EndHorizontal();
            }
        }

        // The run's cards, live (RrDevActions): the cards in play with a remove button each, every card with an add button
        // (repeats and conflicts allowed; '*' marks a card that conflicts), and devCards for the next match.
        private void CardPicker(EntityManager em)
        {
            List<RrCard> inPlay = RrCardDraws.Cards(em);
            GUILayout.Label($"Cards in play ({inPlay.Count}); effects: {RrCardEffects.Describe()}");
            List<string> lines = RrDevActions.InPlayLines(em);
            for (int i = 0; i < inPlay.Count; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + lines[i]);
                if (GUILayout.Button("Remove", GUILayout.Width(70)))
                {
                    _action = RrDevActions.RemoveCard(inPlay[i].ToString());
                }
                GUILayout.EndHorizontal();
            }
            if (lines.Exists(l => l.StartsWith("*")))
            {
                GUILayout.Label("WARNING " + RrDevActions.ConflictWarning);
            }
            GUILayout.Label("Add a card to this match now ('*' = conflicts with a card in play):");
            int col = 0;
            foreach (RrCardDef def in RrCards.All)
            {
                if (col == 0)
                {
                    GUILayout.BeginHorizontal();
                }
                string star = RrDevActions.Conflicts(def.Card, inPlay) ? "* " : "";
                if (GUILayout.Button($"{star}{def.Name} ({def.Difficulty.ToString().Substring(0, 1)})"))
                {
                    _action = RrDevActions.AddCard(def.Card.ToString());
                }
                if (++col == 3)
                {
                    GUILayout.EndHorizontal();
                    col = 0;
                }
            }
            if (col != 0)
            {
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Remove all cards"))
            {
                _action = RrDevActions.ClearCards();
            }
            if (GUILayout.Button("Next match starts with these cards"))
            {
                _action = RrDevActions.SaveCardsForNextMatch();
            }
            if (GUILayout.Button("Clear devCards"))
            {
                _action = RrDevActions.ClearDevCards();
            }
            GUILayout.EndHorizontal();
            GUILayout.Label($"devCards (next match): {(RrConfig.DevCards.Length == 0 ? "none" : RrConfig.DevCards)}");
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
            em.HasComponent<CRrReputation>(truck) ? em.GetComponentData<CRrReputation>(truck).Value : 0;

        // Same as the reputation buttons, by truck index, for tests (MechChef's "call" command): false if there is
        // no such truck or it is already eliminated.
        public static bool SetReputation(int truck, int value)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity e = RrTrucks.Find(em, truck);
            if (e == Entity.Null || em.HasComponent<CRrEliminated>(e))
            {
                return false;
            }
            SetReputation(em, e, truck, value);
            return true;
        }

        // Test hook (the harness's "call"): dismisses every open popup the way its view would (CPopup.Dismiss, which vanilla
        // DestroyDismissedPopups acts on). Vanilla's end-of-day summary pauses the game until a player closes it from the
        // UI, which scripted players can't. In an RR match it never opens (SkipEndOfDaySummary), so RR scenarios assert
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
            Debug.Log($"[RR] Dev: dismissed {popups.Length} popups");
            return popups.Length;
        }

        // Clamped like the rules clamp it. 0 eliminates the truck on the next frame (ApplyReputationEvents).
        private static void SetReputation(EntityManager em, Entity truck, int index, int value)
        {
            if (!em.Exists(truck) || !em.HasComponent<CRrReputation>(truck) || em.HasComponent<CRrEliminated>(truck))
            {
                return;
            }
            value = Mathf.Clamp(value, 0, RrConfig.MaxReputation);
            CRrReputation rep = em.GetComponentData<CRrReputation>(truck);
            rep.Value = value;
            em.SetComponentData(truck, rep);
            Debug.Log($"[RR] Dev: truck {index} reputation set to {value}");
        }

        // Truck entities by index, for whichever match is loaded (none outside a match).
        private static SortedDictionary<int, Entity> Trucks(EntityManager em)
        {
            var result = new SortedDictionary<int, Entity>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CRrTruck>(), ComponentType.ReadOnly<CRrReputation>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                result[em.GetComponentData<CRrTruck>(e).Index] = e;
            }
            return result;
        }

        private static string Describe(EntityManager em)
        {
            using EntityQuery matchQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SRrMatch>());
            if (matchQuery.CalculateEntityCount() != 1)
            {
                return "No RR match running";
            }
            SRrMatch match = matchQuery.GetSingleton<SRrMatch>();
            int day = 0;
            using (EntityQuery dayQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SDay>()))
            {
                if (dayQuery.CalculateEntityCount() == 1)
                {
                    day = dayQuery.GetSingleton<SDay>().Day;
                }
            }
            var crews = new Dictionary<int, List<string>>();
            using (EntityQuery players = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CRrCrew>()))
            using (NativeArray<Entity> playerEntities = players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity p in playerEntities)
                {
                    CRrCrew crew = em.GetComponentData<CRrCrew>(p);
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
            string phase = RrPhases.TryGet(em, out SRrPhase ph) ? $"{ph.Phase} (day {ph.Day}, {ph.Remaining:0}s left)" : "no phase yet";
            List<string> lines = new List<string>
            {
                (match.Ended ? $"Match over, winner {match.Winner}" : "Match running") + $", day {day} of {match.FinalDay}"
                    + $"{(match.SuddenDeath ? ", sudden death" : match.SuddenDeathNext ? ", sudden death next" : "")}, phase {phase}",
            };
            foreach (KeyValuePair<int, Entity> truck in Trucks(em))
            {
                Entity e = truck.Value;
                int rep = em.GetComponentData<CRrReputation>(e).Value;
                int dish = em.GetComponentData<CRrTruck>(e).Dish;
                string state = em.HasComponent<CRrEliminated>(e) ? " (eliminated)" : RrTrucks.IsCrewed(em, e) ? "" : " (uncrewed, inert)";
                string crew = crews.TryGetValue(truck.Key, out List<string> list) ? string.Join(", ", list) : "nobody";
                lines.Add($"Truck {truck.Key}: {rep} rep{state}, dish {DishName(dish)}, customer weight {RrLines.CustomerWeight(em, truck.Key):0.00}, reward x{RrHandicap.RewardFactor(em, truck.Key):0.##}, money {Economy.TruckMoney.Get(em, truck.Key)} (reroll {Economy.TruckMoney.RerollCost(em, truck.Key)}), crew: {crew}");
                CRrLine line = em.HasComponent<CRrLine>(e) ? em.GetComponentData<CRrLine>(e) : default;
                bool today = line.CountedDay == day;
                lines.Add($"  line {RrLines.Length(em, truck.Key)} (window + {line.Length} waiting),"
                    + $" window bar {WindowBar(em, truck.Key, e)}, line bar {(line.BarRunning ? $"{line.BarRemaining * RrPatience.LineSeconds(em, e):0}s of {RrPatience.LineSeconds(em, e):0}s" : "idle")}");
                lines.Add($"  served {(today ? line.ServedToday : 0)} today / {line.ServedTotal} match, lost {(today ? line.LostToday : 0)} today / {line.LostTotal} match");
                lines.Add($"  window: {RrWindow.Describe(em, truck.Key)}");
            }
            return string.Join("\n", lines);
        }

        // Seconds left on the window customer's bar, as a share of RrPatience.WindowSeconds (ignores table modifiers
        // and dish time bonuses).
        private static string WindowBar(EntityManager em, int index, Entity truck)
        {
            Entity group = RrWindow.Customer(em, index);
            if (group == Entity.Null || !em.HasComponent<CPatience>(group))
            {
                return "none";
            }
            CPatience patience = em.GetComponentData<CPatience>(group);
            if (!patience.Active)
            {
                return "not running yet";
            }
            float seconds = RrPatience.WindowSeconds(em, truck);
            return $"{patience.RemainingTime * seconds:0}s of {seconds:0}s ({patience.Reason})";
        }
    }
}
