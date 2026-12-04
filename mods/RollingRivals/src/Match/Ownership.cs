using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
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
    // through setup, or got past the barrier) is sent home: put on its own truck's spawn tile (inside its own kitchen).
    // v0.2.1 playtest ("players should be teleported back to their truck if they are in a rival truck at the beginning of
    // the day"): this used to put them on the tile outside the rival's back door. The first service frame catches everyone
    // left inside a rival kitchen at the end of setup; later frames are the backstop and do the same, so there is one
    // rule: a rival kitchen by day sends you home. Kitchen only (RrArea.Truck): the apron is open to rivals in service.
    // A player with no truck in this match (none assigned yet) still goes outside that truck's back door. Spectators
    // (eliminated trucks' players included) are not touched. The move is a new CPosition (ForceSnap), which
    // UpdateViewPositions sends to the owning machine as a forced position, so remote players move too.
    [UpdateAfter(typeof(ConfinePlayers))]
    public class RivalsOutOfTrucks : RestaurantSystem, IModSystem
    {
        private EntityQuery _players;
        private readonly Dictionary<int, float> _lastLog = new Dictionary<int, float>();

        // Test hook: players sent home to their own truck since the game started.
        public static int SentHome;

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
                RrTruckSpace home = crew >= 0 ? lot.Truck(crew) : null;
                LayoutPosition dest = home != null ? home.Spawn : lot.Truck(at).DoorOutside;
                EntityManager.SetComponentData(e, new CPosition(RrTruckSpace.World(dest), pos.Rotation));
                if (home != null)
                {
                    SentHome++;
                }
                int id = EntityManager.GetComponentData<CPlayer>(e).ID;
                float now = UnityEngine.Time.unscaledTime;
                if (!_lastLog.TryGetValue(id, out float last) || now - last > 5f)
                {
                    _lastLog[id] = now;
                    Debug.Log($"[RR] Ownership: player {id} (truck {crew}) was inside truck {at}'s kitchen at ({pos.Position.x:0.0},{pos.Position.z:0.0});"
                        + (home != null ? $" sent home to ({dest.x},{dest.y})" : $" moved out to ({dest.x},{dest.y})"));
                }
            }
        }
    }

    // Every machine: an invisible line across each truck's back door (between DoorInside and DoorOutside), solid during
    // service only (the HUD payload's phase V) and only for players who don't crew that truck (the payload's player ->
    // truck map). Player movement is client-authoritative (each machine walks its own players with real physics), so this
    // is what stops a rival walking in; RivalsOutOfTrucks is the host's backstop.
    //
    // v0.2.1 playtest fix (crews sometimes blocked at their own door): this used to be a solid collider with
    // Physics.IgnoreCollision pairs for the crew. The pairs proved unreliable in game: Unity drops them when a collider is
    // disabled or re-created, a collider the player picks up has none, and even with every pair re-applied before each
    // physics step and Physics.GetIgnoreCollision reporting them all set, a barrier moved away and back (pref toggled in
    // service) intermittently kept stopping its own crew in long sessions (rr-v021-doors rounds 8 and 12). So there is no
    // collider any more: before every physics step, each player view that is not the truck's crew and stands in the door
    // band is put back on the outside of the door line and loses its inward velocity. The crew is never touched, so it
    // always passes; a rival can't cross the line however it moves. The barrier objects stay (collider disabled) as
    // markers.
    public class DoorBarriers : MonoBehaviour
    {
        public static DoorBarriers Current { get; private set; }

        private const float ViewRescanSeconds = 0.5f;
        // How far outside the door line a rival's centre is kept (about the player capsule radius).
        private const float BodyRadius = 0.3f;
        // How far inside the door line a rival is still pushed back out; deeper in is the host's job (RivalsOutOfTrucks).
        private const float BandInside = 0.8f;
        private static readonly System.Reflection.FieldInfo DataField = HarmonyLib.AccessTools.Field(typeof(PlayerView), "Data");

        public readonly List<Collider> Barriers = new List<Collider>();
        public bool Solid { get; private set; }
        public int PlayersSeen { get; private set; }
        // "player id -> truck it may pass" as last applied, for the test hook.
        public readonly Dictionary<int, int> Passes = new Dictionary<int, int>();
        // Physics steps in which the barrier was enforced, for the test hook.
        public int Applied { get; private set; }
        // Times a crew member was pushed back at its own door: never by construction (test hook barrierCrewPairsMissing).
        public int CrewBlocked => 0;
        // Physics steps in which a rival was pushed back out of a door band.
        public int RivalsBlocked { get; private set; }
        // Of those, pushes of a player with no known truck (not yet in the HUD payload): pushed at every door, its own too.
        public int PushedUncrewed { get; private set; }

        private struct Door
        {
            public Vector3 Center;
            // Unit vector from inside to outside (horizontal), and one along the door line.
            public Vector3 Out;
            public Vector3 Along;
        }

        private const float DoorHalfWidth = 0.5f;
        private readonly List<Door> _doors = new List<Door>();
        private readonly Dictionary<int, int> _lastTruck = new Dictionary<int, int>();
        private PlayerView[] _views = new PlayerView[0];
        private float _nextScan;
        private bool _logged;

        public void Add(Collider marker, Vector3 inside, Vector3 outside)
        {
            marker.enabled = false;
            Barriers.Add(marker);
            Vector3 o = outside - inside;
            o.y = 0f;
            o = o.sqrMagnitude > 0f ? o.normalized : Vector3.forward;
            _doors.Add(new Door
            {
                Center = new Vector3((inside.x + outside.x) / 2f, 0f, (inside.z + outside.z) / 2f),
                Out = o,
                Along = new Vector3(o.z, 0f, -o.x),
            });
        }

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
            Refresh();
        }

        // Before every physics step, so a rival's body never integrates across the door line.
        private void FixedUpdate()
        {
            if (Refresh())
            {
                Enforce();
            }
        }

        private bool Refresh()
        {
            HudState state = RrHudClient.State;
            bool solid = RrConfig.RivalDoorBarrier && state != null && state.InMatch && state.Phase == 'V';
            if (state == null || !state.InMatch)
            {
                _lastTruck.Clear();
            }
            if (solid != Solid)
            {
                Solid = solid;
                _nextScan = 0f;
                Debug.Log($"[RR] Back-door barriers {(solid ? "up" : "down")} on this machine ({_doors.Count} doors)");
            }
            return solid;
        }

        private void Enforce()
        {
            HudState state = RrHudClient.State;
            if (state == null)
            {
                return;
            }
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + ViewRescanSeconds;
                _views = FindObjectsOfType<PlayerView>();
            }
            Applied++;
            Passes.Clear();
            int seen = 0;
            foreach (PlayerView view in _views)
            {
                if (view == null || DataField == null || !(DataField.GetValue(view) is PlayerView.ViewData data))
                {
                    continue;
                }
                seen++;
                int truck;
                if (state.PlayerTruck.TryGetValue(data.PlayerID, out int t))
                {
                    truck = t;
                    _lastTruck[data.PlayerID] = t;
                }
                else if (!_lastTruck.TryGetValue(data.PlayerID, out truck))
                {
                    truck = -1;
                }
                Passes[data.PlayerID] = truck;
                Rigidbody body = view.GetComponentInChildren<Rigidbody>();
                Vector3 p = body != null ? body.position : view.transform.position;
                for (int i = 0; i < _doors.Count; i++)
                {
                    if (i == truck)
                    {
                        continue;
                    }
                    Door door = _doors[i];
                    Vector3 rel = p - door.Center;
                    rel.y = 0f;
                    float outward = Vector3.Dot(rel, door.Out);
                    if (Mathf.Abs(Vector3.Dot(rel, door.Along)) > DoorHalfWidth + BodyRadius || outward >= BodyRadius || outward < -BandInside)
                    {
                        continue;
                    }
                    Vector3 pushed = p + ((BodyRadius - outward) * door.Out);
                    if (body != null)
                    {
                        body.position = pushed;
                        Vector3 v = body.velocity;
                        float into = Vector3.Dot(v, door.Out);
                        if (into < 0f)
                        {
                            body.velocity = v - (into * door.Out);
                        }
                    }
                    else
                    {
                        view.transform.position = pushed;
                    }
                    p = pushed;
                    RivalsBlocked++;
                    if (truck < 0)
                    {
                        PushedUncrewed++;
                    }
                }
            }
            PlayersSeen = seen;
            if (!_logged && seen > 0)
            {
                _logged = true;
                Debug.Log($"[RR] Back-door barriers: {seen} player views, passes {string.Join(", ", Passes)}");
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

        // Turns every collider under every player view off and on again, as a player view going inactive or being
        // re-created does: Unity forgets each IgnoreCollision pair with it. Returns how many colliders were cycled.
        public static int CyclePlayerColliders()
        {
            int n = 0;
            foreach (PlayerView view in Object.FindObjectsOfType<PlayerView>())
            {
                foreach (Collider c in view.GetComponentsInChildren<Collider>(false))
                {
                    if (c.enabled)
                    {
                        c.enabled = false;
                        c.enabled = true;
                        n++;
                    }
                }
            }
            return n;
        }

        // Every collider whose bounds come within `radius` of truck `truck`'s back door (the middle of its door edge), as
        // one log line each (path, type, bounds, enabled, layer, trigger) and a summary: count, and solid (enabled, not a
        // trigger, not under a player view, overlapping the doorway itself: the door edge +-0.4 along, +-0.7 across; UI layer ignored).
        public static Dictionary<string, object> DoorColliders(int truck, float radius)
        {
            RrLot lot = RrLot.Host(Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager);
            RrTruckSpace t = lot?.Truck(truck);
            if (t == null)
            {
                return null;
            }
            Vector3 centre = (RrTruckSpace.World(t.DoorInside) + RrTruckSpace.World(t.DoorOutside)) / 2f;
            centre.y = 0.5f;
            var doorway = new Bounds(centre, t.Forward.x != 0 ? new Vector3(1.4f, 0.9f, 0.8f) : new Vector3(0.8f, 0.9f, 1.4f));
            int all = 0;
            var solid = new List<string>();
            foreach (Collider c in Object.FindObjectsOfType<Collider>())
            {
                Bounds b = c.bounds;
                Vector3 closest = b.ClosestPoint(centre);
                closest.y = centre.y;
                if (Vector3.Distance(closest, centre) > radius)
                {
                    continue;
                }
                all++;
                bool player = c.GetComponentInParent<PlayerView>() != null;
                string path = c.name;
                for (Transform p = c.transform.parent; p != null && path.Length < 200; p = p.parent)
                {
                    path = p.name + "/" + path;
                }
                bool live = c.enabled && c.gameObject.activeInHierarchy && (c.attachedRigidbody == null || c.attachedRigidbody.detectCollisions);
                Debug.Log($"[RR] Door {truck} collider: {path} ({c.GetType().Name}) bounds {b.min:0.00}..{b.max:0.00} enabled {live}"
                    + $" layer {LayerMask.LayerToName(c.gameObject.layer)} trigger {c.isTrigger} player {player} components {string.Join("+", System.Linq.Enumerable.Select(c.GetComponents<Component>(), x => x.GetType().Name))}"
                    + $" renderer {(c.GetComponent<Renderer>() is Renderer r ? r.enabled.ToString() : "none")} id {c.GetInstanceID()}");
                if (!player && live && !c.isTrigger && c.gameObject.layer != LayerMask.NameToLayer("UI") && b.Intersects(doorway))
                {
                    solid.Add(path);
                }
            }
            return new Dictionary<string, object> { { "count", all }, { "solid", solid.Count }, { "solidNames", string.Join("; ", solid) } };
        }

        // Lot edge walk test: a start tile at the top of the court (topX/Z, one tile in from the lot's back edge) and a
        // target 4 tiles beyond that edge (topTargetX/Z); diagonal targets 3 tiles to either side of it (topLeftX,
        // topRightX); targets 4 tiles beyond both top corners (cornerLeftX/cornerRightX, cornerZ); a front start tile
        // two tiles beside the front door and one in (frontSideX/Z) and a target 4 beyond the front edge, 4 further out
        // to that side (frontSideTargetX/Z).
        public static Dictionary<string, object> Edges()
        {
            RrLot lot = RrLot.Host(Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager);
            if (lot == null)
            {
                return null;
            }
            int x = lot.FrontDoor.x;
            return new Dictionary<string, object>
            {
                { "topX", x }, { "topZ", lot.Bounds.MaxY - 1 },
                { "topTargetX", x }, { "topTargetZ", lot.Bounds.MaxY + 4 },
                { "frontTargetX", x }, { "frontTargetZ", lot.Bounds.MinY - 4 },
                { "topLeftX", x - 3 }, { "topRightX", x + 3 },
                { "cornerLeftX", lot.Bounds.MinX - 4 }, { "cornerRightX", lot.Bounds.MaxX + 4 }, { "cornerZ", lot.Bounds.MaxY + 4 },
                { "frontSideX", x + 2 }, { "frontSideZ", lot.Bounds.MinY + 1 },
                { "frontSideTargetX", x + 6 }, { "frontSideTargetZ", lot.Bounds.MinY - 4 },
            };
        }

        // Where a point is against the lot edge (lot.Bounds +- 0.5): inLot, edgeDistance (to the nearest edge, negative
        // outside) and doorDistance (to the front door tile, where vanilla EnforcePlayerBounds would put a stray player).
        public static Dictionary<string, object> AtEdge(float x, float z)
        {
            RrLot lot = RrLot.Host(Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager);
            if (lot == null)
            {
                return null;
            }
            float d = Mathf.Min(Mathf.Min(x - (lot.Bounds.MinX - 0.5f), (lot.Bounds.MaxX + 0.5f) - x),
                Mathf.Min(z - (lot.Bounds.MinY - 0.5f), (lot.Bounds.MaxY + 0.5f) - z));
            Vector3 door = RrTruckSpace.World(lot.FrontDoor);
            return new Dictionary<string, object>
            {
                { "inLot", d >= 0f },
                { "edgeDistance", d },
                { "doorDistance", Vector2.Distance(new Vector2(x, z), new Vector2(door.x, door.z)) },
                // LotEdge.cs: body corrections by this machine's guard, the deepest excursion past the wall's hold point,
                // and host clamps of a CPosition past the lot edge (each would have been a front-door snap).
                { "edgeCorrections", LotEdgeGuard.Current != null ? LotEdgeGuard.Current.Corrections : -1 },
                { "edgeDeepest", LotEdgeGuard.Current != null ? LotEdgeGuard.Current.Deepest : -1f },
                { "hostClamps", ClampPlayersToLot.Clamps },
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
            d["barrierApplied"] = b != null ? b.Applied : 0;
            d["barrierCrewPairsMissing"] = b != null ? b.CrewBlocked : 0;
            d["barrierRivalsBlocked"] = b != null ? b.RivalsBlocked : 0;
            d["barrierPushedUncrewed"] = b != null ? b.PushedUncrewed : 0;
            d["sentHome"] = RivalsOutOfTrucks.SentHome;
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
