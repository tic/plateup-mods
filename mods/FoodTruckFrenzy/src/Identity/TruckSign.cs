using Kitchen;
using KitchenData;
using TMPro;
using UnityEngine;

namespace FoodTruckFrenzy.Identity
{
    // The truck's name sign (user decision 2026-11-26): the sign a normal restaurant shows its name on. Vanilla puts that
    // sign, the Nameplate appliance (KM NameplateView: a TextMeshPro on a wooden board), one tile out from the front wall
    // beside the front door (KC Decorator.GetNameplateTile, used by every vanilla decorator), on the street side, which is
    // the side facing the bottom of the screen. FTF does the same per truck:
    //  - in a match the truck's vanilla Nameplate appliance (Nameplates.cs, which also handles renaming) stands on the tile
    //    BottomSide gives, so vanilla draws it on every machine from CRenameRestaurant, the truck's name;
    //  - in HQ the parked trucks get a copy of the same prefab (Build) at the same place against their wall, showing the
    //    truck's colour (they have no name until the match starts).
    public static class TruckSign
    {
        public struct Mount
        {
            // Where the sign stands: the middle of an end tile's edge on the side facing the bottom of the screen, the
            // outward direction of that side, and the tile just outside it (world, y 0).
            public Vector3 WallPoint;
            public Vector3 Outward;
            public Vector3 OutsideTile;
            // How much wall the sign may span along the side, centred on WallPoint.
            public float Span;
        }

        public struct Mounts
        {
            public Mount Bottom;
            // A second sign over the serving window (user idea 2026-11-26, for first-person players across the court),
            // only when the hatch side is not the bottom-facing side: never two signs on one wall.
            public bool HasHatch;
            public Mount Hatch;
        }

        // THE one place that decides where a truck's signs go, from its footprint (world rectangle, tile edges) and its
        // hatch (outward direction, and the middle of the hatch's outer wall edge). The camera always looks along +z, so
        // the side facing the bottom of the screen is the footprint's min-z side whatever way the truck is turned: a long
        // side when it lies across the screen, a short end (3 tiles) when it stands up the screen. Right for all four hatch
        // facings (TruckSign.CheckFacings is the test hook).
        // The sign over the window may overhang the 1-tile window onto the wall either side.
        public const float HatchSignSpan = 1.9f;

        // doorWallPoint: the middle of the back door's wall edge, if the truck has one; when the back door is on the
        // bottom-facing side the sign keeps clear of it as it does of the window.
        public static Mounts For(Rect footprint, Vector3 hatchFacing, Vector3 hatchWallPoint, Vector3? doorWallPoint = null)
        {
            bool hatchIsBottom = hatchFacing.z < -0.5f;
            bool doorIsBottom = !hatchIsBottom && doorWallPoint.HasValue && Mathf.Abs(doorWallPoint.Value.z - footprint.yMin) < 0.1f;
            Vector3? avoid = hatchIsBottom ? hatchWallPoint : doorIsBottom ? doorWallPoint : null;
            var m = new Mounts { Bottom = BottomSide(footprint, avoid) };
            if (!hatchIsBottom)
            {
                Vector3 outward = new Vector3(Mathf.Round(hatchFacing.x), 0f, Mathf.Round(hatchFacing.z));
                m.HasHatch = true;
                m.Hatch = new Mount
                {
                    WallPoint = new Vector3(hatchWallPoint.x, 0f, hatchWallPoint.z),
                    Outward = outward,
                    OutsideTile = new Vector3(hatchWallPoint.x, 0f, hatchWallPoint.z) + (outward * 0.5f),
                    // Never past its own wall, so it can't overhang a corner onto the bottom-facing side's sign.
                    Span = Mathf.Min(HatchSignSpan, (Mathf.Abs(outward.x) > 0.5f ? footprint.height : footprint.width) - 0.2f),
                };
            }
            return m;
        }

        // The bottom-facing side's mount. If the window is on that side (avoid), the sign spans the wall between the window
        // and the farther end (ties: the +x end), and the nameplate entity stands on the end tile; otherwise the sign is
        // centred on the side and spans it, the entity on its middle tile.
        public static Mount BottomSide(Rect footprint, Vector3? avoid)
        {
            float z = footprint.yMin;
            float first = footprint.xMin + 0.5f;
            float last = footprint.xMax - 0.5f;
            float tile = first + Mathf.Floor(footprint.width / 2f);
            float centre = footprint.center.x;
            float span = footprint.width;
            if (avoid.HasValue)
            {
                bool toFirst = Mathf.Abs(avoid.Value.x - first) > Mathf.Abs(avoid.Value.x - last) + 0.01f;
                tile = toFirst ? first : last;
                float windowEdge = avoid.Value.x + (toFirst ? -0.5f : 0.5f);
                float end = toFirst ? footprint.xMin : footprint.xMax;
                centre = (windowEdge + end) / 2f;
                span = Mathf.Abs(end - windowEdge);
            }
            return new Mount
            {
                WallPoint = new Vector3(centre, 0f, z),
                Outward = Vector3.back,
                OutsideTile = new Vector3(tile, 0f, z - 0.5f),
                Span = span,
            };
        }

