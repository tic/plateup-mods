using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using ModCommon;
using UnityEngine;
using UnityEngine.AI;

namespace RollingRivals.Lot
{
    // Builds the match lot on every machine, right after the restaurant's layout view is first built, from the
    // floorplan the host sent (so clients follow the host with no extra sync, like the HQ parking lot). Only acts when
    // the floorplan is an RR lot (RrLot.TryRead).
    [HarmonyPatch(typeof(LayoutView), "UpdateData")]
    public static class MatchLotViewPatch
    {
        public static void Prefix(LayoutView __instance, out bool __state)
        {
            __state = __instance.IsInitialised;
        }

        public static void Postfix(LayoutView __instance, LayoutView.InitialViewData view_data, bool __state)
        {
            // Only the first UpdateData builds the geometry.
            if (__state || !__instance.IsInitialised || __instance.Builder == null || view_data.Floorplan == null)
            {
                return;
            }
            if (!RrLot.TryRead(view_data.Floorplan, out RrLot lot, out string describe))
            {
                if (describe.Length > 0)
                {
                    Debug.LogWarning($"[RR] Floorplan has RR truck rooms but is not a valid lot ({describe}); lot view not built");
                }
                return;
            }
            try
            {
                MatchLotView.Build(__instance.Builder, view_data.Floorplan, lot, __instance.transform);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[RR] Match lot view failed: {e}");
            }
        }
    }

    // The lot's look and its invisible walls:
    //  - asphalt under the whole lot and a margin around it, a white edge line broken at the customer entrance;
    //  - per truck, TruckVisual (apron and ring markings, and milestone H's truck body: a skin on the outside of the
    //    truck room's vanilla walls, which are measured here and stay as vanilla draws them);
    //  - ClientMatch, which tells this machine's client-side looks (the to-go box art) that a match is loaded;
    //  - the vanilla fence LayoutBuilder puts on the apron's outer edges (the apron is a Garden room) is switched off,
    //    renderers and colliders, so apron and ring are one walkable space;
    //  - confinement (only with RrConfig.ConfinePlayers, off since v0.2 so players reach the shared dumpster): a 2-unit-high
    //    box collider along each side of every team area (truck + apron + ring), on the layer
    //    of the vanilla walls, so the local player's own physics stops them at the edge (player movement is
    //    client-side). They are added after LayoutView.UpdateData has baked the navmesh and LayoutView never rebakes, so
    //    they don't cut the customer navmesh (verified: LayoutView never rebakes). Milestone C needs the window customer to
    //    stand on the ring tile outside the hatch, inside its truck's walls; CustomerPassThrough turns off collisions
    //    between customers and these walls so their Rigidbody isn't stopped either;
    //  - a carving navmesh obstacle over each team area but its front ring row (KeepCustomersOff), so customers walk
    //    round the teams' rings and aprons, not across them;
    //  - MatchCamera, which lets the camera zoom out far enough for the lot;
    //  - MatchWeather, which makes the rain or snow cover the whole screen round the lot;
    //  - LotDressing (v0.2): curb, sidewalks, parking bays, asphalt patches and props round the lot.
    public static class MatchLotView
    {
        // Wide enough to fill the screen round every lot: the 3- and 4-truck court lots are framed by their height, so the
        // screen shows about 20 tiles either side of the lot's middle at 16:9 (10 left the far corners bare in game).
        private const float GroundMargin = 30f;
        private const float GroundTop = -0.02f;
        private const float PaintY = 0.004f;
        private const float PaintHeight = 0.006f;
        private const float LineWidth = 0.07f;
        private const float BlockerHeight = 2f;
        private const float BlockerThickness = 0.1f;

