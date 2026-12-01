using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using ModCommon;
using UnityEngine;

namespace RollingRivals.Lobby
{
    // Builds the parking lot's look on each client from the floor plan: asphalt, a yellow edge line, the lobby (LobbyView) and a
    // chain-link fence. Everything is primitives merged into a few meshes (one per material), parented to the layout view
    // so it goes away with the HQ.
    //
    // Blocking: the lot is a Garden room, so LayoutBuilder already put the vanilla fence prefab on every outer edge. Its
    // renderers are hidden here and its colliders kept; each edge also gets a box collider of our own on the fence's
    // layer, so the lot stays closed even if the fence prefab turns out to have no collider.
    public static class ParkingLotView
    {
        private const float FenceHeight = 1.2f;
        private const float WireSpacing = 0.2f;
        private const float WireThickness = 0.018f;
        private const float PaintHeight = 0.006f;
        private const float PaintY = 0.004f;
        private const float LineWidth = 0.07f;

        public static Transform Build(LayoutBuilder builder, LayoutBlueprint bp, ParkingLotLayout.Plan plan, Transform parent)
        {
            Material asphalt = ModUtil.FindMaterial("Plastic - Dark Grey", "Plastic - Black", "Metal - Black");
            Material yellow = ModUtil.FindMaterial("Plastic - Yellow", "Plastic - Orange", "Plastic - White");
            Material metal = ModUtil.FindMaterial("Metal - Shiny", "Metal", "Plastic - Light Grey", "Plastic - White");

            var root = new GameObject("RR Parking Lot");
            root.transform.SetParent(parent, false);

            var ground = new MeshBatch();
            var paintYellow = new MeshBatch();
            var fence = new MeshBatch();

            // Asphalt slabs (top at floor height), one per run of lot tiles along each row, so HQ tiles that fall inside
            // the lot rectangle are not covered.
            for (int d = 0; d < plan.Depth; d++)
            {
                int a = -plan.Left;
                while (a <= plan.RightExtent)
                {
                    if (!ParkingLotLayout.IsLot(bp[plan.Tile(a, d)]))
                    {
                        a++;
                        continue;
                    }
                    int start = a;
                    while (a <= plan.RightExtent && ParkingLotLayout.IsLot(bp[plan.Tile(a, d)]))
                    {
                        a++;
                    }
                    float from = start - 0.5f;
                    float to = a - 0.5f;
                    ground.Cube(plan.World((from + to) / 2f, d, -0.05f), plan.Facing, new Vector3(to - from, 0.1f, 1f));
                }
            }

            Paint(plan, paintYellow);
            int fenceLayer = Fence(builder, bp, plan, parent, root.transform, fence, out int fenceEdges, out int gapWalls);
            string foliage = Foliage(plan, root.transform, asphalt);
            LobbyView.Build(bp, plan, root.transform, fenceLayer);

            ground.Build(root.transform, "Asphalt", asphalt);
            paintYellow.Build(root.transform, "Paint (yellow)", yellow);
            fence.Build(root.transform, "Chain-link fence", metal);
            ParkingLotLayout.WorldRect(plan, out Vector3 min, out Vector3 max);
            Debug.Log($"[RR] Parking lot view built ({plan.Left + plan.RightExtent + 1}x{plan.Depth} at ({plan.Origin.x},{plan.Origin.y})"
                + $" facing ({plan.Forward.x},{plan.Forward.y}), world x {min.x}..{max.x}, z {min.z}..{max.z}, fence layer {fenceLayer},"
                + $" {fenceEdges} fence edges ({GateTilesBuilt} of them the gate), {gapWalls} wall pieces removed for the {plan.GapTo - plan.GapFrom + 1}-tile opening; foliage: {foliage})");
            if (gapWalls == 0)
            {
                Debug.LogWarning("[RR] Parking lot: no layout wall pieces found between the loading bay and the lot; the opening may still be blocked");
            }
            return root.transform;
        }

