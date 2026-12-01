using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChefView.Eye
{
    // Changes that exist only while the main camera renders a first-person frame:
    //
    // 1. Held things. The chef carries its item in front of its face (and a tool in a separate tool slot), so at eye
    //    level a plate covers the top of the screen. During the render the item is drawn low in the middle and the
    //    tool low on the right, like FPS view-models. Storage slots (things carried on the body) are left alone.
    // 2. World indicators (patience bars and phase icons, ready-to-order bells, order bubbles, progress bars, pings,
    //    event icons). They are flat panels built to face the fixed top-down camera (pitch about 50 degrees, yaw 0).
    //    During the render each one is turned by the rotation between that camera and the eye (about its own centre),
    //    so it faces the eye exactly as it faced the top-down camera. With "Indicators at eye level" (default) it is
    //    also lowered to just above what it belongs to, scaled with distance so its size on screen stays about the
    //    same (clamped), and faded out (shrunk, then not drawn) when very close to the eye or beside/behind it.
    //    Without it, it only grows a little with distance and progress bars come down to about eye level.
    // 3. Screen-space prompts (WorldToScreen views: blueprint info, dish choice, generic prompts). The game re-projects
    //    them in LocalViewRouter.UpdateScreenPositions from RouterManager, an ECS system that runs in Update, before
    //    Cinemachine moves the camera in LateUpdate, so they would trail a fast turn by a frame. They are re-projected
    //    here once more with the camera's final pose.
    //
    // All of it follows the camera blend (EyeCamera.EyeWeight: 0 = vanilla view, 1 = eye): positions, rotations and
    // scales are interpolated by it, so nothing pops in or out during the blend. Everything is applied in
    // RenderPipelineManager.beginCameraRendering for the main camera and put back in endCameraRendering, so no transform
    // stays changed outside that render: game logic, physics, other cameras and the vanilla view never see it.
    public static class RenderTweaks
    {
        private const float HeldForward = 0.55f;
        private const float HeldDown = 0.36f;
        private const float HeldScale = 0.6f;
        private const float ToolRight = 0.3f;
        private const float ToolDown = 0.33f;
        private const float ToolForward = 0.5f;
        private const float ScaleStartDistance = 3f;
        private const float MaxScale = 2f;
        private const float MaxRendererExtent = 3f;
        private const float MaxProgressHeight = 1.2f;
        private const float WarningInterval = 10f;

        // Eye-level placement (CVFeatures.EyeLevelIndicators). The indicators were sized for the overhead camera; at
        // the reference distance below and the default 75 degree field of view they keep their own size, nearer they
        // shrink and farther they grow, so their size on screen stays about the same, within the clamp.
        private const float SteadyDistance = 3.2f;
        private const float SteadyMinScale = 0.5f;
        private const float SteadyMaxScale = 2.6f;
        private const float ReferenceHalfFov = 37.5f;
        // Within FadeNear of the eye an indicator is gone; by FadeFar it is fully shown. Same toward the side/back:
        // below FadeBackDot (cosine of the angle from the look) it is gone, from FadeFrontDot it is fully shown.
        private const float FadeNear = 0.55f;
        private const float FadeFar = 1.15f;
        private const float FadeBackDot = 0.05f;
        private const float FadeFrontDot = 0.3f;
        private const float HiddenBelow = 0.03f;

        private enum Kind
        {
            Customer,
            Progress,
            Ping,
            Event,
            Bubble,
        }

        // The lowest an indicator's bottom edge is put, by kind: just above seated/standing customers' heads (the
        // patience bar, bell and queue), above a counter with an item on it (progress bars), above the table's
        // customers (order bubbles). Pings mark a spot the player chose, and coin/heart popups rise from the table on
        // their own: both keep their height.
        private static float BottomHeight(Kind kind)
        {
            switch (kind)
            {
                case Kind.Customer:
                case Kind.Event:
                    return 1.25f;
                case Kind.Bubble:
                    return 1.1f;
                case Kind.Progress:
                    return 1.0f;
                default:
                    return float.MaxValue;
            }
        }

        private struct Saved
        {
            public Transform Transform;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 LocalScale;
        }

        private static readonly AccessTools.FieldRef<ItemCollectionView, ItemCollectionView.DrawnItem[]> DrawnItemsRef =
            AccessTools.FieldRefAccess<ItemCollectionView, ItemCollectionView.DrawnItem[]>("DrawnItems");
        private static readonly AccessTools.FieldRef<PlayerHoldingSubview, GameObject> ToolContainerRef =
            AccessTools.FieldRefAccess<PlayerHoldingSubview, GameObject>("ToolContainer");
        private static readonly AccessTools.FieldRef<PlayerHoldingSubview, List<Transform>> StorageRef =
            AccessTools.FieldRefAccess<PlayerHoldingSubview, List<Transform>>("StoragePositions");
        private static readonly FieldInfo RoutersField = AccessTools.Field(typeof(RouterManager), "Routers");
        // A delegate, not MethodInfo.Invoke: this runs every frame.
        private static readonly Action<LocalViewRouter> UpdateScreenPositionsMethod =
            AccessTools.MethodDelegate<Action<LocalViewRouter>>(AccessTools.Method(typeof(LocalViewRouter), "UpdateScreenPositions"));

        private static readonly List<Saved> _saved = new List<Saved>();
        private static readonly List<Renderer> _renderers = new List<Renderer>();
        // Indicator renderers switched off for this render (faded out); switched back on in Restore.
        private static readonly List<Renderer> _hidden = new List<Renderer>();
        private static readonly List<ItemView> _items = new List<ItemView>();
        private static bool _registered;
        private static float _nextWarning;
        private static World _routerWorld;
        private static LocalViewRouter _router;

        public static int LastIndicatorCount { get; private set; }
        public static int LastHeldCount { get; private set; }
        public static int LastToolCount { get; private set; }
        // Eye-level placement, last render: indicators lowered, and faded out (hidden) or partly faded.
        public static int LastLoweredCount { get; private set; }
        public static int LastHiddenCount { get; private set; }
        public static int LastFadingCount { get; private set; }
        public static bool LastEyeLevel { get; private set; }

        public static void EnsureRegistered()
        {
            if (_registered)
            {
                return;
            }
            _registered = true;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        private static void Begin(ScriptableRenderContext context, UnityEngine.Camera camera)
        {
            long start = Testing.CVPerf.Now();
            BeginTweaks(camera);
            Testing.CVPerf.AddRender(start);
        }

        private static void BeginTweaks(UnityEngine.Camera camera)
        {
            Restore();
            float weight = EyeCamera.EyeWeight;
            if (weight <= 0f || camera == null || camera != UnityEngine.Camera.main || EyeCamera.View == null)
            {
                return;
            }
            try
            {
                PlaceHeld(camera, weight);
                if (CVFeatures.On(CVFeatures.Billboards))
                {
                    TurnIndicators(camera, weight);
                }
                if (EyeCamera.Active)
                {
                    ReprojectScreenViews();
                }
            }
            catch (Exception e)
            {
                Restore();
                if (Time.unscaledTime >= _nextWarning)
                {
                    _nextWarning = Time.unscaledTime + WarningInterval;
                    Debug.LogWarning($"{Mod.LogPrefix} Render tweak failed (repeats suppressed for {WarningInterval:0} s): {e}");
                }
            }
        }

        private static void End(ScriptableRenderContext context, UnityEngine.Camera camera)
        {
            if (camera == UnityEngine.Camera.main)
            {
                Restore();
            }
        }

        private static void Restore()
        {
            for (int i = 0; i < _hidden.Count; i++)
            {
                if (_hidden[i] != null)
                {
                    _hidden[i].forceRenderingOff = false;
                }
            }
            _hidden.Clear();
            for (int i = _saved.Count - 1; i >= 0; i--)
            {
                Saved s = _saved[i];
                if (s.Transform != null)
                {
                    s.Transform.SetPositionAndRotation(s.Position, s.Rotation);
                    s.Transform.localScale = s.LocalScale;
                }
            }
            _saved.Clear();
        }

        private static void Save(Transform t) =>
            _saved.Add(new Saved { Transform = t, Position = t.position, Rotation = t.rotation, LocalScale = t.localScale });

        private static void PlaceHeld(UnityEngine.Camera camera, float weight)
        {
            LastHeldCount = 0;
            LastToolCount = 0;
            PlayerView view = EyeCamera.View;
            PlayerHoldingSubview holding = view.GetComponentInChildren<PlayerHoldingSubview>();
            GameObject toolContainer = holding != null ? ToolContainerRef(holding) : null;
            List<Transform> storage = holding != null ? StorageRef(holding) : null;
            Transform eye = camera.transform;
            // Follow the look's yaw and half its pitch: the item stays in the lower part of the view.
            Quaternion look = Quaternion.Euler(-EyeCamera.Pitch * 0.5f, EyeCamera.Yaw, 0f);
            Quaternion upright = Quaternion.Euler(0f, EyeCamera.Yaw, 0f);
            _items.Clear();
            view.GetComponentsInChildren(false, _items);
            foreach (ItemView item in _items)
            {
                Transform t = item.transform;
                Transform parent = t.parent;
                if (parent == null || parent.GetComponentInParent<ItemView>() != null)
                {
                    continue;
                }
                if (storage != null && storage.Contains(parent))
                {
                    continue;
                }
                bool tool = toolContainer != null && t.IsChildOf(toolContainer.transform);
                Vector3 target = tool
                    ? eye.position + (look * new Vector3(ToolRight, 0f, ToolForward)) - (Vector3.up * ToolDown)
                    : eye.position + (look * Vector3.forward * HeldForward) - (Vector3.up * HeldDown);
                Save(t);
                t.SetPositionAndRotation(Vector3.Lerp(t.position, target, weight), Quaternion.Slerp(t.rotation, upright, weight));
                t.localScale = t.localScale * Mathf.Lerp(1f, HeldScale, weight);
                if (tool)
                {
                    LastToolCount++;
                }
                else
                {
                    LastHeldCount++;
                }
            }
        }

        // Per render: what every indicator is placed against.
        private struct Pose
        {
            public Vector3 Eye;
            public Vector3 Forward;
            public Quaternion Delta;
            public float Weight;
            public bool EyeLevel;
            // On-screen-size factor: scale per metre of distance.
            public float Steady;
        }

        private static void TurnIndicators(UnityEngine.Camera camera, float weight)
        {
            Transform vanilla = EyeCamera.VanillaVcam != null ? EyeCamera.VanillaVcam.transform : null;
            Quaternion vanillaRotation = vanilla != null ? vanilla.rotation : Quaternion.Euler(50.35f, 0f, 0f);
            bool eyeLevel = CVFeatures.On(CVFeatures.EyeLevelIndicators);
            float halfFov = Mathf.Clamp(camera.fieldOfView, 10f, 150f) * 0.5f * Mathf.Deg2Rad;
            var pose = new Pose
            {
                Eye = camera.transform.position,
                Forward = camera.transform.forward,
                Delta = Quaternion.Slerp(Quaternion.identity, camera.transform.rotation * Quaternion.Inverse(vanillaRotation), weight),
                Weight = weight,
                EyeLevel = eyeLevel,
                Steady = Mathf.Tan(halfFov) / (Mathf.Tan(ReferenceHalfFov * Mathf.Deg2Rad) * SteadyDistance),
            };
            LastEyeLevel = eyeLevel;
            LastLoweredCount = 0;
            LastHiddenCount = 0;
            LastFadingCount = 0;
            int count = 0;
            foreach (CustomerIndicatorView v in ViewCache.Customers)
            {
                count += Turn(v, pose, Kind.Customer) ? 1 : 0;
            }
            foreach (ProgressView v in ViewCache.Progress)
            {
                count += Turn(v, pose, Kind.Progress) ? 1 : 0;
            }
            foreach (PlayerPingView v in ViewCache.Pings)
            {
                count += Turn(v, pose, Kind.Ping) ? 1 : 0;
            }
            foreach (MoneyPopupView v in ViewCache.Popups)
            {
                count += Turn(v, pose, Kind.Ping) ? 1 : 0;
            }
            foreach (EventIndicatorView v in ViewCache.Events)
            {
                count += Turn(v, pose, Kind.Event) ? 1 : 0;
            }
            // Order bubbles: one holder per ordered item; completed items are the eaten dish on the table, left alone.
            foreach (ItemCollectionView v in ViewCache.Collections)
            {
                ItemCollectionView.DrawnItem[] drawn = v != null ? DrawnItemsRef(v) : null;
                if (drawn == null)
                {
                    continue;
                }
                for (int i = 0; i < drawn.Length; i++)
                {
                    if (!drawn[i].IsComplete && drawn[i].Object != null)
                    {
                        count += Turn(drawn[i].Object.transform, pose, Kind.Bubble) ? 1 : 0;
                    }
                }
            }
            LastIndicatorCount = count;
        }

        private static bool Turn(Component c, in Pose pose, Kind kind) => c != null && Turn(c.transform, pose, kind);

        private static bool Turn(Transform t, in Pose pose, Kind kind)
        {
            if (t == null || !t.gameObject.activeInHierarchy || !Measure(t, out Bounds bounds))
            {
                return false;
            }
            Vector3 centre = bounds.center;
            float weight = pose.Weight;
            if (!pose.EyeLevel)
            {
                // Billboard only: turn, grow a little with distance, and bring progress bars down to about eye level.
                float grow = Mathf.Lerp(1f, Mathf.Clamp(Vector3.Distance(pose.Eye, centre) / ScaleStartDistance, 1f, MaxScale), weight);
                Vector3 shift = kind == Kind.Progress && centre.y > MaxProgressHeight ? Vector3.down * ((centre.y - MaxProgressHeight) * weight) : Vector3.zero;
                Place(t, centre, centre + shift, pose.Delta, grow);
                return true;
            }

            // Re-place in the world: lower the indicator so its bottom edge sits just above its owner (never raise it),
            // and size it by distance so it keeps about the same size on screen. The size depends on the distance and
            // the height on the size, so settle both in two passes.
            float bottom = BottomHeight(kind);
            Vector3 placed = centre;
            float steady = 1f;
            for (int pass = 0; pass < 2; pass++)
            {
                steady = Mathf.Clamp(Vector3.Distance(pose.Eye, placed) * pose.Steady, SteadyMinScale, SteadyMaxScale);
                if (bottom < float.MaxValue)
                {
                    placed.y = Mathf.Min(centre.y, bottom + (bounds.extents.y * steady));
                }
            }
            if (placed.y < centre.y - 0.001f)
            {
                LastLoweredCount++;
            }

            // Fade out what is right at the eye or beside/behind it (it would fill the view or poke in from the edge).
            // Indicators have many renderer kinds (Shapes, TextMeshPro, sprites, meshes) with no common alpha, so the
            // fade shrinks them toward their centre, and below a threshold their renderers are switched off for this
            // render.
            Vector3 to = placed - pose.Eye;
            float distance = to.magnitude;
            float facing = distance > 0.001f ? Vector3.Dot(to / distance, pose.Forward) : -1f;
            float fade = Smooth((distance - FadeNear) / (FadeFar - FadeNear)) * Smooth((facing - FadeBackDot) / (FadeFrontDot - FadeBackDot));
            fade = Mathf.Lerp(1f, fade, weight);
            if (fade < HiddenBelow)
            {
                Hide(t);
                LastHiddenCount++;
                return true;
            }
            if (fade < 0.999f)
            {
                LastFadingCount++;
            }
            Place(t, centre, Vector3.Lerp(centre, placed, weight), pose.Delta, Mathf.Lerp(1f, steady, weight) * fade);
            return true;
        }

        // Turn t by delta about its old centre, move that centre to `to`, and scale it about it.
        private static void Place(Transform t, Vector3 centre, Vector3 to, Quaternion delta, float scale)
        {
            Save(t);
            t.SetPositionAndRotation(to + (delta * ((t.position - centre) * scale)), delta * t.rotation);
            t.localScale = t.localScale * scale;
        }

        private static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));

        private static void Hide(Transform t)
        {
            _renderers.Clear();
            t.GetComponentsInChildren(false, _renderers);
            foreach (Renderer r in _renderers)
            {
                if (!r.forceRenderingOff)
                {
                    r.forceRenderingOff = true;
                    _hidden.Add(r);
                }
            }
        }

        // The bounds of t's real-sized renderers (its visual centre and half height).
        private static bool Measure(Transform t, out Bounds bounds)
        {
            _renderers.Clear();
            t.GetComponentsInChildren(false, _renderers);
            bool any = false;
            bounds = default;
            foreach (Renderer r in _renderers)
            {
                // Shapes renderers (bars, lines) report huge bounds (the probe saw 65536 units); they'd fling the
                // centre far away. Only real-sized renderers count.
                if (!r.enabled || r.bounds.extents.sqrMagnitude > MaxRendererExtent * MaxRendererExtent)
                {
                    continue;
                }
                if (any)
                {
                    bounds.Encapsulate(r.bounds);
                }
                else
                {
                    bounds = r.bounds;
                    any = true;
                }
            }
            if (!any)
            {
                bounds = new Bounds(t.position, Vector3.zero);
            }
            return any;
        }

        // Screen-space prompts use Camera.main when re-projected; do it again now that the camera has its final pose.
        private static void ReprojectScreenViews()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || UpdateScreenPositionsMethod == null)
            {
                return;
            }
            if (_routerWorld != world || _router == null)
            {
                _routerWorld = world;
                _router = null;
                RouterManager manager = world.GetExistingSystem<RouterManager>();
                if (manager != null && RoutersField?.GetValue(manager) is IEnumerable<IViewRouter> routers)
                {
                    foreach (IViewRouter r in routers)
                    {
                        if (r is LocalViewRouter local)
                        {
                            _router = local;
                            break;
                        }
                    }
                }
            }
            if (_router != null)
            {
                UpdateScreenPositionsMethod(_router);
            }
        }
    }
}
