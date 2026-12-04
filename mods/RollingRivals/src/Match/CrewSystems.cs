using System.Collections.Generic;
using Controllers;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Cheap questions later systems ask about a truck entity.
    public static class RrTrucks
    {
        // At least one player crews it. Uncrewed trucks are inert in dev matches (roadmap "Dev support"): no customers,
        // no patience bars, not counted for volume. They are not eliminated.
        public static bool IsCrewed(EntityManager em, Entity truck) =>
            em.HasComponent<CRrCrewSize>(truck) && em.GetComponentData<CRrCrewSize>(truck).Count > 0;

        // Crewed and not eliminated: the truck takes part in service.
        public static bool IsRunning(EntityManager em, Entity truck) => IsCrewed(em, truck) && !em.HasComponent<CRrEliminated>(truck);

        public static bool IsRunning(EntityManager em, int index)
        {
            Entity truck = Find(em, index);
            return truck != Entity.Null && IsRunning(em, truck);
        }

        // Someone has crewed it in this match: it takes part in the result. A never-crewed truck (dev matches) is inert.
        public static bool IsContestant(EntityManager em, Entity truck) =>
            em.HasComponent<CRrCrewSize>(truck) && em.GetComponentData<CRrCrewSize>(truck).EverCrewed;

        public static bool IsEliminated(EntityManager em, Entity truck) => em.HasComponent<CRrEliminated>(truck);

        private static readonly EntityByIndex<CRrTruck> ByIndex = new EntityByIndex<CRrTruck>(t => t.Index, Lot.RrLot.MaxTrucks);

        // The truck entity with this index, or Entity.Null. Cached; cheap enough to call per truck per frame.
        public static Entity Find(EntityManager em, int index) => ByIndex.Get(em, index);

        // The single entry point for taking a truck out of the match (reputation 0, crew left, the final day, a sudden-death
        // loss). Adds CRrEliminated with its order and day; the rest follows from it: no customers (IsRunning), its line
        // and window sent away (ManageLines), its players spectate (ManageSpectators), the HUD and the lot show it out.
        // False if it was already out.
        public static bool Eliminate(EntityManager em, Entity truck, RrElimination reason)
        {
            if (truck == Entity.Null || !em.Exists(truck) || em.HasComponent<CRrEliminated>(truck) || !RrMatchRecord.TryGet(em, out SRrMatch match))
            {
                return false;
            }
            // One Order per moment: trucks out in the same frame (the end of the final day, two hitting 0 together) tie
            // here, and RrMatchEnd ranks them by reputation, then truck index.
            int frame = UnityEngine.Time.frameCount;
            if (match.Eliminations == 0 || match.LastEliminationFrame != frame)
            {
                match.Eliminations++;
                match.LastEliminationFrame = frame;
            }
            RrMatchRecord.Set(em, match);
            int day = RrMatchRecord.Day(em);
            em.AddComponentData(truck, new CRrEliminated { Order = match.Eliminations, Day = day, Reason = reason });
            // User request 2026-12-03: a truck that loses in sudden death (any elimination while it is served) ends on 0
            // reputation, so the HUD and the results agree. Set directly, not a loss event: no popup, no Bad Neighbors.
            // Trucks out in the same moment were tied at the frozen value, so their ranking is unchanged (truck index).
            bool zero = match.SuddenDeath && !match.Ended && em.HasComponent<CRrReputation>(truck);
            if (zero)
            {
                CRrReputation rep = em.GetComponentData<CRrReputation>(truck);
                rep.Value = 0;
                em.SetComponentData(truck, rep);
            }
            Debug.Log($"[RR] Truck {em.GetComponentData<CRrTruck>(truck).Index} eliminated ({reason}) on day {day}, elimination moment {match.Eliminations}"
                + (zero ? ", reputation set to 0 (sudden death)" : ""));
            return true;
        }

        // Stripe hue (index 0..19 into vanilla's palette, ColourGrid.BuildColours: HSVToRGB(0.05 i, 0.75, 0.75)) by truck
        // index until milestone H writes CRrTruckLook: red, blue, yellow, green.
        public static readonly int[] DefaultHue = { 0, 12, 3, 7 };

        public static int Hue(EntityManager em, Entity truck, int index)
        {
            if (em.HasComponent<CRrTruckLook>(truck))
            {
                return Mathf.Clamp(em.GetComponentData<CRrTruckLook>(truck).Hue, 0, 19);
            }
            return index >= 0 && index < DefaultHue.Length ? DefaultHue[index] : 0;
        }

        public static string Name(EntityManager em, Entity truck, int index)
        {
            string name = em.HasComponent<CRrTruckName>(truck) ? em.GetComponentData<CRrTruckName>(truck).Name.ToString() : "";
            return string.IsNullOrWhiteSpace(name) ? $"Truck {index + 1}" : name;
        }

        // The truck's money: its own CRrMoney once milestone F adds it, else the shared vanilla SMoney.
        public static int Money(EntityManager em, Entity truck, int shared) =>
            em.HasComponent<CRrMoney>(truck) ? em.GetComponentData<CRrMoney>(truck).Amount : shared;
    }

    // Reads and writes the SRrMatch singleton (and the day) from static code. Host only.
    public static class RrMatchRecord
    {
        private static World _world;
        private static EntityQuery _match;
        private static EntityQuery _day;

        public static bool TryGet(EntityManager em, out SRrMatch match)
        {
            Queries(em);
            match = default;
            if (_match.CalculateEntityCount() != 1)
            {
                return false;
            }
            match = _match.GetSingleton<SRrMatch>();
            return true;
        }

        public static void Set(EntityManager em, SRrMatch match)
        {
            Queries(em);
            if (_match.CalculateEntityCount() == 1)
            {
                _match.SetSingleton(match);
            }
        }

        public static int Day(EntityManager em)
        {
            Queries(em);
            return _day.CalculateEntityCount() == 1 ? _day.GetSingleton<SDay>().Day : 0;
        }

        private static void Queries(EntityManager em)
        {
            if (_world == em.World)
            {
                return;
            }
            _world = em.World;
            _match = em.CreateEntityQuery(ComponentType.ReadWrite<SRrMatch>());
            _day = em.CreateEntityQuery(ComponentType.ReadOnly<SDay>());
        }
    }

    // Gives every player a truck (CRrCrew) and keeps each truck's CRrCrewSize current. In order of preference, a
    // player without a valid CRrCrew gets:
    //  1. their truck from the match roster (CRrRosterEntry entities), so a player who leaves and rejoins as a new
    //     player entity goes back to their truck: by CPlayer.ID, else (remote players only) by peer name, when exactly one
    //     roster entry has that name and its player isn't present;
    //  2. a fixed choice from the lobby (CRrCrewRequest, by CPlayer.ID);
    //  3. round-robin in join order (player i -> truck i mod TruckCount). Players already in the session when the match
    //     loads join in CPlayer.Index order. Only until the roster closes (SRrMatch.RosterClosed: day 1's service, or
    //     from the start of a lobby launch); after that a player in none of the above gets CRrCrew { Truck = -1 } and
    //     spectates (ManageSpectators). A rejoiner whose truck is out also spectates, through ManageSpectators.
    // Also keeps CRrCrewSize.EverCrewed (the truck is a contestant once anyone has crewed it).
    // Players still joining (CJoiningPlayer, no input or position yet) are skipped until they have joined. A CRrCrew
    // left over from an earlier match (player entities persist through scene changes) is replaced.
    // No ordering attribute: AssignCrews only acts once SRrMatch exists, so it simply starts the frame after CreateRrMatch.
    // (An [UpdateAfter(CreateRrMatch)] here was reported by the game as "Ignoring invalid [UpdateAfter]", i.e. unenforced.)
    public class AssignCrews : GameSystemBase, IModSystem
    {
        private EntityQuery _players;
        private EntityQuery _trucks;
        private EntityQuery _requests;
        private EntityQuery _roster;
        private readonly int[] _counts = new int[Lot.RrLot.MaxTrucks];
        private readonly List<(Entity Entity, CPlayer Player)> _unassigned = new List<(Entity Entity, CPlayer Player)>();
        private readonly HashSet<int> _present = new HashSet<int>();

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPlayer) },
                None = new ComponentType[] { typeof(CJoiningPlayer) },
            });
            _trucks = GetEntityQuery(typeof(CRrTruck), typeof(CRrCrewSize));
            _requests = GetEntityQuery(typeof(CRrCrewRequest));
            _roster = GetEntityQuery(typeof(CRrRosterEntry));
        }

        protected override void OnUpdate()
        {
            if (!Has<SKitchenMarker>() || !Require(out SRrMatch match) || match.TruckCount <= 0 || match.TruckCount > Lot.RrLot.MaxTrucks)
            {
                return;
            }
            // Reused every frame (this runs every frame of a match).
            int[] counts = _counts;
            System.Array.Clear(counts, 0, counts.Length);
            List<(Entity Entity, CPlayer Player)> unassigned = _unassigned;
            unassigned.Clear();
            HashSet<int> present = _present;
            present.Clear();
            using (NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in players)
                {
                    CPlayer player = EntityManager.GetComponentData<CPlayer>(e);
                    present.Add(player.ID);
                    if (Require(e, out CRrCrew crew) && crew.MatchId == match.MatchId && crew.Truck >= -1 && crew.Truck < match.TruckCount)
                    {
                        if (crew.Truck >= 0)
                        {
                            counts[crew.Truck]++;
                        }
                    }
                    else
                    {
                        unassigned.Add((e, player));
                    }
                }
            }

            if (unassigned.Count > 0)
            {
                unassigned.Sort((a, b) => a.Player.Index.CompareTo(b.Player.Index));
                Dictionary<int, int> requested = Requests();
                foreach ((Entity e, CPlayer player) in unassigned)
                {
                    int nameHash = PeerNameHash(player);
                    int truck;
                    string how;
                    Entity entry = FindInRoster(match.MatchId, player.ID, nameHash, present);
                    CRrRosterEntry found = entry != Entity.Null ? EntityManager.GetComponentData<CRrRosterEntry>(entry) : default;
                    if (entry != Entity.Null && found.Truck < 0)
                    {
                        // They abandoned this match (RrAbandon.Leave): back only as a spectator.
                        found.PlayerId = player.ID;
                        EntityManager.SetComponentData(entry, found);
                        Set(e, new CRrCrew { Truck = -1, MatchId = match.MatchId });
                        Debug.Log($"[RR] Player {player.ID} (index {player.Index}, input source {player.InputSource}, peer name hash {nameHash})"
                            + " abandoned this match earlier: spectates");
                        continue;
                    }
                    if (entry != Entity.Null && found.Truck < match.TruckCount)
                    {
                        how = found.PlayerId == player.ID ? "roster, same player ID" : $"roster, same peer name (was player {found.PlayerId})";
                        truck = found.Truck;
                        found.PlayerId = player.ID;
                        EntityManager.SetComponentData(entry, found);
                    }
                    else if (requested.TryGetValue(player.ID, out int fixedTruck) && fixedTruck < match.TruckCount)
                    {
                        truck = fixedTruck;
                        how = "lobby choice";
                        AddToRoster(match.MatchId, player.ID, nameHash, truck);
                    }
                    else if (match.RosterClosed)
                    {
                        // Roadmap "Disconnects and late joiners": anyone else who joins mid-match spectates (ManageSpectators).
                        Set(e, new CRrCrew { Truck = -1, MatchId = match.MatchId });
                        Debug.Log($"[RR] Player {player.ID} (index {player.Index}, input source {player.InputSource}, peer name hash {nameHash})"
                            + " joined after the roster closed: spectates");
                        continue;
                    }
                    else
                    {
                        truck = match.NextCrewSlot % match.TruckCount;
                        how = $"round-robin slot {match.NextCrewSlot}";
                        match.NextCrewSlot++;
                        AddToRoster(match.MatchId, player.ID, nameHash, truck);
                    }
                    Set(e, new CRrCrew { Truck = truck, MatchId = match.MatchId });
                    counts[truck]++;
                    Debug.Log($"[RR] Player {player.ID} (index {player.Index}, input source {player.InputSource}, peer name hash {nameHash})"
                        + $" crews truck {truck} ({how})");
                }
                Set(match);
            }

            using NativeArray<Entity> trucks = _trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity t in trucks)
            {
                int index = EntityManager.GetComponentData<CRrTruck>(t).Index;
                int count = index >= 0 && index < counts.Length ? counts[index] : 0;
                CRrCrewSize size = EntityManager.GetComponentData<CRrCrewSize>(t);
                if (size.Count != count)
                {
                    size.Count = count;
                    size.EverCrewed |= count > 0;
                    EntityManager.SetComponentData(t, size);
                    Debug.Log($"[RR] Truck {index} crew size is now {count}{(count == 0 ? (size.EverCrewed ? " (crew left, inert)" : " (uncrewed, inert)") : "")}");
                }
            }
        }

        private void AddToRoster(int matchId, int playerId, int nameHash, int truck)
        {
            Entity added = EntityManager.CreateEntity(typeof(CRrRosterEntry));
            EntityManager.SetComponentData(added, new CRrRosterEntry { MatchId = matchId, PlayerId = playerId, PeerNameHash = nameHash, Truck = truck });
        }

        // The roster entry of this match for this player: same CPlayer.ID, else the only entry with the same peer name
        // whose player is not in the session. Entity.Null if none.
        private Entity FindInRoster(int matchId, int playerId, int nameHash, HashSet<int> present)
        {
            Entity byName = Entity.Null;
            int nameMatches = 0;
            using NativeArray<Entity> entries = _roster.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entries)
            {
                CRrRosterEntry r = EntityManager.GetComponentData<CRrRosterEntry>(e);
                if (r.MatchId != matchId)
                {
                    continue;
                }
                if (r.PlayerId == playerId)
                {
                    return e;
                }
                if (nameHash != 0 && r.PeerNameHash == nameHash && !present.Contains(r.PlayerId))
                {
                    byName = e;
                    nameMatches++;
                }
            }
            return nameMatches == 1 ? byName : Entity.Null;
        }

        // Stable hash (FNV-1a) of the network peer's display name for a remote player (Session.GetPeerInfo, as
        // InfoManagerUpdateView uses for name tags). 0 for players on this machine, which share the host's identity.
        private static int PeerNameHash(CPlayer player)
        {
            if (player.InputSource == InputSourceIdentifier.Identifier
                || !Session.GetPeerInfo(player.InputSource, out NetworkPeerInformation info) || string.IsNullOrEmpty(info.Name))
            {
                return 0;
            }
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in info.Name)
                {
                    hash = (hash ^ c) * 16777619;
                }
                return hash == 0 ? 1 : (int)hash;
            }
        }

        private Dictionary<int, int> Requests()
        {
            var result = new Dictionary<int, int>();
            using NativeArray<CRrCrewRequest> requests = _requests.ToComponentDataArray<CRrCrewRequest>(Allocator.Temp);
            foreach (CRrCrewRequest r in requests)
            {
                result[r.PlayerId] = r.Truck;
            }
            return result;
        }
    }

    // CRrCrew is a mod component on player entities, which persist through scene changes, so it would ride into HQ, later
    // normal runs and anything saved with the player. Outside an RR match it is removed. Runs in every scene; the
    // query is empty almost always.
    public class StripCrewsOutsideMatch : GenericSystemBase, IModSystem
    {
        private EntityQuery _crews;

        protected override void Initialise()
        {
            base.Initialise();
            _crews = GetEntityQuery(typeof(CRrCrew));
        }

        protected override void OnUpdate()
        {
            if (_crews.IsEmpty || Has<SRrMatch>() || RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            int count = _crews.CalculateEntityCount();
            EntityManager.RemoveComponent<CRrCrew>(_crews);
            Debug.Log($"[RR] Removed the truck crew tag from {count} players (no RR match running)");
        }
    }
}