        // Lot space: lateral a (tile centres at integers, edges at -Left-0.5 and RightExtent+0.5), depth d (0 is the row
        // at the door, the back edge is Depth-0.5).
        private static void Paint(ParkingLotLayout.Plan plan, MeshBatch yellow)
        {
            float l = -plan.Left - 0.5f;
            float r = plan.RightExtent + 0.5f;
            float back = plan.Depth - 0.5f;
            const float inset = 0.15f;

            // Yellow edge line around the lot, broken at the opening.
            float gapL = plan.GapFrom - 0.5f;
            float gapR = plan.GapTo + 0.5f;
            if (gapL - inset > l + inset)
            {
                Line(plan, yellow, l + inset, -0.5f + inset, gapL, -0.5f + inset);
            }
            if (r - inset > gapR + inset)
            {
                Line(plan, yellow, gapR, -0.5f + inset, r - inset, -0.5f + inset);
            }
            Line(plan, yellow, l + inset, back - inset, r - inset, back - inset);
            Line(plan, yellow, l + inset, -0.5f + inset, l + inset, back - inset);
            Line(plan, yellow, r - inset, -0.5f + inset, r - inset, back - inset);
        }

        private static void Line(ParkingLotLayout.Plan plan, MeshBatch batch, float a1, float d1, float a2, float d2, float width = LineWidth)
        {
            Vector3 p1 = plan.World(a1, d1, PaintY);
            Vector3 p2 = plan.World(a2, d2, PaintY);
            Vector3 along = p2 - p1;
            float length = along.magnitude;
            if (length < 0.001f)
            {
                return;
            }
            // Extend by the width so joined lines meet without a notch.
            batch.Cube((p1 + p2) / 2f, Quaternion.LookRotation(along, Vector3.up), new Vector3(width, PaintHeight, length + width));
        }

        // Vanilla decoration appliances (KitchenLib ApplianceReferences.Tree / .Bush) used as visual props when present.
        internal const int TreeApplianceId = 532701855;
        internal const int BushApplianceId = -2135829561;

        // Decorative planting beyond the far fence: a grass strip FoliageDepth tiles deep along the lot's whole far
        // side, with trees and bushes. Outside the fence, so not walkable; no colliders. Uses the vanilla Tree/Bush
        // appliance prefabs (colliders and behaviours stripped) when available, otherwise primitives. Returns a summary.
        private static string Foliage(ParkingLotLayout.Plan plan, Transform root, Material fallbackBase)
        {
            int depth = ParkingLotLayout.FoliageDepth;
            float l = -plan.Left - 0.5f;
            float r = plan.RightExtent + 0.5f;
            float near = plan.Depth - 0.5f;
            float far = near + depth;

            Material grassMat = ModUtil.FindMaterial("Grass", "Plant", "Plastic - Green", "Plastic - Dark Green")
                ?? Tinted(fallbackBase, new Color(0.36f, 0.6f, 0.27f), "RR Grass");
            Material leafMat = ModUtil.FindMaterial("Plant", "Plastic - Dark Green", "Plastic - Green")
                ?? Tinted(fallbackBase, new Color(0.24f, 0.5f, 0.22f), "RR Leaves");
            Material barkMat = ModUtil.FindMaterial("Wood - Dark", "Wood - Default", "Wood")
                ?? Tinted(fallbackBase, new Color(0.42f, 0.28f, 0.16f), "RR Bark");

            var grass = new MeshBatch();
            var leaves = new MeshBatch();
            var bark = new MeshBatch();
            grass.Cube(plan.World((l + r) / 2f, (near + far) / 2f, -0.04f), plan.Facing, new Vector3(r - l, 0.08f, depth));

            var holder = new GameObject("Foliage");
            holder.transform.SetParent(root, false);
            GameObject treePrefab = AppliancePrefab(TreeApplianceId);
            GameObject bushPrefab = AppliancePrefab(BushApplianceId);
            int trees = 0, bushes = 0, prefabs = 0;

            // Trees on the outer line every ~3 tiles, bushes in between closer to the fence; deterministic jitter.
            int i = 0;
            for (float a = l + 1f; a <= r - 0.5f; a += 1.5f, i++)
            {
                float jitter = Hash(i) - 0.5f;
                bool tree = (i % 2) == 0;
                float d = tree ? far - 0.75f + (jitter * 0.3f) : near + 0.55f + (jitter * 0.2f);
                Vector3 pos = plan.World(a + (jitter * 0.4f), d, 0f);
                float scale = 0.85f + (Hash(i + 101) * 0.3f);
                Quaternion rot = Quaternion.Euler(0f, Hash(i + 211) * 360f, 0f);
                GameObject prefab = tree ? treePrefab : bushPrefab;
                if (prefab != null && Prop(prefab, holder.transform, pos, rot, scale))
                {
                    prefabs++;
                }
                else if (tree)
                {
                    bark.Primitive(PrimitiveType.Cylinder, pos + new Vector3(0f, 0.5f * scale, 0f), rot, new Vector3(0.18f, 0.5f, 0.18f) * scale);
                    leaves.Primitive(PrimitiveType.Sphere, pos + new Vector3(0f, 1.35f * scale, 0f), rot, new Vector3(1.1f, 1.0f, 1.1f) * scale);
                    leaves.Primitive(PrimitiveType.Sphere, pos + new Vector3(0.15f, 1.85f * scale, 0.1f), rot, new Vector3(0.75f, 0.7f, 0.75f) * scale);
                }
                else
                {
                    leaves.Primitive(PrimitiveType.Sphere, pos + new Vector3(0f, 0.3f * scale, 0f), rot, new Vector3(0.8f, 0.6f, 0.8f) * scale);
                    leaves.Primitive(PrimitiveType.Sphere, pos + new Vector3(0.25f, 0.25f * scale, -0.15f), rot, new Vector3(0.5f, 0.45f, 0.5f) * scale);
                }
                if (tree)
                {
                    trees++;
                }
                else
                {
                    bushes++;
                }
            }

            grass.Build(holder.transform, "Grass", grassMat);
            leaves.Build(holder.transform, "Leaves", leafMat);
            bark.Build(holder.transform, "Bark", barkMat);
            return $"{depth}-tile strip, {trees} trees, {bushes} bushes ({prefabs} from vanilla prefabs; tree prefab {(treePrefab != null ? "found" : "missing")},"
                + $" bush prefab {(bushPrefab != null ? "found" : "missing")}), grass material {grassMat?.name}";
        }

