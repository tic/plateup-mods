using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using RollingRivals.Hud;
using RollingRivals.Lot;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // v0.2.1-B Ownership (docs/ROADMAP_v0.2.1.md). Whose things a player may use, decided on the host for every
    // interaction attempt, plus the back-door barrier.
    //
    // A thing belongs to the truck CRrOwned names, else the truck whose area (kitchen, apron or ring) it stands in
    // (RrOwnership); things on the court (the shared dumpster) belong to nobody and anyone may use them. A player's own
    // truck is CRrCrew.Truck. For anything of another truck:
    //  - setup (night): refused, whatever it is (appliances, letters, the reroll trigger, the rename spot, the shelf);
    //    so is putting a carried appliance down anywhere in another truck's area;
    //  - service (day): refused inside the kitchen; the serving shelf (on the ring) and the apron stay open (window theft
    //    and the apron "danger zone" are intended), except Act on a grabber on the apron (vanilla InteractRotatePush turns
    //    a rotating grabber's output; Automation: Phase 2's editing is night only, so the setup rule covers it).
    // An eliminated truck's players spectate (no CIsInteractor, Spectators.cs); a spectator or a player of an eliminated
    // truck is refused everything here too.
    public static class RivalRules
    {
        public const string Setup = "setup";
        public const string Inside = "inside";
        public const string Grabber = "grabber";
        public const string Drop = "drop";
        public const string Eliminated = "eliminated";
        public const string Spectator = "spectator";
        // v0.2.1-D Nothing Under the Sun: an apron appliance switched off for the service (ApronBlackout), for everyone.
        public const string Card = "card";

        // Why the attempt is refused, or null when it is allowed.
        public static string Refusal(EntityManager em, RrLot lot, int matchId, Entity player, in CAttemptingInteraction attempt, bool day)
        {
            if (em.HasComponent<CRrSpectator>(player))
            {
                return Spectator;
            }
            int crew = -1;
            if (em.HasComponent<CRrCrew>(player))
            {
                CRrCrew c = em.GetComponentData<CRrCrew>(player);
                crew = c.MatchId == matchId ? c.Truck : -1;
            }
            if (crew >= 0)
            {
                Entity truck = RrTrucks.Find(em, crew);
                if (truck != Entity.Null && RrTrucks.IsEliminated(em, truck))
                {
                    return Eliminated;
                }
            }
            Entity target = attempt.Target;
            if (day && target != Entity.Null && em.Exists(target) && em.HasComponent<Cards.CRrCardDisabled>(target))
            {
                return Card;
            }
            if (target != Entity.Null && em.Exists(target))
            {
                int owner = RrOwnership.TruckOf(em, lot, target);
                if (owner >= 0 && owner != crew)
                {
                    if (!day)
                    {
                        return Setup;
                    }
                    RrArea area = RrArea.None;
                    if (em.HasComponent<CPosition>(target))
                    {
                        lot.Locate(em.GetComponentData<CPosition>(target).Position, out area);
                    }
                    if (area == RrArea.Truck)
                    {
                        return Inside;
                    }
                    if (attempt.Type == InteractionType.Act
                        && (em.HasComponent<CConveyPushRotatable>(target) || em.HasComponent<CConveyPushItems>(target)))
                    {
                        return Grabber;
                    }
                }
            }
            // Putting a carried appliance down: the target is usually empty floor, so the tile aimed at decides.
            if (!day && CarriesAppliance(em, player))
            {
                int at = lot.Locate(attempt.Location, out _);
                if (at >= 0 && at != crew)
                {
                    return Drop;
                }
            }
            return null;
        }

        private static bool CarriesAppliance(EntityManager em, Entity player)
        {
            if (!em.HasComponent<CItemHolder>(player))
            {
                return false;
            }
            Entity held = em.GetComponentData<CItemHolder>(player).HeldItem;
            return held != Entity.Null && em.Exists(held) && em.HasComponent<CHeldAppliance>(held);
        }

        // Test hook data: refusals per rule since the game started, and the last one.
        public static readonly Dictionary<string, int> Refused = new Dictionary<string, int>();
        public static string LastRefusal = "";
    }

    // Host: runs right after vanilla AttemptInteraction has picked each player's target, before any interaction system.
    // A refused attempt is turned into what vanilla's pause does (PauseBlocksInteractions: Result = Performed, which every
    // InteractionSystem skips), with no target, and the marks AttemptInteraction put on the target for this player
    // (CBeingActedOn/CBeingActedOnBy, CBeingGrabbed, CBeingLookedAt) are taken off, so processes don't run and nothing is
    // highlighted. Pings (Notify) are left alone; looks are refused silently (no highlight on a rival's things).
    [UpdateInGroup(typeof(PausedInteractionGroup))]
    public class RivalInteractionLock : GenericSystemBase, IModSystem
    {
        private EntityQuery _attempts;
        private readonly Dictionary<string, float> _lastLog = new Dictionary<string, float>();

        protected override void Initialise()
        {
            base.Initialise();
            _attempts = GetEntityQuery(typeof(CPlayer), typeof(CAttemptingInteraction));
        }

        protected override void OnUpdate()
        {
            if (_attempts.IsEmpty || !RrConfig.RivalLock || !Require(out SRrMatch match) || match.Ended || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            bool day = Has<SIsDayTime>();
            using NativeArray<Entity> players = _attempts.ToEntityArray(Allocator.Temp);
            foreach (Entity player in players)
            {
                CAttemptingInteraction attempt = EntityManager.GetComponentData<CAttemptingInteraction>(player);
                if (attempt.Result == InteractionResult.Performed || attempt.Type == InteractionType.Notify)
                {
                    continue;
                }
                string rule = RivalRules.Refusal(EntityManager, lot, match.MatchId, player, attempt, day);
                if (rule == null)
                {
                    continue;
                }
                Entity target = attempt.Target;
                Unmark(player, target);
                attempt.Target = Entity.Null;
                attempt.Result = InteractionResult.Performed;
                EntityManager.SetComponentData(player, attempt);
                if (attempt.Type != InteractionType.Look)
                {
                    Record(player, target, rule, attempt.Type);
                }
            }
        }

        private void Unmark(Entity player, Entity target)
        {
            if (target == Entity.Null || !EntityManager.Exists(target))
            {
                return;
            }
            if (Require(target, out CBeingGrabbed grabbed) && grabbed.Interactor == player)
            {
                EntityManager.RemoveComponent<CBeingGrabbed>(target);
            }
            if (Require(target, out CBeingLookedAt looked) && looked.Interactor == player)
            {
                EntityManager.RemoveComponent<CBeingLookedAt>(target);
            }
            if (EntityManager.HasComponent<CBeingActedOnBy>(target))
            {
                DynamicBuffer<CBeingActedOnBy> by = EntityManager.GetBuffer<CBeingActedOnBy>(target);
                for (int i = by.Length - 1; i >= 0; i--)
                {
                    if (by[i].Interactor == player)
                    {
                        by.RemoveAt(i);
                    }
                }
                if (by.Length == 0 && EntityManager.HasComponent<CBeingActedOn>(target))
                {
                    EntityManager.RemoveComponent<CBeingActedOn>(target);
                }
            }
        }

        private void Record(Entity player, Entity target, string rule, InteractionType type)
        {
            RivalRules.Refused.TryGetValue(rule, out int n);
            RivalRules.Refused[rule] = n + 1;
            int id = Require(player, out CPlayer p) ? p.ID : player.Index;
            string what = target == Entity.Null ? "the floor" : DescribeTarget(target);
            RivalRules.LastRefusal = $"{rule}: player {id} {type} on {what}";
            // A held button is refused every frame: one line a second per player, rule and target.
            string key = id + "/" + rule + "/" + target.Index;
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (!_lastLog.TryGetValue(key, out float last) || now - last > 1f)
            {
                _lastLog[key] = now;
                Debug.Log($"[RR] Ownership: {type} by player {id} on {what} refused ({rule})");
            }
        }

        private string DescribeTarget(Entity target)
        {
            int owner = RrOwnership.TruckOf(EntityManager, RrLot.Host(EntityManager), target);
            string name = Require(target, out CAppliance a) ? $"appliance {a.ID}" : $"entity {target.Index}";
            return $"truck {owner}'s {name}";
        }
    }

    // Host half of the back-door barrier: in service, a player standing in another truck's kitchen (a rival who stayed in
    // through setup, or got past the barrier) is put on the tile outside that truck's back door.
    [UpdateAfter(typeof(ConfinePlayers))]
    public class RivalsOutOfTrucks : RestaurantSystem, IModSystem
    {
        private EntityQuery _players;
        private readonly Dictionary<int, float> _lastLog = new Dictionary<int, float>();

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPlayer), typeof(CPosition) },
                None = new ComponentType[] { typeof(CRrSpectator) },
            });
        }

        protected override void OnUpdate()
        {
            if (!RrConfig.RivalDoorBarrier || !Has<SIsDayTime>() || !Require(out SRrMatch match) || match.Ended)
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            using NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp);
            foreach (Entity e in players)
            {
                CPosition pos = EntityManager.GetComponentData<CPosition>(e);
                int at = lot.Locate(pos.Position, out RrArea area);
                if (at < 0 || area != RrArea.Truck)
                {
                    continue;
                }
                int crew = -1;
                if (Require(e, out CRrCrew c) && c.MatchId == match.MatchId)
                {
                    crew = c.Truck;
                }
                if (crew == at)
                {
                    continue;
                }
                RrTruckSpace truck = lot.Truck(at);
                EntityManager.SetComponentData(e, new CPosition(RrTruckSpace.World(truck.DoorOutside), pos.Rotation));
                int id = EntityManager.GetComponentData<CPlayer>(e).ID;
                float now = UnityEngine.Time.unscaledTime;
                if (!_lastLog.TryGetValue(id, out float last) || now - last > 5f)
                {
                    _lastLog[id] = now;
                    Debug.Log($"[RR] Ownership: player {id} (truck {crew}) was inside truck {at}'s kitchen at ({pos.Position.x:0.0},{pos.Position.z:0.0});"
                        + $" moved out to ({truck.DoorOutside.x},{truck.DoorOutside.y})");
                }
            }
        }
    }

    // Every machine: one collider across each truck's back door (between DoorInside and DoorOutside), solid during
    // service only (the HUD payload's phase V) and only for players who don't crew that truck (the payload's player ->
    // truck map; Physics.IgnoreCollision per player collider, so two local players of different trucks work). Player
    // movement is client-authoritative (each machine walks its own players with real physics), so this is what stops a
    // rival walking in; RivalsOutOfTrucks is the host's backstop. Rechecked every half second (crews change rarely).
    public class DoorBarriers : MonoBehaviour
    {
        public static DoorBarriers Current { get; private set; }

        private const float RecheckSeconds = 0.5f;
        private static readonly System.Reflection.FieldInfo DataField = HarmonyLib.AccessTools.Field(typeof(PlayerView), "Data");

        public readonly List<Collider> Barriers = new List<Collider>();
        public bool Solid { get; private set; }
        public int PlayersSeen { get; private set; }
        // "player id -> truck it may pass" as last applied, for the test hook.
        public readonly Dictionary<int, int> Passes = new Dictionary<int, int>();

        private float _next;
        private bool _logged;

        private void Awake()
        {
            Current = this;
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        private void Update()
        {
            HudState state = RrHudClient.State;
            bool solid = RrConfig.RivalDoorBarrier && state != null && state.InMatch && state.Phase == 'V';
            if (solid != Solid)
            {
                Solid = solid;
                foreach (Collider c in Barriers)
                {
                    if (c != null)
                    {
                        c.enabled = solid;
                    }
                }
                _next = 0f;
                Debug.Log($"[RR] Back-door barriers {(solid ? "up" : "down")} on this machine ({Barriers.Count} doors)");
            }
            if (!solid || Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + RecheckSeconds;
            Passes.Clear();
            PlayerView[] views = FindObjectsOfType<PlayerView>();
            PlayersSeen = views.Length;
            foreach (PlayerView view in views)
            {
                if (DataField == null || !(DataField.GetValue(view) is PlayerView.ViewData data))
                {
                    continue;
                }
                int truck = state.PlayerTruck.TryGetValue(data.PlayerID, out int t) ? t : -1;
                Passes[data.PlayerID] = truck;
                Collider[] own = view.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < Barriers.Count; i++)
                {
                    if (Barriers[i] == null)
                    {
                        continue;
                    }
                    foreach (Collider c in own)
                    {
                        if (c != null)
                        {
                            Physics.IgnoreCollision(c, Barriers[i], i == truck);
                        }
                    }
                }
            }
            if (!_logged && views.Length > 0)
            {
                _logged = true;
                Debug.Log($"[RR] Back-door barriers: {views.Length} player views, passes {string.Join(", ", Passes)}");
            }
        }
    }

    // Test hook (MechChef `call RollingRivals.Match.OwnershipTestHooks.Report`): refusals by rule, the last one, the
    // barrier state on this machine, and each rotating grabber's output direction (Target) by truck area.
    public static class OwnershipTestHooks
    {
        // The apron tiles two either side of a truck's DoorOutside (the walkway tile outside the back door), so a
        // test can put appliances there that are reachable from the walkway: doorLeftX/Z, doorRightX/Z.
        public static Dictionary<string, object> Tiles(int truck)
        {
            RrLot lot = RrLot.Host(Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager);
            RrTruckSpace t = lot?.Truck(truck);
            if (t == null)
            {
                return null;
            }
            Vector3 door = RrTruckSpace.World(t.DoorOutside);
            Vector3 left = door - (2f * t.RightWorld);
            Vector3 right = door + (2f * t.RightWorld);
            return new Dictionary<string, object>
            {
                { "doorLeftX", Mathf.RoundToInt(left.x) },
                { "doorLeftZ", Mathf.RoundToInt(left.z) },
                { "doorRightX", Mathf.RoundToInt(right.x) },
                { "doorRightZ", Mathf.RoundToInt(right.z) },
            };
        }

        public static Dictionary<string, object> Report()
        {
            EntityManager em = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            var d = new Dictionary<string, object>
            {
                { "rivalLock", RrConfig.RivalLock },
                { "rivalDoorBarrier", RrConfig.RivalDoorBarrier },
                { "last", RivalRules.LastRefusal },
            };
            foreach (string rule in new[] { RivalRules.Setup, RivalRules.Inside, RivalRules.Grabber, RivalRules.Drop, RivalRules.Eliminated, RivalRules.Spectator })
            {
                d[rule] = RivalRules.Refused.TryGetValue(rule, out int n) ? n : 0;
            }
            DoorBarriers b = DoorBarriers.Current;
            d["barriers"] = b != null ? b.Barriers.Count : -1;
            d["barriersSolid"] = b != null && b.Solid;
            d["barrierPlayers"] = b != null ? b.PlayersSeen : 0;
            var grabbers = new List<object>();
            RrLot lot = RrLot.Host(em);
            using (EntityQuery q = em.CreateEntityQuery(typeof(CConveyPushRotatable), typeof(CPosition)))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    Vector3 p = em.GetComponentData<CPosition>(e).Position;
                    int truck = lot != null ? lot.Locate(p, out _) : -1;
                    grabbers.Add(new Dictionary<string, object>
                    {
                        { "truck", truck },
                        { "x", Mathf.RoundToInt(p.x) },
                        { "z", Mathf.RoundToInt(p.z) },
                        { "target", em.GetComponentData<CConveyPushRotatable>(e).Target.ToString() },
                    });
                }
            }
            d["rotatingGrabbers"] = grabbers;
            // The first rotating grabber's output in each truck's area: grabberTarget0, grabberTarget1, ...
            foreach (object o in grabbers)
            {
                var g = (Dictionary<string, object>)o;
                string key = "grabberTarget" + g["truck"];
                if (!d.ContainsKey(key))
                {
                    d[key] = g["target"];
                }
            }
            return d;
        }
    }
}
