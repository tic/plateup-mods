using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using KitchenData;
using UnityEngine;

namespace ChefsEyeView.Eye
{
    // An outline on what Grab/Act will reach. The host (AttemptInteraction) aims at the point 0.7 ahead of the chef
    // along the look and picks the nearest interactive within 0.7 of that point, which at diagonal looks can be a
    // neighbouring tile. So the outline shows, in order of trust:
    //   1. the appliance vanilla itself highlights for us (ApplianceView.ViewData.InteractTarget, set by the host from
    //      CAttemptingInteraction.Result: the host's real pick, one round trip late), nearest to the aim point among
    //      highlighted appliances next to the chef;
    //   2. otherwise the host's rule replayed on the appliance views this client has: the nearest appliance within 0.7
    //      of the aim point (ignoring the one the chef stands on and huge ground pieces);
    //   3. otherwise the floor tile under the aim point.
    // Client-only GameObject; hidden whenever first person isn't fully shown.
    public static class TargetMarker
    {
        private const float Reach = 0.7f;
        private const float Radius = 0.7f;
        private const float NextToChef = 1.6f;
        private const float Width = 0.025f;
        private const float FloorLift = 0.07f;
        private const float MaxSurface = 0.86f;
        private const float HugeExtent = 3f;

        private struct Surface
        {
            public float Top;
            public bool Huge;
        }

        private static readonly AccessTools.FieldRef<ApplianceView, ApplianceView.ViewData> DataRef =
            AccessTools.FieldRefAccess<ApplianceView, ApplianceView.ViewData>("Data");
        private static readonly Dictionary<ApplianceView, Surface> _surfaces = new Dictionary<ApplianceView, Surface>();
        private static readonly List<Renderer> _renderers = new List<Renderer>();
        private static readonly List<ApplianceView> _dead = new List<ApplianceView>();

        private static GameObject _go;
        private static LineRenderer _line;
        private static LineRenderer _line2;

        public static bool Visible => _line != null && _line.enabled;
        public static Vector2Int Tile { get; private set; }
        public static float Height { get; private set; }
        public static string ShaderName { get; private set; } = "none";
        // How the tile was chosen: "highlight", "rule" or "floor".
        public static string Source { get; private set; } = "none";
        // Every outlined tile, e.g. "(-1,-2) (0,-3)" when two appliances are tied for the host's pick.
        public static string Tiles { get; private set; } = "";