        internal static float Hash(int i)
        {
            uint h = (uint)i * 2654435761u;
            h ^= h >> 13;
            h *= 1274126177u;
            return (h & 0xFFFF) / 65535f;
        }

        internal static Material Tinted(Material source, Color color, string name)
        {
            Material m = source != null ? new Material(source) : new Material(Shader.Find("Standard"));
            m.name = name;
            m.color = color;
            if (m.HasProperty("_Color0"))
            {
                m.SetColor("_Color0", color);
            }
            return m;
        }

        internal static GameObject AppliancePrefab(int id)
        {
            KitchenData.GameData data = KitchenData.GameData.Main;
            return data != null && data.TryGet(id, out KitchenData.Appliance appliance) ? appliance.Prefab : null;
        }

        // Clones an appliance prefab as a pure visual: built under the inactive prefab container so no Awake runs,
        // every behaviour and collider removed, then moved into place and activated.
        internal static bool Prop(GameObject prefab, Transform parent, Vector3 localPos, Quaternion rot, float scale)
        {
            GameObject go = null;
            try
            {
                go = Object.Instantiate(prefab, ModUtil.PrefabContainer);
                foreach (MonoBehaviour behaviour in go.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    Object.DestroyImmediate(behaviour);
                }
                foreach (Collider collider in go.GetComponentsInChildren<Collider>(true))
                {
                    Object.DestroyImmediate(collider);
                }
                go.name = prefab.name + " (RR prop)";
                go.transform.SetParent(parent, false);
                go.transform.localPosition = localPos;
                go.transform.localRotation = rot;
                go.transform.localScale = Vector3.one * scale;
                if (go.GetComponentInChildren<Renderer>(true) == null)
                {
                    Object.Destroy(go);
                    return false;
                }
                go.SetActive(true);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[RR] Parking lot foliage: could not use prefab {prefab.name}: {e.Message}");
                if (go != null)
                {
                    Object.Destroy(go);
                }
                return false;
            }
        }