        public static Transform Build(LayoutBuilder builder, LayoutBlueprint bp, RrLot lot, Transform parent)
        {
            Material asphalt = ModUtil.FindMaterial("Plastic - Dark Grey", "Plastic - Black", "Metal - Black");
            var materials = new TruckVisual.Materials
            {
                Apron = ModUtil.FindMaterial("Plastic - Light Grey", "Plastic - White"),
                Ring = ModUtil.FindMaterial("Plastic - Grey", "Metal - Dark", "Plastic - Light Grey"),
                White = ModUtil.FindMaterial("Plastic - White", "Paint - White"),
                Yellow = ModUtil.FindMaterial("Plastic - Yellow", "Plastic - Orange", "Plastic - White"),
                Body = Identity.TruckBody.Shared.Find(),
            };

            var root = new GameObject("RR Match Lot").transform;
            root.SetParent(parent, false);

            var ground = new MeshBatch();
            float gx1 = lot.Bounds.MinX - 0.5f - GroundMargin;
            float gx2 = lot.Bounds.MaxX + 0.5f + GroundMargin;
            float gz1 = lot.Bounds.MinY - 0.5f - GroundMargin;
            float gz2 = lot.Bounds.MaxY + 0.5f + GroundMargin;
            ground.Cube(new Vector3((gx1 + gx2) / 2f, GroundTop - 0.05f, (gz1 + gz2) / 2f), Quaternion.identity, new Vector3(gx2 - gx1, 0.1f, gz2 - gz1));
            ground.Build(root, "Asphalt", asphalt);

            var edge = new MeshBatch();
            float x1 = lot.Bounds.MinX - 0.5f;
            float x2 = lot.Bounds.MaxX + 0.5f;
            float z1 = lot.Bounds.MinY - 0.5f;
            float z2 = lot.Bounds.MaxY + 0.5f;
            Line(edge, x1, z1, lot.FrontDoor.x - 0.5f, z1);
            Line(edge, lot.FrontDoor.x + 0.5f, z1, x2, z1);
            Line(edge, x2, z1, x2, z2);
            Line(edge, x2, z2, x1, z2);
            Line(edge, x1, z2, x1, z1);
            edge.Build(root, "Lot edge", materials.White);

            // The truck rooms' own wall pieces are measured first: the truck body is a skin on their outside.
            int fences = HideApronFences(builder, bp, parent, root, out int truckWalls, out Material wallMaterial, out float wallTop, out float thickMin, out float thickMax, out float thickMedian,
                out float shortTop);
            if (wallTop > 0.3f && thickMedian > 0f)
            {
                materials.Body.WallTop = wallTop;
                materials.Body.WallHalf = thickMedian / 2f;
            }
            else
            {
                Debug.LogWarning($"[RR] Truck walls not measured (top {wallTop}); the truck skin uses {materials.Body.WallTop} high, {materials.Body.WallHalf * 2f} thick");
            }
            if (shortTop > 0.3f)
            {
                materials.Body.ShortWallTop = shortTop;
            }

            foreach (RrTruckSpace truck in lot.Trucks)
            {
                TruckVisual.Build(truck, root, materials);
            }
            string doors = HideVanillaDoors(parent, root, lot);

            int layer = WallLayer(builder);
            var blockers = new GameObject("Confinement");
            blockers.transform.SetParent(root, false);
            var colliders = new List<Collider>();
            // v0.2: only with RrConfig.ConfinePlayers (off by default), so players can reach the shared dumpster.
            if (RrConfig.ConfinePlayers)
            {
                foreach (RrTruckSpace truck in lot.Trucks)
                {
                    Confine(blockers.transform, truck.Outer, layer, colliders);
                }
            }
            // v0.2.1 (playtest): an invisible wall round the whole lot on the painted lot edge (the layout CBounds plus
            // half a tile, where vanilla EnforcePlayerBounds would otherwise snap a player who steps over it to the front
            // door, near the middle of the lot). It closes the front door too: customers pass it (CustomerPassThrough),
            // players don't. The walls alone sometimes let a player sink past the edge (LotEdge.cs, root cause), so
            // LotEdgeGuard (here) and the host's ClampPlayersToLot keep player centres inside; the front-door snap no
            // longer fires in a match.
            LotWalls(blockers.transform, lot, layer, colliders);
            blockers.AddComponent<LotEdgeGuard>().Inner = LotEdge.Inner(lot.Bounds);
            blockers.AddComponent<CustomerPassThrough>().Blockers = colliders;
            // v0.2.1-B: a barrier across each back door, solid in service for everyone but that truck's crew
            // (Match/Ownership.cs, DoorBarriers).
            Match.DoorBarriers doorBarriers = blockers.AddComponent<Match.DoorBarriers>();
            foreach (RrTruckSpace truck in lot.Trucks)
            {
                Vector3 inside = RrTruckSpace.World(truck.DoorInside);
                Vector3 outside = RrTruckSpace.World(truck.DoorOutside);
                Vector3 size = truck.Forward.x != 0 ? new Vector3(BlockerThickness, BlockerHeight, 1f) : new Vector3(1f, BlockerHeight, BlockerThickness);
                Collider door = Blocker(blockers.transform, layer, (inside + outside) / 2f, size);
                door.gameObject.name = $"Back-door barrier {truck.Index}";
                door.enabled = false;
                doorBarriers.Add(door, inside, outside);
            }
            foreach (RrTruckSpace truck in lot.Trucks)
            {
                KeepCustomersOff(blockers.transform, truck);
            }
            root.gameObject.AddComponent<MatchCamera>();
            root.gameObject.AddComponent<MatchWeather>().Lot = lot;
            root.gameObject.AddComponent<Identity.ClientMatch>();
            string dressing;
            try
            {
                dressing = LotDressing.Build(root, lot, asphalt, materials.White, materials.Yellow);
            }
            catch (System.Exception e)
            {
                dressing = "failed: " + e.Message;
                Debug.LogWarning($"[RR] Lot dressing failed: {e}");
            }

            Debug.Log($"[RR] Match lot view built: {lot.TruckCount} trucks, dressing: {dressing}, back doors: {doors}, lot {lot.Bounds}, {fences} apron fence pieces removed, truck walls {Name(wallMaterial)},"
                + $" {truckWalls} vanilla truck wall pieces kept, top {wallTop:0.00} (bottom-facing side {shortTop:0.00}), thickness {(thickMax > 0f ? thickMin : 0f):0.00}..{thickMax:0.00} (median {thickMedian:0.00}, used),"
                + $" confinement layer {LayerMask.LayerToName(layer)} ({layer}); materials asphalt {Name(asphalt)}, apron {Name(materials.Apron)},"
                + $" ring {Name(materials.Ring)}, white {Name(materials.White)}, yellow {Name(materials.Yellow)}");
            return root;
        }