        public static void Show(Vector3 chef, float yaw)
        {
            if (!Ensure())
            {
                return;
            }
            Vector3 aim = chef + (EyeCamera.YawToForward(yaw) * Reach);
            ApplianceView tie = null;
            ApplianceView pick = PickHighlighted(chef, aim);
            Source = "highlight";
            if (pick == null)
            {
                pick = PickByRule(chef, aim, out tie);
                Source = tie != null ? "rule (tie)" : "rule";
            }
            if (pick != null)
            {
                Vector3 p = pick.transform.position;
                Tile = new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));
                Height = SurfaceOf(pick).Top + FloorLift;
            }
            else
            {
                Source = "floor";
                Tile = new Vector2Int(Mathf.RoundToInt(aim.x), Mathf.RoundToInt(aim.z));
                Height = FloorLift;
            }
            Outline(_line, Tile, Height);
            Tiles = $"({Tile.x},{Tile.y})";
            if (tie != null)
            {
                Vector3 q = tie.transform.position;
                Vector2Int tieTile = new Vector2Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.z));
                Outline(_line2, tieTile, SurfaceOf(tie).Top + FloorLift);
                Tiles += $" ({tieTile.x},{tieTile.y})";
            }
            else
            {
                _line2.enabled = false;
            }
        }

        public static void Hide()
        {
            if (_line != null)
            {
                _line.enabled = false;
                _line2.enabled = false;
            }
        }

        private static void Outline(LineRenderer line, Vector2Int tile, float height)
        {
            float h = 0.47f;
            line.SetPosition(0, new Vector3(tile.x - h, height, tile.y - h));
            line.SetPosition(1, new Vector3(tile.x - h, height, tile.y + h));
            line.SetPosition(2, new Vector3(tile.x + h, height, tile.y + h));
            line.SetPosition(3, new Vector3(tile.x + h, height, tile.y - h));
            line.enabled = true;
        }

        private static ApplianceView PickHighlighted(Vector3 chef, Vector3 aim)
        {
            ApplianceView best = null;
            float bestDistance = float.MaxValue;
            foreach (ApplianceView view in ViewCache.Appliances)
            {
                if (view == null || !DataRef(view).InteractTarget)
                {
                    continue;
                }
                Vector3 p = view.transform.position;
                if (Flat(p - chef) > NextToChef)
                {
                    continue;
                }
                float d = Flat(p - aim);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = view;
                }
            }
            return best;
        }

        // AttemptInteraction's selection, replayed on the client's appliance views:
        //   num = radius; for each interactive: d = |pos - aim|; if |pos - chef| < 0.3: d = num * 0.9 + layer bias
        //   (Default 0, Floor .01, Wall .02, Ceiling .03, else .04) and skip if d > num; otherwise skip if
        //   d >= num + 0.01, or unreachable, or (d > num - 0.05 and the current best is high priority and this one is
        //   low priority); else it becomes the best (num = d).
        // Priority comes from GameData exactly as ApplianceHelpers.AddApplianceComponents sets it:
        //   interactive unless Appliance.IsNonInteractive; IsLowPriority = Layer != Default && !ForceHighInteractionPriority.
        // The host walks entities in storage order; here high-priority candidates go first, which gives the same winner
        // in every case but exact distance ties. TileManager.CanReach (walls between rooms) is not known to the client,
        // so an appliance behind a wall could be outlined where the host picks nothing.
        // Order-independent outcome of the loop above. Within one priority class the nearest candidate usually wins,
        // but a candidate up to 0.01 farther that the host visits later replaces it (it is only skipped from
        // num + 0.01 on), so near-ties depend on entity order, which the client can't see: then both are returned
        // (best + tie). Between classes: a low-priority candidate beats a high-priority one only if it is more than
        // 0.05 nearer (whichever the host visits first).
        private static ApplianceView PickByRule(Vector3 chef, Vector3 aim, out ApplianceView tie)
        {
            tie = null;
            ApplianceView high = null, highTie = null, low = null, lowTie = null;
            float highD = float.MaxValue, highTieD = float.MaxValue, lowD = float.MaxValue, lowTieD = float.MaxValue;
            foreach (ApplianceView view in ViewCache.Appliances)
            {
                if (view == null || SurfaceOf(view).Huge || !Interactive(view, out bool isLow))
                {
                    continue;
                }
                Vector3 p = view.transform.position;
                float d = Flat(p - chef) < 0.3f ? (Radius * 0.9f) + LayerBias(view) : Flat(p - aim);
                if (d >= Radius + 0.01f)
                {
                    continue;
                }
                if (isLow)
                {
                    Insert(view, d, ref low, ref lowD, ref lowTie, ref lowTieD);
                }
                else
                {
                    Insert(view, d, ref high, ref highD, ref highTie, ref highTieD);
                }
            }
            bool lowWins = low != null && (high == null || lowD < highD - 0.05f);
            if (lowWins)
            {
                tie = lowTie != null && lowTieD < lowD + 0.01f ? lowTie : null;
                return low;
            }
            tie = highTie != null && highTieD < highD + 0.01f ? highTie : null;
            return high;
        }

        private static void Insert(ApplianceView view, float d, ref ApplianceView best, ref float bestD, ref ApplianceView second, ref float secondD)
        {
            if (d < bestD)
            {
                second = best;
                secondD = bestD;
                best = view;
                bestD = d;
            }
            else if (d < secondD)
            {
                second = view;
                secondD = d;
            }
        }

        private static bool Interactive(ApplianceView view, out bool low)
        {
            low = false;
            int id = DataRef(view).ApplianceID;
            if (GameData.Main == null || !GameData.Main.TryGet(id, out Appliance appliance, false) || appliance == null || appliance.IsNonInteractive)
            {
                return false;
            }
            low = appliance.Layer != OccupancyLayer.Default && !appliance.ForceHighInteractionPriority;
            return true;
        }

        private static float LayerBias(ApplianceView view)
        {
            int id = DataRef(view).ApplianceID;
            if (GameData.Main == null || !GameData.Main.TryGet(id, out Appliance appliance, false) || appliance == null)
            {
                return 0.04f;
            }
            switch (appliance.Layer)
            {
                case OccupancyLayer.Default:
                    return 0f;
                case OccupancyLayer.Floor:
                    return 0.01f;
                case OccupancyLayer.Wall:
                    return 0.02f;
                case OccupancyLayer.Ceiling:
                    return 0.03f;
                default:
                    return 0.04f;
            }
        }

        private static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }

        // Height of the appliance's own meshes (not items on it), measured once per view and cached.
        private static Surface SurfaceOf(ApplianceView view)
        {
            if (_surfaces.TryGetValue(view, out Surface s))
            {
                return s;
            }
            if (_surfaces.Count > 512)
            {
                _dead.Clear();
                foreach (ApplianceView key in _surfaces.Keys)
                {
                    if (key == null)
                    {
                        _dead.Add(key);
                    }
                }
                foreach (ApplianceView key in _dead)
                {
                    _surfaces.Remove(key);
                }
            }
            float top = 0f;
            bool huge = false;
            _renderers.Clear();
            view.GetComponentsInChildren(false, _renderers);
            foreach (Renderer r in _renderers)
            {
                if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer))
                {
                    continue;
                }
                ItemView item = r.GetComponentInParent<ItemView>();
                if (item != null && item.transform.IsChildOf(view.transform))
                {
                    continue;
                }
                top = Mathf.Max(top, r.bounds.max.y);
                huge |= r.bounds.extents.x > HugeExtent || r.bounds.extents.z > HugeExtent;
            }
            // Counter-height tops get the outline on top; anything taller (fridges, cabinets) would put it at eye level as
            // a bar across the view, so those get it on the floor around their base.
            s = new Surface { Top = top > MaxSurface ? 0f : top, Huge = huge };
            _surfaces[view] = s;
            return s;
        }

        private static bool Ensure()
        {
            if (_line != null)
            {
                return true;
            }
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (shader == null)
            {
                return false;
            }
            ShaderName = shader.name;
            _go = new GameObject("CEV Target Marker");
            Object.DontDestroyOnLoad(_go);
            _line = _go.AddComponent<LineRenderer>();
            _line.material = new Material(shader);
            _line.loop = true;
            _line.positionCount = 4;
            _line.useWorldSpace = true;
            _line.widthMultiplier = Width;
            _line.numCornerVertices = 2;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            Color colour = new Color(1f, 1f, 1f, 0.7f);
            _line.startColor = colour;
            _line.endColor = colour;
            _line.enabled = false;
            GameObject second = new GameObject("CEV Target Marker (tie)");
            Object.DontDestroyOnLoad(second);
            _line2 = second.AddComponent<LineRenderer>();
            _line2.sharedMaterial = _line.sharedMaterial;
            _line2.loop = true;
            _line2.positionCount = 4;
            _line2.useWorldSpace = true;
            _line2.widthMultiplier = Width;
            _line2.numCornerVertices = 2;
            _line2.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line2.receiveShadows = false;
            _line2.startColor = colour;
            _line2.endColor = colour;
            _line2.enabled = false;
            Debug.Log($"{Mod.LogPrefix} Target marker uses shader '{ShaderName}'");
            return true;
        }
    }
}