        public sealed class FacingCheck
        {
            public string truck;
            public string hatch;
            public float bottomX;
            public float bottomZ;
            public bool hasHatch;
            public float hatchX;
            public float hatchZ;
            public float hatchOutX;
            public float hatchOutZ;
        }

        // Test hook: the mounts For gives for a 5x3 truck lying across the screen (x 0..5, z 0..3) and a 3x5 one standing
        // up it (x 0..3, z 0..5), with the hatch in the middle of each of the four sides.
        public static System.Collections.Generic.List<FacingCheck> CheckFacings()
        {
            var list = new System.Collections.Generic.List<FacingCheck>();
            void Add(string truck, Rect r, string hatch, Vector3 facing)
            {
                Vector3 mid = new Vector3(r.center.x + (facing.x * r.width / 2f), 0f, r.center.y + (facing.z * r.height / 2f));
                Mounts m = For(r, facing, mid);
                list.Add(new FacingCheck
                {
                    truck = truck,
                    hatch = hatch,
                    bottomX = m.Bottom.WallPoint.x,
                    bottomZ = m.Bottom.WallPoint.z,
                    hasHatch = m.HasHatch,
                    hatchX = m.HasHatch ? m.Hatch.WallPoint.x : 0f,
                    hatchZ = m.HasHatch ? m.Hatch.WallPoint.z : 0f,
                    hatchOutX = m.HasHatch ? m.Hatch.Outward.x : 0f,
                    hatchOutZ = m.HasHatch ? m.Hatch.Outward.z : 0f,
                });
            }
            Rect across = Rect.MinMaxRect(0f, 0f, 5f, 3f);
            Rect up = Rect.MinMaxRect(0f, 0f, 3f, 5f);
            foreach ((Rect r, string name) in new[] { (across, "across"), (up, "up") })
            {
                Add(name, r, "-z", Vector3.back);
                Add(name, r, "+z", Vector3.forward);
                Add(name, r, "-x", Vector3.left);
                Add(name, r, "+x", Vector3.right);
            }
            return list;
        }

        private static bool _logged;

        // The vanilla Nameplate prefab's board: about 1 wide and 0.55 high, from 0.86 to 1.41 above its origin, its back
        // 0.33 behind it (logged by Build: "[FTF] Truck sign: ...").
        private const float BoardWidth = 1f;
        private const float BoardHeight = 0.55f;
        private const float BoardBottom = 0.86f;
        private const float BoardBack = 0.33f;
        private const float FrameMargin = 0.12f;
        private const float FrameDepth = 0.02f;

        // The board's scale: as wide as span allows (95%), and as tall as height allows but at most 1.3 times that (and
        // at least 0.8 times: a low wall narrows the board rather than squashing its letters), so
        // the vanilla board is stretched a little upright where the wall is tall (taller letters read better from the
        // ~50 degree camera, which foreshortens vertical faces).
        public static Vector3 FitScale(float span, float height)
        {
            float tall = height / BoardHeight;
            float x = Mathf.Max(0.5f, Mathf.Min(span * 0.95f / BoardWidth, tall / 0.8f));
            float y = Mathf.Max(0.4f, Mathf.Min(tall, x * 1.3f));
            return new Vector3(x, y, x);
        }