        // A painted line on the ground between two points (x, z).
        internal static void Line(MeshBatch batch, float xa, float za, float xb, float zb)
        {
            var p1 = new Vector3(xa, PaintY, za);
            var p2 = new Vector3(xb, PaintY, zb);
            Vector3 along = p2 - p1;
            if (along.magnitude < 0.001f)
            {
                return;
            }
            // Extend by the width so joined lines meet without a notch.
            batch.Cube((p1 + p2) / 2f, Quaternion.LookRotation(along, Vector3.up), new Vector3(LineWidth, PaintHeight, along.magnitude + LineWidth));
        }

        // Switches off everything LayoutBuilder put on an edge between an apron tile and a tile outside the floorplan. Also
        // (milestone H) measures the truck room's own outer wall pieces (top, thickness, material), which stay as vanilla
        // draws them: the truck body (Identity.TruckBody) is a skin on their outside. Features (the hatch and the back door)
        // are not walls and stay.
        // v0.2 (playtest 1: "the back of every truck has two doors: one real and one visual-only ... I prefer the
        // visual-only door"): the vanilla door the truck room's Door feature builds (LayoutBuilder, between DoorInside and
        // DoorOutside) loses its leaves: every part whose name says door (not the frame) has its renderers and colliders
        // switched off, so the opening stays walkable and only TruckBody's open door leaves show. The frame and the wall
        // pieces round it stay. Returns a summary for the log, with the part names when none matched.
        private static string HideVanillaDoors(Transform parent, Transform root, RrLot lot)
        {
            int leaves = 0;
            var unmatched = new List<string>();
            foreach (RrTruckSpace truck in lot.Trucks)
            {
                var key = new Vector2Int(truck.DoorInside.x + truck.DoorOutside.x, truck.DoorInside.y + truck.DoorOutside.y);
                bool found = false;
                foreach (Transform child in parent)
                {
                    if (child == root)
                    {
                        continue;
                    }
                    Vector3 p = child.localPosition;
                    if (new Vector2Int(Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.z * 2f)) != key)
                    {
                        continue;
                    }
                    foreach (Transform part in child.GetComponentsInChildren<Transform>(true))
                    {
                        string n = part.name.ToLowerInvariant();
                        if (part == child || !n.Contains("door") || n.Contains("frame"))
                        {
                            continue;
                        }
                        foreach (Renderer r in part.GetComponentsInChildren<Renderer>(true))
                        {
                            r.enabled = false;
                        }
                        // The leaf is a physical swinging door (Rigidbody + HingeJoint + BoxCollider) with vanilla's
                        // PhaseWhenStuck, which turns its collider back on after we turn it off: the hidden leaf then
                        // slowed or stopped the truck's own crew (rivals are pushed away by DoorBarriers before reaching
                        // it). So the script goes too, and the body stops detecting collisions whatever the collider says.
                        foreach (MonoBehaviour b in part.GetComponentsInChildren<MonoBehaviour>(true))
                        {
                            if (b.GetType().Name == "PhaseWhenStuck")
                            {
                                b.enabled = false;
                                Object.Destroy(b);
                            }
                        }
                        foreach (Rigidbody body in part.GetComponentsInChildren<Rigidbody>(true))
                        {
                            body.isKinematic = true;
                            body.detectCollisions = false;
                        }
                        foreach (Collider c in part.GetComponentsInChildren<Collider>(true))
                        {
                            c.enabled = false;
                        }
                        found = true;
                        leaves++;
                    }
                    if (!found)
                    {
                        foreach (Transform part in child.GetComponentsInChildren<Transform>(true))
                        {
                            unmatched.Add(part.name);
                        }
                    }
                }
            }
            return unmatched.Count == 0 ? $"{leaves} vanilla door parts hidden" : $"{leaves} vanilla door parts hidden; no door part found among: {string.Join(", ", unmatched)}";
        }

