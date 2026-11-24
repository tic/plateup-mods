using System.Collections.Generic;
using System.Text;
using Kitchen;
using Kitchen.Layouts;
using ModCommon;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // Finds and opens the loading bay's big roll-up shutter, and logs the loading bay's exterior for diagnosis.
    //
    // The shutter is not a layout feature (the only GarageDoor feature is the small glass door to the workshop) and not a
    // LayoutBuilder wall. Nothing in the decompiled code names it; the best candidate is the LoadingBayDecorations
    // appliance (AssetReference.LoadingBayDecorations, spawned by CreateLoadoutRoom at LobbyPositionAnchors.Garage, which
    // also holds the trolleys and velvet rope), whose prefab content is asset data. Its view is created by the ECS view
    // system some frames after the layout view, so this probe polls for a while instead of looking once.
    //
    // Opening (only when the lot exists): inside the "Loading Bay Decorations" appliance view ONLY, every renderer standing
    // in the wall band of the opening (centre within BandHalfThickness of the wall line, inside the opening's lateral
    // span, top above the floor, sane bounds) is hidden and every static non-trigger collider there is disabled. In game
    // this is LoadoutDoor/Cube, LoadoutDoor/Cube.001 (the ribbed shutter) and Door Light. The layout wall pieces
    // themselves are already removed by ParkingLotView.
    //
    // The scope matters: an earlier version scanned every renderer in the scene and hid
    // GroupSelector/Start Game Selector(Clone)/Progress (the start-day ready fill), whose quad reports 65536-unit bounds
    // centred near the wall, so standing in "Ready" showed no progress. Never touch anything outside the decorations.
    //
    // Once the shutter is hidden it builds the "rolled up" look: a coil housing (horizontal cylinder in the shutter's
    // material) across the top of the opening, a header plate above it and two side guide rails, without colliders.
    public class ShutterProbe : MonoBehaviour
    {
        private const float PollInterval = 0.5f;
        private const float MinWait = 3f;
        private const float MaxWait = 20f;
        private const float BandHalfThickness = 0.45f;
        private const float DiagnosticBand = 0.9f;
        private const int MaxLines = 200;

        private static readonly string[] Keywords =
        {
            "shutter", "roll", "loading", "bay", "garage", "trolley", "rope", "door", "barrier",
        };

        private static readonly string[] ShutterKeywords = { "shutter", "roll" };

        private struct Edge
        {
            public LayoutPosition Side;
            public LayoutPosition Right;
            public float Line;
            public float LatFrom;
            public float LatTo;
        }

        private readonly List<Edge> _edges = new List<Edge>();
        private readonly HashSet<Object> _opened = new HashSet<Object>();
        private readonly List<string> _openedLog = new List<string>();
        private bool _hasPlan;
        private Edge _gap;
        private Transform _lotRoot;
        private float _elapsed;
        private float _nextPoll;
        private bool _shutterNamed;
        private bool _done;

        public void Init(LayoutBlueprint bp, bool hasPlan, ParkingLotLayout.Plan plan, Transform lotRoot)
        {
            _hasPlan = hasPlan;
            _lotRoot = lotRoot;
            if (hasPlan)
            {
                LayoutPosition side = plan.Forward;
                LayoutPosition right = plan.Right;
                int insideLat = (plan.Inside.x * right.x) + (plan.Inside.y * right.y);
                _gap = new Edge
                {
                    Side = side,
                    Right = right,
                    Line = (plan.Inside.x * side.x) + (plan.Inside.y * side.y) + 0.5f,
                    LatFrom = insideLat + plan.GapFrom - 0.5f,
                    LatTo = insideLat + plan.GapTo + 0.5f,
                };
            }
            CollectEdges(bp);
        }

        // Every exterior edge of the loading bay, one entry per tile edge (merged later only in the log).
        private void CollectEdges(LayoutBlueprint bp)
        {
            var sides = new[] { new LayoutPosition(-1, 0), new LayoutPosition(1, 0), new LayoutPosition(0, -1), new LayoutPosition(0, 1) };
            foreach (KeyValuePair<LayoutPosition, Room> tile in bp.Tiles)
            {
                if (tile.Value.Type != ParkingLotLayout.ExitRoomType)
                {
                    continue;
                }
                foreach (LayoutPosition side in sides)
                {
                    if (LayoutHelpers.IsInside(bp[tile.Key + side].Type))
                    {
                        continue;
                    }
                    var right = new LayoutPosition(side.y, -side.x);
                    float lat = (tile.Key.x * right.x) + (tile.Key.y * right.y);
                    _edges.Add(new Edge
                    {
                        Side = side,
                        Right = right,
                        Line = (tile.Key.x * side.x) + (tile.Key.y * side.y) + 0.5f,
                        LatFrom = lat - 0.5f,
                        LatTo = lat + 0.5f,
                    });
                }
            }
        }

        private void Update()
        {
            if (_done)
            {
                return;
            }
            _elapsed += Time.unscaledDeltaTime;
            if (_elapsed < _nextPoll)
            {
                return;
            }
            _nextPoll = _elapsed + PollInterval;
            if (_hasPlan)
            {
                OpenGap();
            }
            _shutterNamed |= AnyShutterNamed();
            if ((_shutterNamed && _elapsed >= MinWait) || _elapsed >= MaxWait)
            {
                _done = true;
                LogDiagnostics();
            }
        }

        private static bool Within(Edge e, Vector3 p, float halfThickness, float latSlack)
        {
            float along = (p.x * e.Side.x) + (p.z * e.Side.y) - e.Line;
            float lat = (p.x * e.Right.x) + (p.z * e.Right.y);
            return Mathf.Abs(along) <= halfThickness && lat >= e.LatFrom - latSlack && lat <= e.LatTo + latSlack;
        }

        private bool Skip(Component c) =>
            (_lotRoot != null && c.transform.IsChildOf(_lotRoot)) || c.GetComponentInParent<PlayerView>() != null;

        private const string DecorationsName = "Loading Bay Decorations";
        private const float MaxPartSize = 8f;

        private static bool InDecorations(Transform t)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                if (p.name.StartsWith(DecorationsName))
                {
                    return true;
                }
            }
            return false;
        }

        private bool Candidate(Component c, Bounds b) =>
            !_opened.Contains(c) && !Skip(c) && InDecorations(c.transform)
            && b.size.x <= MaxPartSize && b.size.y <= MaxPartSize && b.size.z <= MaxPartSize
            && b.max.y >= 0.3f && Within(_gap, b.center, BandHalfThickness, 0f);

        private Material _shutterMat;
        private float _shutterTop;
        private Transform _rolled;

        private void OpenGap()
        {
            foreach (Renderer r in FindObjectsOfType<Renderer>())
            {
                if (!r.enabled || !Candidate(r, r.bounds))
                {
                    continue;
                }
                Bounds b = r.bounds;
                r.enabled = false;
                _opened.Add(r);
                _openedLog.Add($"renderer {Path(r.transform)} [{MeshName(r)}] centre {b.center} size {b.size}");
                if (Path(r.transform).Contains("LoadoutDoor"))
                {
                    _shutterTop = Mathf.Max(_shutterTop, b.max.y);
                    // The tallest LoadoutDoor part is the ribbed shutter itself.
                    if (_shutterMat == null || b.size.y >= _shutterTop - 0.5f)
                    {
                        _shutterMat = r.sharedMaterial;
                    }
                }
            }
            foreach (Collider c in FindObjectsOfType<Collider>())
            {
                if (!c.enabled || c.isTrigger || c.attachedRigidbody != null || !Candidate(c, c.bounds))
                {
                    continue;
                }
                Bounds b = c.bounds;
                c.enabled = false;
                _opened.Add(c);
                _openedLog.Add($"collider {Path(c.transform)} ({c.GetType().Name}) centre {b.center} size {b.size}");
            }
            if (_rolled == null && _shutterMat != null)
            {
                BuildRolledUp();
            }
        }

        // World position from (outward offset from the wall line, lateral coordinate, height).
        private Vector3 At(float along, float lat, float y)
        {
            float d = _gap.Line + along;
            return new Vector3((_gap.Side.x * d) + (_gap.Right.x * lat), y, (_gap.Side.y * d) + (_gap.Right.y * lat));
        }

        private void BuildRolledUp()
        {
            Material frameMat = ModUtil.FindMaterial("Metal - Dark", "Metal - Shiny", "Metal", "Plastic - Dark Grey") ?? _shutterMat;
            float top = _shutterTop > 2f ? _shutterTop : 3f;
            float width = _gap.LatTo - _gap.LatFrom;
            float mid = (_gap.LatFrom + _gap.LatTo) / 2f;
            var side = new Vector3(_gap.Side.x, 0f, _gap.Side.y);
            var lateral = new Vector3(_gap.Right.x, 0f, _gap.Right.y);
            Quaternion face = Quaternion.LookRotation(side, Vector3.up);

            var root = new GameObject("FTF Rolled Shutter");
            root.transform.SetParent(transform, true);
            _rolled = root.transform;

            const float radius = 0.32f;
            float drumY = top - 0.15f - radius;
            // Coil housing: cylinder axis along the opening (Unity cylinder axis is local Y, height 2 at scale 1).
            Part(PrimitiveType.Cylinder, "Coil", _shutterMat, At(0.05f, mid, drumY),
                face, Vector3.zero, lateral, width, radius);
            // End caps of the housing.
            foreach (float lat in new[] { _gap.LatFrom + 0.03f, _gap.LatTo - 0.03f })
            {
                Part(PrimitiveType.Cube, "Cap", frameMat, At(0.05f, lat, drumY), face,
                    new Vector3(0.06f, (radius * 2f) + 0.08f, (radius * 2f) + 0.08f), lateral, 0f, 0f);
            }
            // Header plate above the coil, flush with the wall.
            Part(PrimitiveType.Cube, "Header", frameMat, At(0f, mid, top - 0.08f), face,
                new Vector3(width, 0.16f, 0.3f), lateral, 0f, 0f);
            // Side guide rails down both jambs.
            foreach (float lat in new[] { _gap.LatFrom + 0.06f, _gap.LatTo - 0.06f })
            {
                Part(PrimitiveType.Cube, "Rail", frameMat, At(0.05f, lat, drumY / 2f), face,
                    new Vector3(0.12f, drumY, 0.22f), lateral, 0f, 0f);
            }
            Debug.Log($"[FTF] Rolled-up shutter built: coil {_shutterMat.name}, frame {(frameMat != null ? frameMat.name : "none")},"
                + $" top {top:0.00}, opening width {width}");
        }

        // A collider-free primitive. For the coil (radius > 0) the cylinder is laid along `axis` with length `length`;
        // otherwise `scale` is (lateral, height, depth) in the opening's frame (`face` looks outward).
        private void Part(PrimitiveType type, string name, Material mat, Vector3 pos, Quaternion face, Vector3 scale,
            Vector3 axis, float length, float radius)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(_rolled, false);
            go.transform.position = pos;
            if (radius > 0f)
            {
                go.transform.rotation = Quaternion.FromToRotation(Vector3.up, axis);
                go.transform.localScale = new Vector3(radius * 2f, length / 2f, radius * 2f);
            }
            else
            {
                go.transform.rotation = face;
                // LookRotation(side): local z = outward, local x = -lateral or +lateral; size is symmetric so sign is moot.
                go.transform.localScale = new Vector3(scale.x, scale.y, scale.z);
            }
            if (mat != null)
            {
                go.GetComponent<Renderer>().sharedMaterial = mat;
            }
        }

        private static bool AnyShutterNamed()
        {
            foreach (Transform t in FindObjectsOfType<Transform>())
            {
                if (HasAny(t.name, ShutterKeywords))
                {
                    return true;
                }
            }
            return false;
        }

        private void LogDiagnostics()
        {
            var sb = new StringBuilder();
            sb.Append($"[FTF] Shutter probe after {_elapsed:0.0}s (lot {(_hasPlan ? "open" : "absent")}, shutter-named object seen: {_shutterNamed})");
            if (_hasPlan)
            {
                sb.Append($"\n opening: side ({_gap.Side.x},{_gap.Side.y}), wall line {_gap.Line}, lateral {_gap.LatFrom}..{_gap.LatTo};"
                    + $" hidden/disabled {_openedLog.Count}:");
                foreach (string line in _openedLog)
                {
                    sb.Append("\n   ").Append(line);
                }
                if (_openedLog.Count == 0)
                {
                    sb.Append("\n   NOTHING found in the opening's wall band: the shutter is elsewhere (see below)");
                }
            }

            int count = 0;
            sb.Append("\n keyword matches (").Append(string.Join("/", Keywords)).Append("):");
            foreach (Transform t in FindObjectsOfType<Transform>())
            {
                if (!HasAny(t.name, Keywords) || (_lotRoot != null && t.IsChildOf(_lotRoot)))
                {
                    continue;
                }
                if (count++ >= MaxLines)
                {
                    sb.Append("\n   ...");
                    break;
                }
                sb.Append($"\n   {Path(t)} pos {t.position} rot {t.eulerAngles} active {t.gameObject.activeInHierarchy}");
            }

            sb.Append("\n loading-bay exterior wall bands (renderers within ").Append(DiagnosticBand).Append(" of each exterior edge):");
            count = 0;
            foreach (Renderer r in FindObjectsOfType<Renderer>())
            {
                if (Skip(r))
                {
                    continue;
                }
                Bounds b = r.bounds;
                foreach (Edge e in _edges)
                {
                    if (!Within(e, b.center, DiagnosticBand, 0f))
                    {
                        continue;
                    }
                    if (count++ >= MaxLines)
                    {
                        break;
                    }
                    sb.Append($"\n   side ({e.Side.x},{e.Side.y}) line {e.Line}: {Path(r.transform)} [{MeshName(r)}]"
                        + $" centre {b.center} size {b.size} enabled {r.enabled} layer {LayerMask.LayerToName(r.gameObject.layer)}");
                    break;
                }
            }

            foreach (Transform t in FindObjectsOfType<Transform>())
            {
                if (t.parent == null && HasAny(t.name, new[] { "loading", "bay", "shutter" }))
                {
                    sb.Append($"\n hierarchy of {t.name}:");
                    int lines = 0;
                    Dump(sb, t, 1, ref lines);
                }
            }
            Debug.Log(sb.ToString());
        }

        private static void Dump(StringBuilder sb, Transform t, int depth, ref int lines)
        {
            if (lines++ >= MaxLines || depth > 5)
            {
                return;
            }
            Renderer r = t.GetComponent<Renderer>();
            sb.Append('\n').Append(' ', depth * 2).Append($"{t.name} pos {t.position}");
            if (r != null)
            {
                sb.Append($" [{MeshName(r)}] bounds {r.bounds.center} size {r.bounds.size}");
            }
            foreach (Transform child in t)
            {
                Dump(sb, child, depth + 1, ref lines);
            }
        }

        private static bool HasAny(string name, string[] keywords)
        {
            string lower = name.ToLowerInvariant();
            foreach (string k in keywords)
            {
                if (lower.Contains(k))
                {
                    return true;
                }
            }
            return false;
        }

        private static string MeshName(Renderer r)
        {
            MeshFilter f = r.GetComponent<MeshFilter>();
            return f != null && f.sharedMesh != null ? f.sharedMesh.name : r.GetType().Name;
        }

        private static string Path(Transform t)
        {
            var parts = new List<string>();
            for (Transform p = t; p != null && parts.Count < 8; p = p.parent)
            {
                parts.Add(p.name);
            }
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
