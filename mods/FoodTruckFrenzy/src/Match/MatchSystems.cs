using System.Collections.Generic;
using System.Linq;
using FoodTruckFrenzy.Hud;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // Creates the match singleton the first time an FTF run is loaded and completes the truck entities that
    // FtfMatchStart.Prepare brought over from HQ (reputation, crew size). The match settings (setup timer, final day,
    // lobby launch) come from the CFtfMatchSettings entity Prepare made, or from the config if it is missing.
    public class CreateFtfMatch : GameSystemBase, IModSystem
    {
        private EntityQuery Trucks;
        private EntityQuery Settings;

        protected override void Initialise()
        {
            base.Initialise();
            Trucks = GetEntityQuery(typeof(CFtfTruck));
            Settings = GetEntityQuery(typeof(CFtfMatchSettings));
        }

        protected override void OnUpdate()
        {
            if (!Has<SKitchenMarker>() || Has<SFtfMatch>() || !Require(out SFtfLot lot))
            {
                return;
            }
            int count = lot.TruckCount;
            var seen = new HashSet<int>();
            using (NativeArray<Entity> trucks = Trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity truck in trucks)
                {
                    seen.Add(EntityManager.GetComponentData<CFtfTruck>(truck).Index);
                    Complete(truck);
                }
            }
            for (int i = 0; i < count; i++)
            {
                if (!seen.Contains(i))
                {
                    Debug.LogWarning($"[FTF] Truck {i} did not come over from HQ; created without a dish");
                    Entity truck = EntityManager.CreateEntity();
                    EntityManager.AddComponentData(truck, new CFtfTruck { Index = i });
                    Complete(truck);
                }
            }
            CFtfMatchSettings settings;
            if (Settings.IsEmpty)
            {
                settings = new CFtfMatchSettings { SetupSeconds = FtfConfig.SetupSeconds, FinalDay = FtfConfig.FinalDay };
                Debug.LogWarning("[FTF] No match settings came over from HQ; using the config");
            }
            else
            {
                using NativeArray<CFtfMatchSettings> found = Settings.ToComponentDataArray<CFtfMatchSettings>(Allocator.Temp);
                settings = found[0];
                EntityManager.DestroyEntity(Settings);
            }
            Set(new SFtfMatch
            {
                TruckCount = count,
                Ended = false,
                Winner = -1,
                MatchId = Random.Range(1, int.MaxValue),
                SetupSeconds = Mathf.Max(1, settings.SetupSeconds),
                FinalDay = Mathf.Max(1, settings.FinalDay),
                FromLobby = settings.FromLobby,
                RosterClosed = settings.FromLobby,
            });
            Debug.Log($"[FTF] Match started with {count} trucks at {FtfConfig.StartingReputation} reputation; setup {settings.SetupSeconds}s,"
                + $" final day {settings.FinalDay}{(settings.FromLobby ? ", launched from the lobby" : "")}");
            if (settings.FromLobby)
            {
                MarkRequestedTrucks();
            }
        }

        // A lobby launch: every truck somebody chose is a contestant from the start, with its uncrewed clock running, so a
        // player who never loads doesn't silently turn the match into a solo one: the truck is eliminated after the grace
        // period unless its crew arrives (ApplyReputationEvents).
        private void MarkRequestedTrucks()
        {
            var requested = new HashSet<int>();
            using (NativeArray<CFtfCrewRequest> requests = GetEntityQuery(typeof(CFtfCrewRequest)).ToComponentDataArray<CFtfCrewRequest>(Allocator.Temp))
            {
                foreach (CFtfCrewRequest r in requests)
                {
                    requested.Add(r.Truck);
                }
            }
            using NativeArray<Entity> trucks = Trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity truck in trucks)
            {
                int index = EntityManager.GetComponentData<CFtfTruck>(truck).Index;
                if (requested.Contains(index))
                {
                    Set(truck, new CFtfCrewSize { Count = 0, EverCrewed = true, UncrewedSince = Time.TotalTime });
                }
            }
            Debug.Log($"[FTF] Lobby launch: trucks {string.Join(",", requested)} are contestants from the start");
        }

        private void Complete(Entity truck)
        {
            int start = FtfConfig.StartingReputation;
            Set(truck, new CFtfReputation { Value = start, DayStart = start });
            Set(truck, new CFtfCrewSize { Count = 0, EverCrewed = false, UncrewedSince = -1f });
            Set(truck, new CFtfLine { BarRemaining = 1f, CountedDay = -1 });
            // Milestone F: the truck's own money, from vanilla's starting amount (0; a FreeMoneyOnStart status adds 50 to
            // every truck through EconomyPatches), and its own reroll price.
            Set(truck, new CFtfMoney { Amount = 0 });
            Set(truck, new CFtfRerollCost { Cost = FtfConfig.RerollStartCost });
        }
    }

    // The match's rules, every frame of a running match, in one system so their order is fixed:
    //  1. customer events into reputation and the per-truck served/lost counters (CFtfLine): CFtfServedEvent +1, times
    //     the uneven-teams reward factor (ReputationRules.AfterServe, FtfHandicap), CFtfCustomerLostEvent -10, or -5 for a customer that had transferred in
    //     (ReputationRules.LossPenalty). Each change actually applied shows as a popup at the truck (RepPopups, seen only
    //     by that truck's team). Where a lost customer goes was already decided where the loss was detected (FtfLines.Lose).
    //     An eliminated truck is never charged or credited. In sudden death reputation is frozen: a serve only counts, and
    //     the first lost customer eliminates the truck, unless every truck still in lost one in the same frame (then nobody
    //     is eliminated that frame);
    //  2. eliminations: reputation 0, and a contestant left without crew for FtfConfig.CrewLeftGraceSeconds (roadmap
    //     "Disconnects": a truck with no players left is eliminated; it is inert during the grace period);
    //  3. the match ends the moment one contestant (or none) is left, even mid-day (FtfMatchEnd).
    public class ApplyReputationEvents : GameSystemBase, IModSystem
    {
        private EntityQuery Trucks;
        private EntityQuery Served;
        private EntityQuery Lost;

        protected override void Initialise()
        {
            base.Initialise();
            Trucks = GetEntityQuery(typeof(CFtfTruck), typeof(CFtfReputation), typeof(CFtfCrewSize));
            Served = GetEntityQuery(typeof(CFtfServedEvent));
            Lost = GetEntityQuery(typeof(CFtfCustomerLostEvent));
        }

        protected override void OnUpdate()
        {
            if (!Require(out SFtfMatch match) || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            if (match.Ended)
            {
                // The result is final: a serve or loss in the frames after the end changes nothing.
                if (!Served.IsEmpty || !Lost.IsEmpty)
                {
                    EntityManager.DestroyEntity(Served);
                    EntityManager.DestroyEntity(Lost);
                }
                return;
            }
            Dictionary<int, Entity> trucks = TruckLookup();
            if (!Served.IsEmpty || !Lost.IsEmpty)
            {
                ApplyEvents(match, trucks);
            }
            Eliminate(match, trucks);
            CheckEnd(trucks);
        }

        private void ApplyEvents(SFtfMatch match, Dictionary<int, Entity> trucks)
        {
            int day = GetOrDefault<SDay>().Day;
            bool frozen = match.SuddenDeath;

            using (NativeArray<CFtfServedEvent> served = Served.ToComponentDataArray<CFtfServedEvent>(Allocator.Temp))
            {
                foreach (CFtfServedEvent e in served)
                {
                    if (!trucks.TryGetValue(e.Truck, out Entity truck) || Has<CFtfEliminated>(truck))
                    {
                        continue;
                    }
                    if (!frozen)
                    {
                        ChangeReputation(truck, e.Truck, ReputationRules.AfterServe(EntityManager.GetComponentData<CFtfReputation>(truck).Value,
                            FtfHandicap.RewardFactor(EntityManager, e.Truck)));
                    }
                    Count(truck, day, served: true);
                }
            }
            EntityManager.DestroyEntity(Served);

            var losers = new List<int>();
            using (NativeArray<CFtfCustomerLostEvent> lost = Lost.ToComponentDataArray<CFtfCustomerLostEvent>(Allocator.Temp))
            {
                foreach (CFtfCustomerLostEvent e in lost)
                {
                    if (!trucks.TryGetValue(e.Truck, out Entity truck) || Has<CFtfEliminated>(truck))
                    {
                        continue;
                    }
                    Count(truck, day, served: false);
                    if (frozen)
                    {
                        if (!losers.Contains(e.Truck))
                        {
                            losers.Add(e.Truck);
                        }
                        continue;
                    }
                    int loss = ReputationRules.LossPenalty(e.TransferredIn);
                    int after = ReputationRules.AfterLoss(EntityManager.GetComponentData<CFtfReputation>(truck).Value, loss);
                    ChangeReputation(truck, e.Truck, after);
                    Debug.Log($"[FTF] Truck {e.Truck} lost a {(e.TransferredIn ? "transferred " : "")}customer: -{loss} reputation, now {after}");
                }
            }
            EntityManager.DestroyEntity(Lost);

            // Sudden death is decided in its service; a customer left over at night (only a forced day end leaves one) doesn't count.
            if (losers.Count == 0 || !Has<SIsDayTime>())
            {
                return;
            }
            // Only trucks with crew count: an uncrewed truck in its grace period takes no customers, so it can't lose one.
            int left = trucks.Values.Count(t => FtfTrucks.IsContestant(EntityManager, t) && !Has<CFtfEliminated>(t) && FtfTrucks.IsCrewed(EntityManager, t));
            if (losers.Count >= left)
            {
                Debug.Log($"[FTF] Sudden death: every truck still in with crew (trucks {string.Join(",", losers)}) lost a customer in the same frame; nobody is eliminated");
                return;
            }
            foreach (int index in losers)
            {
                Debug.Log($"[FTF] Sudden death: truck {index} lost a customer");
                FtfTrucks.Eliminate(EntityManager, trucks[index], FtfElimination.SuddenDeath);
            }
        }

        // Sets the truck's reputation and shows the change actually applied (none for a serve at the cap).
        private void ChangeReputation(Entity truck, int index, int value)
        {
            CFtfReputation rep = EntityManager.GetComponentData<CFtfReputation>(truck);
            int delta = value - rep.Value;
            if (delta == 0)
            {
                return;
            }
            rep.Value = value;
            EntityManager.SetComponentData(truck, rep);
            RepPopups.Create(EntityManager, index, delta);
        }

        private void Eliminate(SFtfMatch match, Dictionary<int, Entity> trucks)
        {
            float now = Time.TotalTime;
            foreach (KeyValuePair<int, Entity> pair in trucks)
            {
                Entity truck = pair.Value;
                if (Has<CFtfEliminated>(truck))
                {
                    continue;
                }
                if (!match.SuddenDeath && ReputationRules.IsEliminated(EntityManager.GetComponentData<CFtfReputation>(truck).Value))
                {
                    FtfTrucks.Eliminate(EntityManager, truck, FtfElimination.Reputation);
                    continue;
                }
                CFtfCrewSize crew = EntityManager.GetComponentData<CFtfCrewSize>(truck);
                if (crew.Count > 0 || !crew.EverCrewed)
                {
                    if (crew.UncrewedSince >= 0f)
                    {
                        crew.UncrewedSince = -1f;
                        EntityManager.SetComponentData(truck, crew);
                        Debug.Log($"[FTF] Truck {pair.Key} has crew again; it stays in");
                    }
                    continue;
                }
                if (crew.UncrewedSince < 0f)
                {
                    crew.UncrewedSince = now;
                    EntityManager.SetComponentData(truck, crew);
                    Debug.Log($"[FTF] Truck {pair.Key} has no crew left: eliminated in {FtfConfig.CrewLeftGraceSeconds}s unless a player returns");
                }
                if (now - crew.UncrewedSince >= FtfConfig.CrewLeftGraceSeconds)
                {
                    FtfTrucks.Eliminate(EntityManager, truck, FtfElimination.CrewLeft);
                }
            }
        }

        // A truck without crew (in its grace period) is never declared the winner: the end waits until its grace period
        // resolves (crew back, or eliminated).
        private void CheckEnd(Dictionary<int, Entity> trucks)
        {
            int contestants = 0;
            int left = 0;
            int last = -1;
            int waitingFor = -1;
            foreach (KeyValuePair<int, Entity> pair in trucks)
            {
                if (!FtfTrucks.IsContestant(EntityManager, pair.Value))
                {
                    continue;
                }
                contestants++;
                if (!Has<CFtfEliminated>(pair.Value))
                {
                    left++;
                    last = pair.Key;
                    if (!FtfTrucks.IsCrewed(EntityManager, pair.Value))
                    {
                        waitingFor = pair.Key;
                    }
                }
            }
            if (!ReputationRules.MatchOver(contestants, left))
            {
                _loggedWait = -1;
                return;
            }
            if (waitingFor >= 0)
            {
                if (_loggedWait != waitingFor)
                {
                    _loggedWait = waitingFor;
                    Debug.Log($"[FTF] Match end waits for truck {waitingFor}'s grace period (it has no crew)");
                }
                return;
            }
            FtfMatchEnd.End(EntityManager, left == 1 ? last : -1, left == 1 ? "last truck running" : "no truck left");
        }

        private int _loggedWait = -1;

        private void Count(Entity truck, int day, bool served)
        {
            CFtfLine line = Require(truck, out CFtfLine found) ? found : new CFtfLine { BarRemaining = 1f, CountedDay = -1 };
            if (line.CountedDay != day)
            {
                line.CountedDay = day;
                line.ServedToday = 0;
                line.LostToday = 0;
                line.TakenToday = 0;
            }
            if (served)
            {
                line.ServedToday++;
                line.ServedTotal++;
            }
            else
            {
                line.LostToday++;
                line.LostTotal++;
            }
            Set(truck, line);
        }

        // Reused every frame (this runs every frame of a match).
        private readonly Dictionary<int, Entity> _lookup = new Dictionary<int, Entity>();

        private Dictionary<int, Entity> TruckLookup()
        {
            Dictionary<int, Entity> lookup = _lookup;
            lookup.Clear();
            using NativeArray<Entity> entities = Trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                lookup[EntityManager.GetComponentData<CFtfTruck>(e).Index] = e;
            }
            return lookup;
        }
    }

    // Ends the match (roadmap "How a match ends"): SFtfMatch.Ended and Winner, and every contestant's place (CFtfResult):
    // the winner first, then trucks still in by reputation (then index), then eliminated trucks, the last out first.
    // Never-crewed (inert) trucks get no place. FtfMatchFlow then shows the results and goes back to HQ; the vanilla
    // game over (SGameOver), which leads to the Postgame scene (ReturnToFranchise), is not used.
    public static class FtfMatchEnd
    {
        public static void End(EntityManager em, int winner, string why)
        {
            if (!FtfMatchRecord.TryGet(em, out SFtfMatch match) || match.Ended)
            {
                return;
            }
            match.Ended = true;
            match.Winner = winner;
            FtfMatchRecord.Set(em, match);

            var standing = new List<(int Index, Entity Truck, int Rep, int Out)>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = FtfTrucks.Find(em, i);
                if (truck == Entity.Null || !FtfTrucks.IsContestant(em, truck))
                {
                    continue;
                }
                int rep = em.GetComponentData<CFtfReputation>(truck).Value;
                int order = em.HasComponent<CFtfEliminated>(truck) ? em.GetComponentData<CFtfEliminated>(truck).Order : int.MaxValue;
                standing.Add((i, truck, rep, order));
            }
            standing.Sort((a, b) =>
            {
                if ((a.Index == winner) != (b.Index == winner))
                {
                    return a.Index == winner ? -1 : 1;
                }
                if (a.Out != b.Out)
                {
                    return b.Out.CompareTo(a.Out);
                }
                return a.Rep != b.Rep ? b.Rep.CompareTo(a.Rep) : a.Index.CompareTo(b.Index);
            });
            var lines = new List<string>();
            for (int place = 0; place < standing.Count; place++)
            {
                (int index, Entity truck, int rep, int _) = standing[place];
                if (em.HasComponent<CFtfResult>(truck))
                {
                    em.SetComponentData(truck, new CFtfResult { Place = place + 1 });
                }
                else
                {
                    em.AddComponentData(truck, new CFtfResult { Place = place + 1 });
                }
                CFtfLine line = em.HasComponent<CFtfLine>(truck) ? em.GetComponentData<CFtfLine>(truck) : default;
                lines.Add($"{place + 1}. truck {index} (reputation {rep}, served {line.ServedTotal}, lost {line.LostTotal})");
            }
            Debug.Log($"[FTF] Match over. Winner: {(winner >= 0 ? "truck " + winner : "none")} ({why}). Results: {string.Join("; ", lines)}");
        }
    }

    // Vanilla lives don't exist in FTF: reputation replaces them. Drops life-loss events before the vanilla handler sees
    // them. A window customer whose patience runs out still makes vanilla UpdateCustomerImpatience raise one;
    // WindowCustomerLost turns that loss into FTF's lost-customer rule (FtfLines.Lose) instead.
    [UpdateBefore(typeof(HandleLifeLoseEvent))]
    public class SuppressVanillaLives : GameSystemBase, IModSystem
    {
        private EntityQuery Events;

        protected override void Initialise()
        {
            base.Initialise();
            Events = GetEntityQuery(typeof(CLoseLifeEvent));
        }

        protected override void OnUpdate()
        {
            if (!Events.IsEmpty && FTFFeatures.IsMatch(EntityManager))
            {
                EntityManager.DestroyEntity(Events);
            }
        }
    }
}
