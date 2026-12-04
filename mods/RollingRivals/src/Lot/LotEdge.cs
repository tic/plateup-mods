using System.Collections;
using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lot
{
    // v0.2.1 playtest fix ("walking out of the bounds of the map teleports the player to a spot near the middle; there
    // should simply be an invisible wall"). Three layers keep a player on the lot without the front-door teleport:
    //
    //  1. MatchLotView.LotWalls: thick invisible walls whose inner faces lie on the painted lot edge (lot.Bounds +- 0.5).
    //  2. LotEdgeGuard (every machine): before and after every physics step, a player body whose centre is further out
    //     than the wall would hold it (edge - EdgeMargin) is put back there and loses its outward velocity.
    //  3. ClampPlayersToLot (host): right before vanilla EnforcePlayerBounds, a player CPosition outside the lot edge is
    //     moved to the nearest point inside it (ForceSnap), so the vanilla snap to the front door never fires in a match.
    //
    // Root cause of the intermittent teleports (rr-v021-doors "EDGE ... stopped at the wall" flakes): the walls' inner
    // face was exactly vanilla's snap threshold (CBounds expanded by 0.5), so the wall only held a player whose capsule
    // never sank more than its radius into it. Vanilla walks players with Rigidbody.AddForce(forward * speed *
    // Time.deltaTime) from Update, so a long frame (a hitch) gives one big push; discrete collision then lets the body
    // sink past the face (or, at high speed, through a 1-unit wall) before depenetration, and the host's next
    // EnforcePlayerBounds saw the reported position outside and snapped it to the front door.
    public static class LotEdge
    {
        // About the player capsule radius: where a wall holds a player's centre.
        public const float EdgeMargin = 0.3f;

        // The playable rectangle for player centres (x, z): the lot edge minus EdgeMargin.
        public static Rect Inner(TileRect lot) => Rect.MinMaxRect(
            lot.MinX - 0.5f + EdgeMargin, lot.MinY - 0.5f + EdgeMargin, lot.MaxX + 0.5f - EdgeMargin, lot.MaxY + 0.5f - EdgeMargin);

        public static bool Clamp(Rect r, ref Vector3 p)
        {
            float x = Mathf.Clamp(p.x, r.xMin, r.xMax);
            float z = Mathf.Clamp(p.z, r.yMin, r.yMax);
            if (x == p.x && z == p.z)
            {
                return false;
            }
            p.x = x;
            p.z = z;
            return true;
        }

        // How far outside the rectangle a point is (0 inside).
        public static float Outside(Rect r, Vector3 p) => Mathf.Max(
            Mathf.Max(r.xMin - p.x, p.x - r.xMax), Mathf.Max(Mathf.Max(r.yMin - p.z, p.z - r.yMax), 0f));
    }

    // Every machine (added by MatchLotView): keeps player bodies inside the lot walls, before and after every physics
    // step, so even a step that sinks into or tunnels through a wall is undone before the position is reported.
    public class LotEdgeGuard : MonoBehaviour
    {
        public static LotEdgeGuard Current { get; private set; }

        private const float ViewRescanSeconds = 0.5f;
        // Corrections are only made (and counted) past this much beyond the wall's hold point, so the guard never fights
        // a wall that is doing its job.
        private const float Slack = 0.02f;
        private const int MaxLogs = 20;

        public Rect Inner;
        // Test hook counters: corrections, and the deepest excursion past the hold point seen (world units).
        public int Corrections { get; private set; }
        public float Deepest { get; private set; }

        private PlayerView[] _views = new PlayerView[0];
        private float _nextScan;
        private int _logs;
        private readonly WaitForFixedUpdate _afterPhysics = new WaitForFixedUpdate();

        private void Awake()
        {
            Current = this;
        }

        private void OnEnable()
        {
            StartCoroutine(AfterPhysics());
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        private void FixedUpdate()
        {
            Enforce("before step");
        }

        private IEnumerator AfterPhysics()
        {
            while (true)
            {
                yield return _afterPhysics;
                Enforce("after step");
            }
        }

        private void Enforce(string when)
        {
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + ViewRescanSeconds;
                _views = FindObjectsOfType<PlayerView>();
            }
            Rect slack = new Rect(Inner.xMin - Slack, Inner.yMin - Slack, Inner.width + (2f * Slack), Inner.height + (2f * Slack));
            foreach (PlayerView view in _views)
            {
                if (view == null)
                {
                    continue;
                }
                Rigidbody body = view.GetComponentInChildren<Rigidbody>();
                Vector3 p = body != null ? body.position : view.transform.position;
                float depth = LotEdge.Outside(Inner, p);
                if (LotEdge.Outside(slack, p) <= 0f)
                {
                    continue;
                }
                Vector3 from = p;
                LotEdge.Clamp(Inner, ref p);
                Vector3 v = Vector3.zero;
                if (body != null)
                {
                    v = body.velocity;
                    body.position = p;
                    // Drop the outward velocity on each clamped axis.
                    if ((from.x > Inner.xMax && v.x > 0f) || (from.x < Inner.xMin && v.x < 0f))
                    {
                        body.velocity = new Vector3(0f, body.velocity.y, body.velocity.z);
                    }
                    if ((from.z > Inner.yMax && v.z > 0f) || (from.z < Inner.yMin && v.z < 0f))
                    {
                        body.velocity = new Vector3(body.velocity.x, body.velocity.y, 0f);
                    }
                }
                view.transform.position = new Vector3(p.x, view.transform.position.y, p.z);
                Corrections++;
                Deepest = Mathf.Max(Deepest, depth);
                if (_logs < MaxLogs)
                {
                    _logs++;
                    Debug.Log($"[RR] Lot edge: player body {depth:0.000} past the wall's hold point {when} at ({from.x:0.00},{from.z:0.00}),"
                        + $" velocity ({v.x:0.0},{v.z:0.0}), frame dt {Time.deltaTime:0.000}s (fixed {Time.fixedDeltaTime:0.000}s); put back at ({p.x:0.00},{p.z:0.00})");
                }
            }
        }
    }

    // Host: a player outside the lot edge is clamped to the nearest point inside it before vanilla EnforcePlayerBounds
    // (which would snap them to the front door) runs. Covers clients whose own guard missed a step and old positions
    // still in flight. Only in a match; the lobby and HQ keep vanilla's behaviour.
    [UpdateBefore(typeof(EnforcePlayerBounds))]
    public class ClampPlayersToLot : RestaurantSystem, IModSystem
    {
        private EntityQuery _players;
        private readonly Dictionary<int, float> _lastLog = new Dictionary<int, float>();

        // Test hook counter: host clamps this session.
        public static int Clamps { get; private set; }

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            Rect inner = LotEdge.Inner(lot.Bounds);
            // Only positions past the lot edge itself (the snap threshold) are clamped; the wall's hold point is inside it.
            Rect edge = new Rect(inner.xMin - LotEdge.EdgeMargin, inner.yMin - LotEdge.EdgeMargin,
                inner.width + (2f * LotEdge.EdgeMargin), inner.height + (2f * LotEdge.EdgeMargin));
            using NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp);
            foreach (Entity e in players)
            {
                CPosition pos = EntityManager.GetComponentData<CPosition>(e);
                Vector3 p = pos.Position;
                if (LotEdge.Outside(edge, p) <= 0f)
                {
                    continue;
                }
                Vector3 from = p;
                LotEdge.Clamp(inner, ref p);
                EntityManager.SetComponentData(e, new CPosition(p, pos.Rotation));
                Clamps++;
                int id = EntityManager.GetComponentData<CPlayer>(e).ID;
                float now = UnityEngine.Time.unscaledTime;
                if (!_lastLog.TryGetValue(id, out float last) || now - last > 5f)
                {
                    _lastLog[id] = now;
                    Debug.Log($"[RR] Lot edge: player {id} was outside the lot at ({from.x:0.00},{from.z:0.00}); clamped to ({p.x:0.00},{p.z:0.00}) instead of vanilla's front-door snap");
                }
            }
        }
    }
}