        private static int HideApronFences(LayoutBuilder builder, LayoutBlueprint bp, Transform parent, Transform root, out int truckWalls, out Material wallMaterial,
            out float wallTop, out float thickMin, out float thickMax, out float thickMedian, out float shortTop)
        {
            shortTop = 0f;
            truckWalls = 0;
            wallMaterial = null;
            wallTop = 0f;
            thickMin = float.MaxValue;
            thickMax = 0f;
            var thicknesses = new List<float>();
            var byMidpoint = new Dictionary<Vector2Int, List<GameObject>>();
            foreach (Transform child in parent)
            {
                if (child == root)
                {
                    continue;
                }
                Vector3 p = child.localPosition;
                var key = new Vector2Int(Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.z * 2f));
                if (!byMidpoint.TryGetValue(key, out List<GameObject> list))
                {
                    list = new List<GameObject>();
                    byMidpoint[key] = list;
                }
                list.Add(child.gameObject);
            }
            int hidden = 0;
            foreach (Wall wall in builder.Walls)
            {
                var t1 = new LayoutPosition(Mathf.RoundToInt(wall.Tile1.x), Mathf.RoundToInt(wall.Tile1.y));
                var t2 = new LayoutPosition(Mathf.RoundToInt(wall.Tile2.x), Mathf.RoundToInt(wall.Tile2.y));
                if (IsTruck(bp[t1]) != IsTruck(bp[t2]) && byMidpoint.TryGetValue(new Vector2Int(t1.x + t2.x, t1.y + t2.y), out List<GameObject> walls))
                {
                    // Milestone H: the truck room's walls stay as vanilla draws them; their size is measured for the skin.
                    bool alongX = t1.y != t2.y;
                    // Vanilla already draws the side facing the bottom of the screen (the outside tile below the truck
                    // tile on z) with short walls, like a restaurant's front wall; its top is measured on its own.
                    bool bottomSide = (IsTruck(bp[t1]) ? t2 : t1).y < (IsTruck(bp[t1]) ? t1 : t2).y;
                    foreach (GameObject go in walls)
                    {
                        foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
                        {
                            if (!renderer.enabled)
                            {
                                continue;
                            }
                            Bounds rb = renderer.bounds;
                            float thick = alongX ? rb.size.z : rb.size.x;
                            float along = alongX ? rb.size.x : rb.size.z;
                            wallMaterial = wallMaterial != null ? wallMaterial : renderer.sharedMaterial;
                            truckWalls++;
                            // Wall panels (about a tile long); posts and trims are shorter.
                            if (along > 0.6f)
                            {
                                float top = rb.max.y - parent.position.y;
                                if (bottomSide)
                                {
                                    shortTop = Mathf.Max(shortTop, top);
                                }
                                else
                                {
                                    wallTop = Mathf.Max(wallTop, top);
                                }
                                thickMax = Mathf.Max(thickMax, thick);
                                thickMin = Mathf.Min(thickMin, thick);
                                thicknesses.Add(thick);
                            }
                        }
                    }
                    continue;
                }
                if (!IsApron(bp[t1]) || bp.Tiles.ContainsKey(t2))
                {
                    continue;
                }
                if (byMidpoint.TryGetValue(new Vector2Int(t1.x + t2.x, t1.y + t2.y), out List<GameObject> objects))
                {
                    foreach (GameObject go in objects)
                    {
                        if (go.activeSelf)
                        {
                            go.SetActive(false);
                            hidden++;
                        }
                    }
                }
                if (wall.Collider != null && wall.Collider.gameObject.activeSelf)
                {
                    wall.Collider.gameObject.SetActive(false);
                    hidden++;
                }
            }
            thicknesses.Sort();
            thickMedian = thicknesses.Count > 0 ? thicknesses[thicknesses.Count / 2] : 0f;
            return hidden;
        }

        private static bool IsTruck(Room room) => room.ID >= RrLot.TruckRoomIdBase && room.ID < RrLot.TruckRoomIdBase + RrLot.MaxTrucks;

        private static bool IsApron(Room room) => room.ID >= RrLot.ApronRoomIdBase && room.ID < RrLot.ApronRoomIdBase + RrLot.MaxTrucks;

        private static int WallLayer(LayoutBuilder builder)
        {
            foreach (Wall wall in builder.Walls)
            {
                if (wall.Collider != null)
                {
                    return wall.Collider.gameObject.layer;
                }
            }
            int statics = LayerMask.NameToLayer("Statics");
            return statics < 0 ? 0 : statics;
        }

        private static void Confine(Transform parent, TileRect area, int layer, List<Collider> colliders)
        {
            float x1 = area.MinX - 0.5f;
            float x2 = area.MaxX + 0.5f;
            float z1 = area.MinY - 0.5f;
            float z2 = area.MaxY + 0.5f;
            colliders.Add(Blocker(parent, layer, new Vector3((x1 + x2) / 2f, 0f, z1), new Vector3(x2 - x1, BlockerHeight, BlockerThickness)));
            colliders.Add(Blocker(parent, layer, new Vector3((x1 + x2) / 2f, 0f, z2), new Vector3(x2 - x1, BlockerHeight, BlockerThickness)));
            colliders.Add(Blocker(parent, layer, new Vector3(x1, 0f, (z1 + z2) / 2f), new Vector3(BlockerThickness, BlockerHeight, z2 - z1)));
            colliders.Add(Blocker(parent, layer, new Vector3(x2, 0f, (z1 + z2) / 2f), new Vector3(BlockerThickness, BlockerHeight, z2 - z1)));
        }

        private const float LotWallThickness = 4f;

        // Four walls whose inner faces lie on the lot edge (lot.Bounds +- 0.5), 4 units thick so no single physics step
        // tunnels through (LotEdgeGuard undoes any sinking in).
        private static void LotWalls(Transform parent, RrLot lot, int layer, List<Collider> colliders)
        {
            float x1 = lot.Bounds.MinX - 0.5f;
            float x2 = lot.Bounds.MaxX + 0.5f;
            float z1 = lot.Bounds.MinY - 0.5f;
            float z2 = lot.Bounds.MaxY + 0.5f;
            float t = LotWallThickness;
            float w = x2 - x1 + (2f * t);
            float d = z2 - z1 + (2f * t);
            var walls = new List<Collider>
            {
                Blocker(parent, layer, new Vector3((x1 + x2) / 2f, 0f, z1 - (t / 2f)), new Vector3(w, BlockerHeight, t)),
                Blocker(parent, layer, new Vector3((x1 + x2) / 2f, 0f, z2 + (t / 2f)), new Vector3(w, BlockerHeight, t)),
                Blocker(parent, layer, new Vector3(x1 - (t / 2f), 0f, (z1 + z2) / 2f), new Vector3(t, BlockerHeight, d)),
                Blocker(parent, layer, new Vector3(x2 + (t / 2f), 0f, (z1 + z2) / 2f), new Vector3(t, BlockerHeight, d)),
            };
            foreach (Collider c in walls)
            {
                c.gameObject.name = "Lot wall";
            }
            colliders.AddRange(walls);
        }

        // A carving navmesh obstacle over the team area minus its front ring row (the window tile and the tiles beside
        // it), so customers' paths go round a team's ring and apron instead of cutting across them on the way into or out
        // of the court (only the truck walls are in the baked navmesh). The navmesh is local to every machine, like the
        // NavMeshAgents walking on it, so this is built on every machine. The host's agents decide where customers really
        // are (CRequiresView.PhysicsDriven).
        private static void KeepCustomersOff(Transform parent, RrTruckSpace truck)
        {
            TileRect? area = null;
            foreach (LayoutPosition p in truck.Outer.Tiles())
            {
                if (truck.LocalOf(p).y >= 0)
                {
                    var tile = new TileRect(p.x, p.y, p.x, p.y);
                    area = area.HasValue ? area.Value.Union(tile) : tile;
                }
            }
            if (!area.HasValue)
            {
                return;
            }
            TileRect r = area.Value;
            var go = new GameObject($"Customer obstacle {truck.Index}");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3((r.MinX + r.MaxX) / 2f, BlockerHeight / 2f, (r.MinY + r.MaxY) / 2f);
            NavMeshObstacle obstacle = go.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = new Vector3(r.Width, BlockerHeight, r.Depth);
            obstacle.carveOnlyStationary = true;
            obstacle.carving = true;
        }

        private static Collider Blocker(Transform parent, int layer, Vector3 bottomCentre, Vector3 size)
        {
            var go = new GameObject("Confinement wall") { layer = layer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = bottomCentre + new Vector3(0f, size.y / 2f, 0f);
            BoxCollider box = go.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        private static string Name(Material m) => m != null ? m.name : "missing";
    }

    // Lets customers through the confinement walls. Customers are steered by a NavMeshAgent but carry a Rigidbody that is
    // non-kinematic while the game runs (CustomerView.UpdateData sets isKinematic = IsPaused), so a plain collider could
    // physically stop one on its way to the window tile, which is on the ring, inside its truck's walls.
    //
    // A Harmony postfix on CustomerView.UpdateData (called when a customer view is set up and whenever its data
    // changes, on every machine) hands each customer view to the live lot once; that turns off collisions between the
    // customer's colliders and every confinement wall before the customer can reach one. Nothing polls. A marker on the
    // customer remembers which lot it was registered with, so a pooled view reused in a later match is registered again.
    // When the lot view is destroyed (scene change) Current goes back to null and the postfix does nothing.
    public class CustomerPassThrough : MonoBehaviour
    {
        public static CustomerPassThrough Current { get; private set; }

        public List<Collider> Blockers = new List<Collider>();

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

        public void Register(CustomerView customer)
        {
            var mark = customer.GetComponent<PassThroughMark>();
            if (mark != null && mark.Lot == GetInstanceID())
            {
                return;
            }
            if (mark == null)
            {
                mark = customer.gameObject.AddComponent<PassThroughMark>();
            }
            mark.Lot = GetInstanceID();
            Collider[] own = customer.GetComponentsInChildren<Collider>(true);
            foreach (Collider c in own)
            {
                foreach (Collider blocker in Blockers)
                {
                    if (c != null && blocker != null)
                    {
                        Physics.IgnoreCollision(c, blocker, true);
                    }
                }
            }
            if (!_logged)
            {
                _logged = true;
                Debug.Log($"[RR] Confinement walls ignore customer colliders (first customer: {own.Length} colliders, layer"
                    + $" {LayerMask.LayerToName(customer.gameObject.layer)})");
            }
        }
    }

    internal sealed class PassThroughMark : MonoBehaviour
    {
        public int Lot;
    }

    [HarmonyPatch(typeof(CustomerView), "UpdateData")]
    public static class CustomerPassThroughPatch
    {
        public static void Postfix(CustomerView __instance)
        {
            CustomerPassThrough lot = CustomerPassThrough.Current;
            if (lot != null && __instance != null)
            {
                lot.Register(__instance);
            }
        }
    }
}