        // Hides the vanilla fence on each outer lot edge (keeping its colliders), adds a collider of our own, and draws a
        // chain-link panel there. Also hides the duplicate wall the Garden room builds against the HQ, and removes both
        // wall copies (renderers and colliders, by deactivating them) between the loading bay and the lot: that is the
        // opening. Returns the layer used for the colliders.
        private static int Fence(LayoutBuilder builder, LayoutBlueprint bp, ParkingLotLayout.Plan plan, Transform parent, Transform root,
            MeshBatch batch, out int fenceEdges, out int gapWalls)
        {
            gapWalls = 0;
            // Layout children by midpoint, to find the fence objects (Wall.Collider may be null for the fence prefab).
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

            int layer = -1;
            var edges = new List<(Vector3 mid, Vector3 along)>();
            var posts = new HashSet<Vector2Int>();
            foreach (Wall wall in builder.Walls)
            {
                var t1 = new LayoutPosition(Mathf.RoundToInt(wall.Tile1.x), Mathf.RoundToInt(wall.Tile1.y));
                var t2 = new LayoutPosition(Mathf.RoundToInt(wall.Tile2.x), Mathf.RoundToInt(wall.Tile2.y));
                bool lot1 = ParkingLotLayout.IsLot(bp[t1]);
                bool lot2 = ParkingLotLayout.IsLot(bp[t2]);
                if (lot1 == lot2)
                {
                    continue;
                }
                RoomType other = lot1 ? bp[t2].Type : bp[t1].Type;
                var wallKey = new Vector2Int(t1.x + t2.x, t1.y + t2.y);
                if (other == ParkingLotLayout.ExitRoomType)
                {
                    // The opening: remove every object on this edge (the loading bay's wall and the lot's copy).
                    if (byMidpoint.TryGetValue(wallKey, out List<GameObject> gapObjects))
                    {
                        foreach (GameObject go in gapObjects)
                        {
                            if (go.activeSelf)
                            {
                                go.SetActive(false);
                                gapWalls++;
                            }
                        }
                    }
                    if (wall.Collider != null && wall.Collider.gameObject.activeSelf)
                    {
                        wall.Collider.gameObject.SetActive(false);
                        gapWalls++;
                    }
                    continue;
                }
                if (LayoutHelpers.IsInside(other))
                {
                    // Garden tile -> indoor neighbour: the HQ room builds the same wall from its side. Hide ours.
                    if (lot1 && wall.Collider != null)
                    {
                        wall.Collider.gameObject.SetActive(false);
                    }
                    continue;
                }
                var mid = new Vector3((t1.x + t2.x) / 2f, 0f, (t1.y + t2.y) / 2f);
                var key = new Vector2Int(t1.x + t2.x, t1.y + t2.y);
                if (byMidpoint.TryGetValue(key, out List<GameObject> objects))
                {
                    foreach (GameObject go in objects)
                    {
                        layer = layer < 0 ? go.layer : layer;
                        foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
                        {
                            renderer.enabled = false;
                        }
                    }
                }
                if (wall.Collider != null && layer < 0)
                {
                    layer = wall.Collider.gameObject.layer;
                }
                Vector3 across = new Vector3(t2.x - t1.x, 0f, t2.y - t1.y);
                edges.Add((mid, new Vector3(across.z, 0f, -across.x)));
            }
            if (layer < 0)
            {
                layer = LayerMask.NameToLayer("Statics");
                layer = layer < 0 ? 0 : layer;
            }

            // v0.2 (playtest 1, lore): a closed double gate in the far fence behind the parked trucks, so they have a way
            // out. Purely visual: the gate edges keep their colliders.
            var gate = new HashSet<Vector2Int>();
            int gateMid = (plan.RightExtent - plan.Left) / 2;
            for (int a = gateMid - (GateTiles / 2) + 1; a <= gateMid + (GateTiles / 2); a++)
            {
                Vector3 p = plan.World(a, plan.Depth - 0.5f, 0f);
                gate.Add(new Vector2Int(Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.z * 2f)));
            }
            GateTilesBuilt = 0;
            foreach ((Vector3 mid, Vector3 along) in edges)
            {
                if (gate.Contains(new Vector2Int(Mathf.RoundToInt(mid.x * 2f), Mathf.RoundToInt(mid.z * 2f))))
                {
                    GatePanel(batch, mid, along, posts);
                    GateTilesBuilt++;
                }
                else
                {
                    Panel(batch, mid, along, posts);
                }
                var blocker = new GameObject("Fence collider");
                blocker.layer = layer;
                blocker.transform.SetParent(root, false);
                blocker.transform.localPosition = mid + new Vector3(0f, 1f, 0f);
                blocker.transform.localRotation = Quaternion.LookRotation(along, Vector3.up);
                blocker.AddComponent<BoxCollider>().size = new Vector3(0.1f, 2f, 1f);
            }
            fenceEdges = edges.Count;
            return layer;
        }

