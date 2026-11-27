using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChefsEyeView.Eye
{
    // Changes that exist only while the main camera renders a first-person frame:
    //
    // 1. Held things. The chef carries its item in front of its face (and a tool in a separate tool slot), so at eye
    //    level a plate covers the top of the screen. During the render the item is drawn low in the middle and the
    //    tool low on the right, like FPS view-models. Storage slots (things carried on the body) are left alone.
    // 2. World indicators (patience bars and phase icons, ready-to-order bells, order bubbles, progress bars, pings,
    //    event icons). They are flat panels built to face the fixed top-down camera (pitch about 50 degrees, yaw 0).
    //    During the render each one is turned by the rotation between that camera and the eye (about its own centre),
    //    so it faces the eye exactly as it faced the top-down camera, and scaled up a little with distance.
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
        private static readonly List<ItemView> _items = new List<ItemView>();
        private static bool _registered;
        private static float _nextWarning;
        private static World _routerWorld;
        private static LocalViewRouter _router;

        public static int LastIndicatorCount { get; private set; }
        public static int LastHeldCount { get; private set; }
        public static int LastToolCount { get; private set; }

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
            long start = Testing.CEVPerf.Now();
            BeginTweaks(camera);
            Testing.CEVPerf.AddRender(start);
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
                if (CEVFeatures.On(CEVFeatures.Billboards))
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

        private static void TurnIndicators(UnityEngine.Camera camera, float weight)
        {
            Transform vanilla = EyeCamera.VanillaVcam != null ? EyeCamera.VanillaVcam.transform : null;
            Quaternion vanillaRotation = vanilla != null ? vanilla.rotation : Quaternion.Euler(50.35f, 0f, 0f);
            Quaternion delta = Quaternion.Slerp(Quaternion.identity, camera.transform.rotation * Quaternion.Inverse(vanillaRotation), weight);
            Vector3 eye = camera.transform.position;
            int count = 0;
            foreach (CustomerIndicatorView v in ViewCache.Customers)
            {
                count += Turn(v, eye, delta, weight, false) ? 1 : 0;
            }
            foreach (ProgressView v in ViewCache.Progress)
            {
                count += Turn(v, eye, delta, weight, true) ? 1 : 0;
            }
            foreach (PlayerPingView v in ViewCache.Pings)
            {
                count += Turn(v, eye, delta, weight, false) ? 1 : 0;
            }
            foreach (EventIndicatorView v in ViewCache.Events)
            {
                count += Turn(v, eye, delta, weight, false) ? 1 : 0;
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
                        count += Turn(drawn[i].Object.transform, eye, delta, weight, false) ? 1 : 0;
                    }
                }
            }
            LastIndicatorCount = count;
        }

        private static bool Turn(Component c, Vector3 eye, Quaternion delta, float weight, bool progress) =>
            c != null && Turn(c.transform, eye, delta, weight, progress);

        private static bool Turn(Transform t, Vector3 eye, Quaternion delta, float weight, bool progress)
        {
            if (t == null || !t.gameObject.activeInHierarchy || !Centre(t, out Vector3 centre))
            {
                return false;
            }
            float scale = Mathf.Lerp(1f, Mathf.Clamp(Vector3.Distance(eye, centre) / ScaleStartDistance, 1f, MaxScale), weight);
            // Progress bars float well above head height over their appliance; from the eye, standing at the appliance,
            // that is above the top of the view. Bring them down to just above eye level.
            Vector3 shift = progress && centre.y > MaxProgressHeight ? Vector3.down * ((centre.y - MaxProgressHeight) * weight) : Vector3.zero;
            Save(t);
            t.SetPositionAndRotation(centre + shift + (delta * ((t.position - centre) * scale)), delta * t.rotation);
            t.localScale = t.localScale * scale;
            return true;
        }

        private static bool Centre(Transform t, out Vector3 centre)
        {
            _renderers.Clear();
            t.GetComponentsInChildren(false, _renderers);
            bool any = false;
            Bounds bounds = default;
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
            centre = any ? bounds.center : t.position;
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
