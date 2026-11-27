using System.Collections.Generic;
using Controllers;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // Cheap questions later systems ask about a truck entity.
    public static class FtfTrucks
    {
        // At least one player crews it. Uncrewed trucks are inert in dev matches (roadmap "Dev support"): no customers,
        // no patience bars, not counted for volume. They are not eliminated.
        public static bool IsCrewed(EntityManager em, Entity truck) =>
            em.HasComponent<CFtfCrewSize>(truck) && em.GetComponentData<CFtfCrewSize>(truck).Count > 0;

        // Crewed and not eliminated: the truck takes part in service.
        public static bool IsRunning(EntityManager em, Entity truck) => IsCrewed(em, truck) && !em.HasComponent<CFtfEliminated>(truck);

        public static bool IsRunning(EntityManager em, int index)
        {
            Entity truck = Find(em, index);
            return truck != Entity.Null && IsRunning(em, truck);
        }

        // Someone has crewed it in this match: it takes part in the result. A never-crewed truck (dev matches) is inert.
        public static bool IsContestant(EntityManager em, Entity truck) =>
            em.HasComponent<CFtfCrewSize>(truck) && em.GetComponentData<CFtfCrewSize>(truck).EverCrewed;

        public static bool IsEliminated(EntityManager em, Entity truck) => em.HasComponent<CFtfEliminated>(truck);

        private static readonly EntityByIndex<CFtfTruck> ByIndex = new EntityByIndex<CFtfTruck>(t => t.Index, Lot.FtfLot.MaxTrucks);

        // The truck entity with this index, or Entity.Null. Cached; cheap enough to call per truck per frame.
        public static Entity Find(EntityManager em, int index) => ByIndex.Get(em, index);

        // The single entry point for taking a truck out of the match (reputation 0, crew left, the final day, a sudden-death
        // loss). Adds CFtfEliminated with its order and day; the rest follows from it: no customers (IsRunning), its line
        // and window sent away (ManageLines), its players spectate (ManageSpectators), the HUD and the lot show it out.
        // False if it was already out.
        public static bool Eliminate(EntityManager em, Entity truck, FtfElimination reason)
        {
            if (truck == Entity.Null || !em.Exists(truck) || em.HasComponent<CFtfEliminated>(truck) || !FtfMatchRecord.TryGet(em, out SFtfMatch match))
            {
                return false;
            }
            // One Order per moment: trucks out in the same frame (the end of the final day, two hitting 0 together) tie
            // here, and FtfMatchEnd ranks them by reputation, then truck index.
            int frame = UnityEngine.Time.frameCount;
            if (match.Eliminations == 0 || match.LastEliminationFrame != frame)
            {
                match.Eliminations++;
                match.LastEliminationFrame = frame;
            }
            FtfMatchRecord.Set(em, match);
            int day = FtfMatchRecord.Day(em);
            em.AddComponentData(truck, new CFtfEliminated { Order = match.Eliminations, Day = day, Reason = reason });
            Debug.Log($"[FTF] Truck {em.GetComponentData<CFtfTruck>(truck).Index} eliminated ({reason}) on day {day}, elimination moment {match.Eliminations}");
            return true;
        }

        // Stripe hue (index 0..19 into vanilla's palette, ColourGrid.BuildColours: HSVToRGB(0.05 i, 0.75, 0.75)) by truck
        // index until milestone H writes CFtfTruckLook: red, blue, yellow, green.
        public static readonly int[] DefaultHue = { 0, 12, 3, 7 };

        public static int Hue(EntityManager em, Entity truck, int index)
        {
            if (em.HasComponent<CFtfTruckLook>(truck))
            {
                return Mathf.Clamp(em.GetComponentData<CFtfTruckLook>(truck).Hue, 0, 19);
            }
            return index >= 0 && index < DefaultHue.Length ? DefaultHue[index] : 0;
        }

        public static string Name(EntityManager em, Entity truck, int index)
        {
            string name = em.HasComponent<CFtfTruckName>(truck) ? em.GetComponentData<CFtfTruckName>(truck).Name.ToString() : "";
            return string.IsNullOrWhiteSpace(name) ? $"Truck {index + 1}" : name;
        }

        // The truck's money: its own CFtfMoney once milestone F adds it, else the shared vanilla SMoney.
        public static int Money(EntityManager em, Entity truck, int shared) =>
            em.HasComponent<CFtfMoney>(truck) ? em.GetComponentData<CFtfMoney>(truck).Amount : shared;
    }

    // Reads and writes the SFtfMatch singleton (and the day) from static code. Host only.
    public static class FtfMatchRecord
    {
        private static World _world;
        private static EntityQuery _match;
        private static EntityQuery _day;

        public static bool TryGet(EntityManager em, out SFtfMatch match)
        {
            Queries(em);
            match = default;
            if (_match.CalculateEntityCount() != 1)
            {
                return false;
            }
            match = _match.GetSingleton<SFtfMatch>();
            return true;
        }

        public static void Set(EntityManager em, SFtfMatch match)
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
            _match = em.CreateEntityQuery(ComponentType.ReadWrite<SFtfMatch>());
            _day = em.CreateEntityQuery(ComponentType.ReadOnly<SDay>());
        }
    }

    // Gives every player a truck (CFtfCrew) and keeps each truck's CFtfCrewSize current. In order of preference, a
    // player without a valid CFtfCrew gets:
    //  1. their truck from the match roster (CFtfRosterEntry entities), so a player who leaves and rejoins as a new
    //     player entity goes back to their truck: by CPlayer.ID, else (remote players only) by peer name, when exactly one
    //     roster entry has that name and its player isn't present;
    //  2. a fixed choice from the lobby (CFtfCrewRequest, by CPlayer.ID);
    //  3. round-robin in join order (player i -> truck i mod TruckCount). Players already in the session when the match
    //     loads join in CPlayer.Index order. Only until the roster closes (SFtfMatch.RosterClosed: day 1's service, or
    //     from the start of a lobby launch); after that a player in none of the above gets CFtfCrew { Truck = -1 } and
    //     spectates (ManageSpectators). A rejoiner whose truck is out also spectates, through ManageSpectators.
    // Also keeps CFtfCrewSize.EverCrewed (the truck is a contestant once anyone has crewed it).
    // Players still joining (CJoiningPlayer, no input or position yet) are skipped until they have joined. A CFtfCrew
    // left over from an earlier match (player entities persist through scene changes) is replaced.
    // No ordering attribute: AssignCrews only acts once SFtfMatch exists, so it simply starts the frame after CreateFtfMatch.
    // (An [UpdateAfter(CreateFtfMatch)] here was reported by the game as "Ignoring invalid [UpdateAfter]", i.e. unenforced.)
    public class AssignCrews : GameSystemBase, IModSystem
    {
        private EntityQuery _players;
        private EntityQuery _trucks;
        private EntityQuery _requests;
        private EntityQuery _roster;
        private readonly int[] _counts = new int[Lot.FtfLot.MaxTrucks];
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
            _trucks = GetEntityQuery(typeof(CFtfTruck), typeof(CFtfCrewSize));
            _requests = GetEntityQuery(typeof(CFtfCrewRequest));
            _roster = GetEntityQuery(typeof(CFtfRosterEntry));
        }

        protected override void OnUpdate()
        {
            if (!Has<SKitchenMarker>() || !Require(out SFtfMatch match) || match.TruckCount <= 0 || match.TruckCount > Lot.FtfLot.MaxTrucks)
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
                    if (Require(e, out CFtfCrew crew) && crew.MatchId == match.MatchId && crew.Truck >= -1 && crew.Truck < match.TruckCount)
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
                    CFtfRosterEntry found = entry != Entity.Null ? EntityManager.GetComponentData<CFtfRosterEntry>(entry) : default;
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
                        Set(e, new CFtfCrew { Truck = -1, MatchId = match.MatchId });
                        Debug.Log($"[FTF] Player {player.ID} (index {player.Index}, input source {player.InputSource}, peer name hash {nameHash})"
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
                    Set(e, new CFtfCrew { Truck = truck, MatchId = match.MatchId });
                    counts[truck]++;
                    Debug.Log($"[FTF] Player {player.ID} (index {player.Index}, input source {player.InputSource}, peer name hash {nameHash})"
                        + $" crews truck {truck} ({how})");
                }
                Set(match);
            }

            using NativeArray<Entity> trucks = _trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity t in trucks)
            {
                int index = EntityManager.GetComponentData<CFtfTruck>(t).Index;
                int count = index >= 0 && index < counts.Length ? counts[index] : 0;
                CFtfCrewSize size = EntityManager.GetComponentData<CFtfCrewSize>(t);
                if (size.Count != count)
                {
                    size.Count = count;
                    size.EverCrewed |= count > 0;
                    EntityManager.SetComponentData(t, size);
                    Debug.Log($"[FTF] Truck {index} crew size is now {count}{(count == 0 ? (size.EverCrewed ? " (crew left, inert)" : " (uncrewed, inert)") : "")}");
                }
            }
        }

        private void AddToRoster(int matchId, int playerId, int nameHash, int truck)
        {
            Entity added = EntityManager.CreateEntity(typeof(CFtfRosterEntry));
            EntityManager.SetComponentData(added, new CFtfRosterEntry { MatchId = matchId, PlayerId = playerId, PeerNameHash = nameHash, Truck = truck });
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
                CFtfRosterEntry r = EntityManager.GetComponentData<CFtfRosterEntry>(e);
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
            using NativeArray<CFtfCrewRequest> requests = _requests.ToComponentDataArray<CFtfCrewRequest>(Allocator.Temp);
            foreach (CFtfCrewRequest r in requests)
            {
                result[r.PlayerId] = r.Truck;
            }
            return result;
        }
    }

    // CFtfCrew is a mod component on player entities, which persist through scene changes, so it would ride into HQ, later
    // normal runs and anything saved with the player. Outside an FTF match it is removed. Runs in every scene; the
    // query is empty almost always.
    public class StripCrewsOutsideMatch : GenericSystemBase, IModSystem
    {
        private EntityQuery _crews;

        protected override void Initialise()
        {
            base.Initialise();
            _crews = GetEntityQuery(typeof(CFtfCrew));
        }

        protected override void OnUpdate()
        {
            if (_crews.IsEmpty || Has<SFtfMatch>() || FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            int count = _crews.CalculateEntityCount();
            EntityManager.RemoveComponent<CFtfCrew>(_crews);
            Debug.Log($"[FTF] Removed the truck crew tag from {count} players (no FTF match running)");
        }
    }
}