        // A copy of the vanilla Nameplate appliance's prefab (view behaviours and colliders removed), scaled by scale, flat
        // against the wall at the mount: facing out of the wall, its back gap outside the wall line, its board's bottom at
        // bottomY. Its text keeps vanilla's font and look; it shrinks to fit and wraps (auto-size between 40% and 250% of
        // vanilla's size). Returns the text, or null if the prefab isn't there.
        public static TextMeshPro Build(Transform parent, Mount mount, Vector3 scale, float gap, float bottomY, Material frame)
        {
            if (!GameData.Main.TryGet(AssetReference.Nameplate, out Appliance nameplate) || nameplate.Prefab == null)
            {
                Debug.LogWarning("[FTF] No vanilla Nameplate prefab: trucks have no drawn sign");
                return null;
            }
            var holder = new GameObject("FTF Truck sign");
            holder.SetActive(false);
            holder.transform.SetParent(parent, false);
            holder.transform.rotation = Quaternion.LookRotation(-mount.Outward, Vector3.up);
            holder.transform.position = mount.WallPoint + (mount.Outward * (gap + (BoardBack * scale.z))) + (Vector3.up * (bottomY - (BoardBottom * scale.y)));
            holder.transform.localScale = scale;
            GameObject copy = Object.Instantiate(nameplate.Prefab, holder.transform, false);
            foreach (MonoBehaviour behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!(behaviour is TMP_Text) && !(behaviour is TMP_SubMesh))
                {
                    Object.DestroyImmediate(behaviour);
                }
            }
            foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(collider);
            }
            // A light frame round the board, for contrast with orange and brown truck colours (the board is brown wood).
            if (frame != null)
            {
                var batch = new MeshBatch();
                float w = (BoardWidth * scale.x) + FrameMargin;
                float hgt = (BoardHeight * scale.y) + FrameMargin;
                Vector3 centre = mount.WallPoint + (mount.Outward * (gap - (FrameDepth / 2f))) + (Vector3.up * (bottomY + (BoardHeight * scale.y / 2f)));
                batch.Cube(centre, Quaternion.LookRotation(-mount.Outward, Vector3.up), new Vector3(w, hgt, FrameDepth));
                // Built in world coordinates under a child placed at the world origin.
                var space = new GameObject("FTF Truck sign frame").transform;
                space.SetParent(parent, false);
                space.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                batch.Build(space, "Frame", frame);
            }
            holder.SetActive(true);
            TextMeshPro text = copy.GetComponentInChildren<TextMeshPro>(true);
            if (text != null)
            {
                float size = text.fontSize;
                text.enableWordWrapping = true;
                text.enableAutoSizing = true;
                text.fontSizeMin = size * 0.4f;
                text.fontSizeMax = size * 2.5f;
                text.overflowMode = TextOverflowModes.Ellipsis;
                // Use the whole board: vanilla's text box leaves wide margins for a short restaurant name.
                text.margin = Vector4.zero;
                text.rectTransform.sizeDelta = new Vector2(text.rectTransform.sizeDelta.x * 1.1f, text.rectTransform.sizeDelta.y * 1.15f);
            }
            if (!_logged)
            {
                _logged = true;
                var parts = new System.Collections.Generic.List<string>();
                foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    Bounds b = r.bounds;
                    parts.Add($"{r.name} (x {b.min.x:0.00}..{b.max.x:0.00}, y {b.min.y:0.00}..{b.max.y:0.00}, z {b.min.z:0.00}..{b.max.z:0.00})");
                }
                Debug.Log($"[FTF] Truck sign: copy of vanilla Nameplate prefab '{nameplate.Prefab.name}' at scale {scale}, text {(text != null ? $"found (vanilla size {text.fontSize:0.00}, rect {text.rectTransform.sizeDelta})" : "missing")};"
                    + $" renderers {string.Join(", ", parts)}");
            }
            return text;
        }
    }
}

namespace FoodTruckFrenzy.Identity
{
    // In a match the truck's vanilla Nameplate appliance stays the rename target (Act on its tile opens vanilla's text
    // box), but its own small sign is hidden (renderers and colliders) on every machine: TruckSign's larger copies show
    // the name instead, and TruckVisual draws a small rename marker on the plate's tile. Only
    // trucks have nameplates in a match.
    [HarmonyLib.HarmonyPatch(typeof(Kitchen.NameplateView), "UpdateData")]
    public static class HideMatchNameplates
    {
        public static void Postfix(Kitchen.NameplateView __instance)
        {
            if (ClientMatch.Active)
            {
                Hide(__instance);
            }
        }

        public static void Hide(Kitchen.NameplateView view)
        {
            foreach (UnityEngine.Renderer r in view.GetComponentsInChildren<UnityEngine.Renderer>(true))
            {
                r.enabled = false;
            }
            // Nothing to bump into either: players walk over the rename spot (TruckVisual marks it on the ground).
            foreach (UnityEngine.Collider c in view.GetComponentsInChildren<UnityEngine.Collider>(true))
            {
                c.enabled = false;
            }
            foreach (UnityEngine.AI.NavMeshObstacle o in view.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true))
            {
                o.enabled = false;
            }
        }

        public static void HideAll()
        {
            foreach (Kitchen.NameplateView view in UnityEngine.Object.FindObjectsOfType<Kitchen.NameplateView>())
            {
                Hide(view);
            }
        }
    }
}
