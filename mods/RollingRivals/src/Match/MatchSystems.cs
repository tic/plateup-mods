using System.Collections.Generic;
using System.Linq;
using RollingRivals.Hud;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Creates the match singleton the first time an RR run is loaded and completes the truck entities that
    // RrMatchStart.Prepare brought over from HQ (reputation, crew size). The match settings (setup timer, final day,
    // lobby launch) come from the CRrMatchSettings entity Prepare made, or from the config if it is missing.
    public class CreateRrMatch : GameSystemBase, IModSystem
    {
        private EntityQuery Trucks;
        private EntityQuery Settings;

        protected override void Initialise()
        {
            base.Initialise();
            Trucks = GetEntityQuery(typeof(CRrTruck));
            Settings = GetEntityQuery(typeof(CRrMatchSettings));
        }

        protected override void OnUpdate()
        {
            if (!Has<SKitchenMarker>() || Has<SRrMatch>() || !Require(out SRrLot lot))
            {
                return;
            }
            int count = lot.TruckCount;
            var seen = new HashSet<int>();
            using (NativeArray<Entity> trucks = Trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity truck in trucks)
                {
                    seen.Add(EntityManager.GetComponentData<CRrTruck>(truck).Index);
                    Complete(truck);
                }
            }
            for (int i = 0; i < count; i++)
            {
                if (!seen.Contains(i))
                {
                    Debug.LogWarning($"[RR] Truck {i} did not come over from HQ; created without a dish");
                    Entity truck = EntityManager.CreateEntity();
                    EntityManager.AddComponentData(truck, new CRrTruck { Index = i });
                    Complete(truck);
                }
            }
            CRrMatchSettings settings;
            if (Settings.IsEmpty)
            {
                settings = new CRrMatchSettings { SetupSeconds = RrConfig.SetupSeconds, FinalDay = RrConfig.FinalDay };
                Debug.LogWarning("[RR] No match settings came over from HQ; using the config");
            }
            else
            {
                using NativeArray<CRrMatchSettings> found = Settings.ToComponentDataArray<CRrMatchSettings>(Allocator.Temp);
                settings = found[0];
                EntityManager.DestroyEntity(Settings);
            }
            Set(new SRrMatch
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
            Debug.Log($"[RR] Match started with {count} trucks at {RrConfig.StartingReputation} reputation; setup {settings.SetupSeconds}s,"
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
            using (NativeArray<CRrCrewRequest> requests = GetEntityQuery(typeof(CRrCrewRequest)).ToComponentDataArray<CRrCrewRequest>(Allocator.Temp))
            {
                foreach (CRrCrewRequest r in requests)
                {
                    requested.Add(r.Truck);
                }
            }
            using NativeArray<Entity> trucks = Trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity truck in trucks)
            {
                int index = EntityManager.GetComponentData<CRrTruck>(truck).Index;
                if (requested.Contains(index))
                {
                    Set(truck, new CRrCrewSize { Count = 0, EverCrewed = true, UncrewedSince = Time.TotalTime });
                }
            }
            Debug.Log($"[RR] Lobby launch: trucks {string.Join(",", requested)} are contestants from the start");
        }

        private void Complete(Entity truck)
        {
            int start = RrConfig.StartingReputation;
            Set(truck, new CRrReputation { Value = start, DayStart = start });
            Set(truck, new CRrCrewSize { Count = 0, EverCrewed = false, UncrewedSince = -1f });
            Set(truck, new CRrLine { BarRemaining = 1f, CountedDay = -1 });
            // Milestone F: the truck's own money, from vanilla's starting amount (0; a FreeMoneyOnStart status adds 50 to
            // every truck through EconomyPatches), and its own reroll price.
            Set(truck, new CRrMoney { Amount = 0 });
            Set(truck, new CRrRerollCost { Cost = RrConfig.RerollStartCost });
        }
    }

    // The match's rules, every frame of a running match, in one system so their order is fixed:
    //  1. customer events into reputation and the per-truck served/lost counters (CRrLine): CRrServedEvent +1, times
    //     the uneven-teams reward factor (ReputationRules.AfterServe, RrHandicap), CRrCustomerLostEvent -10, or -5 for a customer that had transferred in
    //     (ReputationRules.LossPenalty). Each change actually applied shows as a popup at the truck (RepPopups, seen only
    //     by that truck's team). Where a lost customer goes was already decided where the loss was detected (RrLines.Lose).
    //     An eliminated truck is never charged or credited. In sudden death reputation is frozen: a serve only counts, and
    //     the first lost customer eliminates the truck, unless every truck still in lost one in the same frame (then nobody
    //     is eliminated that frame). Cards set 2, Bad Neighbors: a lost customer's reputation loss also costs every other
    //     truck still in badNeighborsLoss;
    //  2. eliminations: reputation 0, and a contestant left without crew for RrConfig.CrewLeftGraceSeconds (roadmap
    //     "Disconnects": a truck with no players left is eliminated; it is inert during the grace period);
    //  3. the match ends the moment one contestant (or none) is left, even mid-day (RrMatchEnd).
    public class ApplyReputationEvents : GameSystemBase, IModSystem
    {
        private EntityQuery Trucks;
        private EntityQuery Served;
        private EntityQuery Lost;

        protected override void Initialise()
        {
            base.Initialise();
            Trucks = GetEntityQuery(typeof(CRrTruck), typeof(CRrReputation), typeof(CRrCrewSize));
            Served = GetEntityQuery(typeof(CRrServedEvent));
            Lost = GetEntityQuery(typeof(CRrCustomerLostEvent));
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match) || !RRFeatures.IsMatch(EntityManager))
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

        private void ApplyEvents(SRrMatch match, Dictionary<int, Entity> trucks)
        {
            int day = GetOrDefault<SDay>().Day;
            bool frozen = match.SuddenDeath;

            using (NativeArray<CRrServedEvent> served = Served.ToComponentDataArray<CRrServedEvent>(Allocator.Temp))
            {
                foreach (CRrServedEvent e in served)
                {
                    if (!trucks.TryGetValue(e.Truck, out Entity truck) || Has<CRrEliminated>(truck))
                    {
                        continue;
                    }
                    if (!frozen && !e.NoReputation)
                    {
                        int before = EntityManager.GetComponentData<CRrReputation>(truck).Value;
                        // Food Snobs never reaches here: a snob raises no serve (Cards/CustomerCards.cs).
                        ChangeReputation(truck, e.Truck, ReputationRules.AfterServe(before, RrHandicap.RewardFactor(EntityManager, e.Truck)));
                    }
                    Count(truck, day, served: true);
                }
            }
            EntityManager.DestroyEntity(Served);

            var losers = new List<int>();
            using (NativeArray<CRrCustomerLostEvent> lost = Lost.ToComponentDataArray<CRrCustomerLostEvent>(Allocator.Temp))
            {
                foreach (CRrCustomerLostEvent e in lost)
                {
                    if (!trucks.TryGetValue(e.Truck, out Entity truck) || Has<CRrEliminated>(truck))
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
                    int loss = ReputationRules.LossPenalty(e.TransferredIn, e.Variant);
                    int after = ReputationRules.AfterLoss(EntityManager.GetComponentData<CRrReputation>(truck).Value, loss);
                    ChangeReputation(truck, e.Truck, after);
                    Debug.Log($"[RR] Truck {e.Truck} lost a {(e.TransferredIn ? "transferred " : "")}{(e.Variant ? "variant " : "")}customer: -{loss} reputation, now {after}");
                    // Cards set 2, Bad Neighbors: every other truck still in loses badNeighborsLoss (2). Not itself a
                    // loss event, so it never sets off another round.
                    if (Cards.RrCardEffects.BadNeighbors && loss > 0)
                    {
                        BadNeighbors(trucks, e.Truck);
                    }
                }
            }
            EntityManager.DestroyEntity(Lost);

            // Sudden death is decided in its service; a customer left over at night (only a forced day end leaves one) doesn't count.
            if (losers.Count == 0 || !Has<SIsDayTime>())
            {
                return;
            }
            // Only trucks with crew count: an uncrewed truck in its grace period takes no customers, so it can't lose one.
            int left = trucks.Values.Count(t => RrTrucks.IsContestant(EntityManager, t) && !Has<CRrEliminated>(t) && RrTrucks.IsCrewed(EntityManager, t));
            if (losers.Count >= left)
            {
                Debug.Log($"[RR] Sudden death: every truck still in with crew (trucks {string.Join(",", losers)}) lost a customer in the same frame; nobody is eliminated");
                return;
            }
            foreach (int index in losers)
            {
                Debug.Log($"[RR] Sudden death: truck {index} lost a customer");
                RrTrucks.Eliminate(EntityManager, trucks[index], RrElimination.SuddenDeath);
            }
        }

        private void BadNeighbors(Dictionary<int, Entity> trucks, int loser)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<int, Entity> pair in trucks)
            {
                if (pair.Key == loser || Has<CRrEliminated>(pair.Value) || !RrTrucks.IsContestant(EntityManager, pair.Value))
                {
                    continue;
                }
                int before = EntityManager.GetComponentData<CRrReputation>(pair.Value).Value;
                int after = ReputationRules.AfterLoss(before, RrConfig.BadNeighborsLoss);
                ChangeReputation(pair.Value, pair.Key, after);
                parts.Add($"truck {pair.Key} {before}->{after}");
            }
            Cards.RrCardStats.Neighbors++;
            Debug.Log($"[RR] Bad Neighbors: truck {loser} lost reputation, so {(parts.Count > 0 ? string.Join(", ", parts) : "no other truck")}");
        }

        // Sets the truck's reputation and shows the change actually applied (none for a serve at the cap).
        private void ChangeReputation(Entity truck, int index, int value)
        {
            CRrReputation rep = EntityManager.GetComponentData<CRrReputation>(truck);
            int delta = value - rep.Value;
            if (delta == 0)
            {
                return;
            }
            rep.Value = value;
            EntityManager.SetComponentData(truck, rep);
            RepPopups.Create(EntityManager, index, delta);
        }

        private void Eliminate(SRrMatch match, Dictionary<int, Entity> trucks)
        {
            float now = Time.TotalTime;
            foreach (KeyValuePair<int, Entity> pair in trucks)
            {
                Entity truck = pair.Value;
                if (Has<CRrEliminated>(truck))
                {
                    continue;
                }
                if (!match.SuddenDeath && ReputationRules.IsEliminated(EntityManager.GetComponentData<CRrReputation>(truck).Value))
                {
                    RrTrucks.Eliminate(EntityManager, truck, RrElimination.Reputation);
                    continue;
                }
                CRrCrewSize crew = EntityManager.GetComponentData<CRrCrewSize>(truck);
                if (crew.Count > 0 || !crew.EverCrewed)
                {
                    if (crew.UncrewedSince >= 0f)
                    {
                        crew.UncrewedSince = -1f;
                        EntityManager.SetComponentData(truck, crew);
                        Debug.Log($"[RR] Truck {pair.Key} has crew again; it stays in");
                    }
                    continue;
                }
                if (crew.UncrewedSince < 0f)
                {
                    crew.UncrewedSince = now;
                    EntityManager.SetComponentData(truck, crew);
                    Debug.Log($"[RR] Truck {pair.Key} has no crew left: eliminated in {RrConfig.CrewLeftGraceSeconds}s unless a player returns");
                }
                if (now - crew.UncrewedSince >= RrConfig.CrewLeftGraceSeconds)
                {
                    RrTrucks.Eliminate(EntityManager, truck, RrElimination.CrewLeft);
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
                if (!RrTrucks.IsContestant(EntityManager, pair.Value))
                {
                    continue;
                }
                contestants++;
                if (!Has<CRrEliminated>(pair.Value))
                {
                    left++;
                    last = pair.Key;
                    if (!RrTrucks.IsCrewed(EntityManager, pair.Value))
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
                    Debug.Log($"[RR] Match end waits for truck {waitingFor}'s grace period (it has no crew)");
                }
                return;
            }
            RrMatchEnd.End(EntityManager, left == 1 ? last : -1, left == 1 ? "last truck running" : "no truck left");
        }

        private int _loggedWait = -1;

        private void Count(Entity truck, int day, bool served)
        {
            CRrLine line = Require(truck, out CRrLine found) ? found : new CRrLine { BarRemaining = 1f, CountedDay = -1 };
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
                lookup[EntityManager.GetComponentData<CRrTruck>(e).Index] = e;
            }
            return lookup;
        }
    }

    // Ends the match (roadmap "How a match ends"): SRrMatch.Ended and Winner, and every contestant's place (CRrResult):
    // the winner first, then trucks still in by reputation (then index), then eliminated trucks, the last out first.
    // Never-crewed (inert) trucks get no place. RrMatchFlow then shows the results and goes back to HQ; the vanilla
    // game over (SGameOver), which leads to the Postgame scene (ReturnToFranchise), is not used.
    public static class RrMatchEnd
    {
        public static void End(EntityManager em, int winner, string why)
        {
            if (!RrMatchRecord.TryGet(em, out SRrMatch match) || match.Ended)
            {
                return;
            }
            match.Ended = true;
            match.Winner = winner;
            RrMatchRecord.Set(em, match);

            var standing = new List<(int Index, Entity Truck, int Rep, int Out)>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = RrTrucks.Find(em, i);
                if (truck == Entity.Null || !RrTrucks.IsContestant(em, truck))
                {
                    continue;
                }
                int rep = em.GetComponentData<CRrReputation>(truck).Value;
                int order = em.HasComponent<CRrEliminated>(truck) ? em.GetComponentData<CRrEliminated>(truck).Order : int.MaxValue;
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
                if (em.HasComponent<CRrResult>(truck))
                {
                    em.SetComponentData(truck, new CRrResult { Place = place + 1 });
                }
                else
                {
                    em.AddComponentData(truck, new CRrResult { Place = place + 1 });
                }
                CRrLine line = em.HasComponent<CRrLine>(truck) ? em.GetComponentData<CRrLine>(truck) : default;
                lines.Add($"{place + 1}. truck {index} (reputation {rep}, served {line.ServedTotal}, lost {line.LostTotal})");
            }
            Debug.Log($"[RR] Match over. Winner: {(winner >= 0 ? "truck " + winner : "none")} ({why}). Results: {string.Join("; ", lines)}");
        }
    }

    // Vanilla lives don't exist in RR: reputation replaces them. Drops life-loss events before the vanilla handler sees
    // them. A window customer whose patience runs out still makes vanilla UpdateCustomerImpatience raise one;
    // WindowCustomerLost turns that loss into RR's lost-customer rule (RrLines.Lose) instead.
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
            if (!Events.IsEmpty && RRFeatures.IsMatch(EntityManager))
            {
                EntityManager.DestroyEntity(Events);
            }
        }
    }
}