        private const int GateTiles = 6;

        // Far-fence tiles drawn as the gate in the last build (test hook and log).
        public static int GateTilesBuilt { get; private set; }

        // One tile of the closed gate: heavy posts, a top, middle and bottom rail, vertical bars and a diagonal brace.
        private static void GatePanel(MeshBatch batch, Vector3 mid, Vector3 along, HashSet<Vector2Int> posts)
        {
            Quaternion railRotation = Quaternion.LookRotation(along, Vector3.up);
            foreach (float end in new[] { -0.5f, 0.5f })
            {
                Vector3 p = mid + (along * end);
                if (posts.Add(new Vector2Int(Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.z * 2f))))
                {
                    batch.Cylinder(p + new Vector3(0f, (FenceHeight + 0.25f) / 2f, 0f), Quaternion.identity, new Vector3(0.1f, (FenceHeight + 0.25f) / 2f, 0.1f));
                }
            }
            foreach (float y in new[] { 0.08f, FenceHeight / 2f, FenceHeight + 0.05f })
            {
                batch.Cube(mid + new Vector3(0f, y, 0f), railRotation, new Vector3(0.06f, 0.06f, 1f));
            }
            for (float u = -0.4f; u <= 0.41f; u += 0.16f)
            {
                batch.Cube(mid + (along * u) + new Vector3(0f, (FenceHeight + 0.05f) / 2f, 0f), Quaternion.identity, new Vector3(0.03f, FenceHeight, 0.03f));
            }
            Vector3 b1 = mid + (along * -0.45f) + new Vector3(0f, 0.1f, 0f);
            Vector3 b2 = mid + (along * 0.45f) + new Vector3(0f, FenceHeight, 0f);
            batch.Cube((b1 + b2) / 2f, Quaternion.LookRotation(b2 - b1, Vector3.up), new Vector3(0.05f, 0.05f, (b2 - b1).magnitude));
        }

        // One tile-wide chain-link panel: posts, top and bottom rails, and a diamond mesh of thin wires.
        private static void Panel(MeshBatch batch, Vector3 mid, Vector3 along, HashSet<Vector2Int> posts)
        {
            Quaternion railRotation = Quaternion.LookRotation(along, Vector3.up);
            foreach (float end in new[] { -0.5f, 0.5f })
            {
                Vector3 p = mid + (along * end);
                if (posts.Add(new Vector2Int(Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.z * 2f))))
                {
                    batch.Cylinder(p + new Vector3(0f, (FenceHeight + 0.1f) / 2f, 0f), Quaternion.identity, new Vector3(0.07f, (FenceHeight + 0.1f) / 2f, 0.07f));
                }
            }
            batch.Cube(mid + new Vector3(0f, FenceHeight, 0f), railRotation, new Vector3(0.04f, 0.04f, 1f));
            batch.Cube(mid + new Vector3(0f, 0.05f, 0f), railRotation, new Vector3(0.03f, 0.03f, 1f));

            // Wires v = u + c and v = -u + c over u in [-0.5, 0.5], v in [0, H].
            for (float c = -0.5f + (WireSpacing / 2f); c < FenceHeight + 0.5f; c += WireSpacing)
            {
                Wire(batch, mid, along, Mathf.Max(-0.5f, -c), Mathf.Min(0.5f, FenceHeight - c), 1f, c);
                Wire(batch, mid, along, Mathf.Max(-0.5f, c - FenceHeight), Mathf.Min(0.5f, c), -1f, c);
            }
        }

        private static void Wire(MeshBatch batch, Vector3 mid, Vector3 along, float u1, float u2, float slope, float c)
        {
            if (u2 - u1 < 0.01f)
            {
                return;
            }
            Vector3 p1 = mid + (along * u1) + new Vector3(0f, (slope * u1) + c, 0f);
            Vector3 p2 = mid + (along * u2) + new Vector3(0f, (slope * u2) + c, 0f);
            Vector3 dir = p2 - p1;
            batch.Cube((p1 + p2) / 2f, Quaternion.LookRotation(dir, Vector3.up), new Vector3(WireThickness, WireThickness, dir.magnitude));
        }
    }
}
