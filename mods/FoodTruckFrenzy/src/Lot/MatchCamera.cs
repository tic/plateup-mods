using System.Reflection;
using Cinemachine;
using FoodTruckFrenzy.Match;
using Kitchen;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lot
{
    // Lets the vanilla fixed camera show a whole wide match lot, in two parts:
    //  - AddLotBoundMarkers (host) adds camera bound markers far enough out that the whole lot is on screen;
    //  - MatchCamera (every machine) raises the camera's zoom-out cap so it can frame them.
    //
    // The restaurant camera is a Cinemachine virtual camera (GameCreator's private CinemachineCamera) whose
    // CinemachineFramingTransposer frames the bound markers (CMaintainInView, ViewType.Marker) that CreateNewKitchen and
    // ExpandBoundsAtNight put around the layout's CBounds. GameCreator.PerformInitialSetup sets m_GroupFramingSize 1.2
    // (the markers fill 120% of the screen, so their outer margin is cut off on purpose) and dollies out to at most
    // m_MaximumDistance 40 at FOV 25. In game a 4-truck lot (34 tiles wide) lost its outer rings off both sides by day
    // and night. Markers are vanilla's own mechanism and keep every camera setting but the cap untouched (lowering the
    // framing size made the lot fit as well).
    public class MatchCamera : MonoBehaviour
    {
        // The cap at 16:9. A narrower screen needs the camera further out for the same lot width (the framing transposer
        // fits the markers' width, and the visible width shrinks with the aspect ratio), so the cap scales by
        // (16/9) / aspect: about 80 at 4:3.
        public const float MaxDistance = 60f;
        private const float FarClip = 250f;
        private const float WideAspect = 16f / 9f;
        private const int FindAttempts = 300;

        private static readonly FieldInfo CameraField = typeof(GameCreator).GetField("CinemachineCamera", BindingFlags.Instance | BindingFlags.NonPublic);

        // Shared by every instance: the values to restore, captured when the first instance applies and none is active
        // yet, and restored when the last one goes. A lot view rebuilt on reload or restart-day can start before the old
        // one is destroyed; per-instance capture would then record FTF's own raised values as "vanilla".
        private static int _active;
        private static float _vanillaDistance;
        private static float _vanillaFarClip;
        private static CinemachineVirtualCamera _vcam;
        private static CinemachineFramingTransposer _transposer;

        private bool _applied;
        private int _attempts;

        // The cap for the current screen shape.
        public static float Cap() => MaxDistance * Mathf.Max(1f, WideAspect / Mathf.Max(0.5f, (float)Screen.width / Mathf.Max(1, Screen.height)));

        private void Update()
        {
            if (_transposer == null && !Find())
            {
                return;
            }
            if (!_applied)
            {
                _applied = true;
                if (_active == 0)
                {
                    _vanillaDistance = _transposer.m_MaximumDistance;
                    _vanillaFarClip = _vcam.m_Lens.FarClipPlane;
                }
                _active++;
                Debug.Log($"[FTF] Match camera: zoom-out cap {_vanillaDistance} -> {Mathf.Max(_vanillaDistance, Cap())}"
                    + $" ({Screen.width}x{Screen.height}), far clip {_vanillaFarClip} -> {Mathf.Max(_vanillaFarClip, FarClip)}, active {_active}");
            }
            float cap = Mathf.Max(_vanillaDistance, Cap());
            if (!Mathf.Approximately(_transposer.m_MaximumDistance, cap))
            {
                _transposer.m_MaximumDistance = cap;
            }
            if (_vcam.m_Lens.FarClipPlane < FarClip)
            {
                _vcam.m_Lens.FarClipPlane = FarClip;
            }
        }

        // Looks for the vanilla camera; gives up (and stops updating) after FindAttempts frames with a warning, instead of
        // a reflection lookup every frame for the rest of the match.
        private bool Find()
        {
            GameCreator creator = Session.GameCreator;
            _vcam = creator != null ? CameraField?.GetValue(creator) as CinemachineVirtualCamera : null;
            _transposer = _vcam != null ? _vcam.GetCinemachineComponent<CinemachineFramingTransposer>() : null;
            if (_transposer != null)
            {
                return true;
            }
            if (++_attempts >= FindAttempts)
            {
                Debug.LogWarning($"[FTF] Match camera: vanilla camera not found (creator {(creator != null ? "found" : "missing")},"
                    + $" field {(CameraField != null ? "found" : "missing")}); a 4-truck lot may not fit the screen");
                enabled = false;
            }
            return false;
        }

        private void OnDestroy()
        {
            if (!_applied)
            {
                return;
            }
            _active--;
            if (_active > 0 || _transposer == null)
            {
                return;
            }
            _transposer.m_MaximumDistance = _vanillaDistance;
            if (_vcam != null)
            {
                _vcam.m_Lens.FarClipPlane = _vanillaFarClip;
            }
            Debug.Log($"[FTF] Match camera: restored zoom-out cap {_vanillaDistance}, far clip {_vanillaFarClip}");
        }

        // Test hook (the harness's "call"): the live camera values, so a test can check they are vanilla again outside a
        // match. Works in any scene.
        public static string CameraReport()
        {
            GameCreator creator = Session.GameCreator;
            var vcam = creator != null ? CameraField?.GetValue(creator) as CinemachineVirtualCamera : null;
            var transposer = vcam != null ? vcam.GetCinemachineComponent<CinemachineFramingTransposer>() : null;
            return transposer == null
                ? $"camera not found; active {_active}"
                : $"maxDistance {transposer.m_MaximumDistance}, farClip {vcam.m_Lens.FarClipPlane}, active {_active}, screen {Screen.width}x{Screen.height}";
        }

        // Test hook: resizes the game window (windowed), for checking the framing at another aspect ratio. The harness
        // runner restores the player's own window size from its registry backup after the run.
        public static string SetWindowSize(int width, int height)
        {
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
            Debug.Log($"[FTF] Test hook: window size set to {width}x{height}");
            return $"{width}x{height}";
        }

        // The widest screen FTF plans for when it hides customers off screen (21:9): the host can't know its clients'.
        public const float WidestAspect = 21f / 9f;
        // And the narrowest (4:3), which shows the most of the lot's depth.
        public const float NarrowestAspect = 4f / 3f;

        // The ground the camera shows round the lot on a screen of this aspect ratio: VisibleRect widened (or deepened) the
        // way the framing transposer fits the markers' rectangle to the screen. Used for the weather (this machine's
        // screen) and, at PlanningAspect, for spawning and despawning customers out of view.
        public static void ScreenRect(FtfLot lot, float aspect, out float minX, out float maxX, out float minZ, out float maxZ)
        {
            VisibleRect(lot, out minX, out maxX, out minZ, out maxZ);
            float cx = (minX + maxX) / 2f;
            float cz = (minZ + maxZ) / 2f;
            float halfX = (maxX - minX) / 2f;
            float halfZ = (maxZ - minZ) / 2f;
            float screenHalfX = Mathf.Max(halfX, halfZ * aspect);
            float screenHalfZ = Mathf.Max(halfZ, halfX / Mathf.Max(0.1f, aspect));
            minX = cx - screenHalfX;
            maxX = cx + screenHalfX;
            minZ = cz - screenHalfZ;
            maxZ = cz + screenHalfZ;
        }

        // The aspect ratio to plan off-screen positions for: this machine's, but at least WidestAspect.
        public static float PlanningAspect() => Mathf.Max(WidestAspect, (float)Screen.width / Mathf.Max(1, Screen.height));

        // The rectangle of the lot the camera shows when it frames FTF's bound markers (AddLotBoundMarkers): the markers'
        // rectangle shrunk by vanilla's 120% framing, before the screen's aspect ratio widens it (ScreenRect).
        public static void VisibleRect(FtfLot lot, out float minX, out float maxX, out float minZ, out float maxZ)
        {
            AddLotBoundMarkers.MarkerRect(lot, out float cx, out float cz, out float hx, out float hz);
            hx /= AddLotBoundMarkers.VanillaFraming;
            hz /= AddLotBoundMarkers.VanillaFraming;
            minX = cx - hx;
            maxX = cx + hx;
            minZ = cz - hz;
            maxZ = cz + hz;
        }
    }

    // Tags FTF's own camera bound markers.
    public struct CFtfBoundMarker : IComponentData, IModComponent
    {
    }

    // Host: four extra camera bound markers at the corners of a rectangle around the lot, scaled so that with vanilla's
    // 120% framing the lot plus a tile of margin fills about Fill of the screen. Created once per match, the first frame
    // the match exists; they are ordinary saved entities, so a reload brings them back like vanilla's own markers. Clients
    // get them as Marker views, which ViewBoundsMaintainer frames on every machine.
    public class AddLotBoundMarkers : GameSystemBase, IModSystem
    {
        public const float VanillaFraming = 1.2f;
        private const float Fill = 0.9f;
        private const float Margin = 1.5f;

        private EntityQuery _markers;

        protected override void Initialise()
        {
            base.Initialise();
            _markers = GetEntityQuery(typeof(CFtfBoundMarker));
        }

        protected override void OnUpdate()
        {
            if (!_markers.IsEmpty || !Has<SKitchenMarker>() || !Has<SFtfMatch>())
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            MarkerRect(lot, out float cx, out float cz, out float hx, out float hz);
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float sz in new[] { -1f, 1f })
                {
                    Entity e = EntityManager.CreateEntity(typeof(CRequiresView), typeof(CMaintainInView), typeof(CPosition), typeof(CFtfBoundMarker));
                    EntityManager.SetComponentData(e, new CRequiresView { Type = ViewType.Marker });
                    EntityManager.SetComponentData(e, new CPosition(new Vector3(cx + (sx * hx), 0f, cz + (sz * hz))));
                }
            }
            Debug.Log($"[FTF] Camera bound markers added at x {cx - hx:0.0}..{cx + hx:0.0}, z {cz - hz:0.0}..{cz + hz:0.0} (lot {lot.Bounds})");
        }

        // Centre and half-size of the markers' rectangle: the lot plus Margin, scaled so the lot fills about Fill of the
        // screen under vanilla's 120% framing.
        public static void MarkerRect(FtfLot lot, out float cx, out float cz, out float hx, out float hz)
        {
            float scale = VanillaFraming / Fill;
            cx = (lot.Bounds.MinX + lot.Bounds.MaxX) / 2f;
            cz = (lot.Bounds.MinY + lot.Bounds.MaxY) / 2f;
            hx = ((lot.Bounds.Width / 2f) + Margin) * scale;
            hz = ((lot.Bounds.Depth / 2f) + Margin) * scale;
        }
    }
}
