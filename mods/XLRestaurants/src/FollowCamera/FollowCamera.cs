using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cinemachine;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using UnityEngine;

namespace XLRestaurants.FollowCamera
{
    // GameCreator builds a ViewBoundsMaintainer around the main camera's CinemachineTargetGroup each time it creates a
    // game world. Remember both so the driver can take over the target list. The driver also finds them through
    // Session.GameCreator if this patch didn't run (e.g. the world existed before the patch was applied).
    [HarmonyPatch(typeof(ViewBoundsMaintainer), MethodType.Constructor, typeof(CinemachineTargetGroup))]
    public static class CaptureTargetGroupPatch
    {
        public static void Postfix(ViewBoundsMaintainer __instance, CinemachineTargetGroup target_group)
        {
            FollowCameraDriver.TargetGroup = target_group;
            FollowCameraDriver.Maintainer = __instance;
        }
    }

    // Two jobs, both on every client (each screen is its own):
    //
    // 1. Zoom limits. The vanilla virtual camera is a CinemachineFramingTransposer (DollyThenZoom) framing a
    //    CinemachineTargetGroup, with distance 30-40 and FOV 10-25. 40 / 25 caps the zoom-out at about a vanilla-size
    //    restaurant, so an XL floor didn't fit (front door and street cut off). In a restaurant the caps are raised
    //    to distance 90 at the vanilla FOV 25 (a wider FOV distorted the view), about 2.25x across. The transposer only zooms out as far as its targets need, so a
    //    vanilla-size restaurant still looks the same. The HQ and other scenes get the vanilla caps back.
    // 2. Follow. During a restaurant run, unless bird's-eye is on, the target list is replaced with this machine's own
    //    players, so the camera centres on their midpoint and zooms in as far as it can while keeping them in view.
    //    Bird's-eye puts the vanilla targets back (the restaurant bound markers), which frame the whole restaurant.
    //
    // Driven by FollowCameraSystem (an IModSystem, so it runs every frame in every game world the game creates)
    // rather than a MonoBehaviour: a GameObject created in Mod.OnPostActivate never received LateUpdate (mod
    // activation happens before the boot scene / input system is up), so the driver silently never ran.
    // Ticking from a system in Update is early enough: Cinemachine reads m_Targets in LateUpdate.
    public static class FollowCameraDriver
    {
        // Room kept around each player comes from FollowCameraSettings.PlayerRadius (the "Follow zoom" preference).
        private const float RescanInterval = 0.5f;

        private const float VanillaMaxDistance = 40f;
        private const float VanillaMaxFOV = 25f;
        // Vanilla FOV, more distance: zooming out by FOV (the old 50) gave a wide-angle perspective that showed the void
        // behind the back wall and stretched walls. 90 at FOV 25 fits about 2.25x the vanilla height, enough for XL.
        private const float RestaurantMaxDistance = 90f;
        private const float RestaurantMaxFOV = VanillaMaxFOV;
        // Far clip needed to draw the floor from the raised max distance.
        private const float RestaurantFarClip = 300f;

        private static readonly FieldInfo IsMyPlayerField = AccessTools.Field(typeof(PlayerView), "IsMyPlayer");
        private static readonly FieldInfo MovementRootField = AccessTools.Field(typeof(PlayerMovementComponent), "RootTransform");
        private static readonly FieldInfo MaintainerTargetsField = AccessTools.Field(typeof(ViewBoundsMaintainer), "Targets");
        private static readonly FieldInfo MaintainerDefaultsField = AccessTools.Field(typeof(ViewBoundsMaintainer), "DefaultTargets");
        private static readonly FieldInfo CreatorTargetGroupField = AccessTools.Field(typeof(GameCreator), "TargetGroup");
        private static readonly FieldInfo CreatorCameraField = AccessTools.Field(typeof(GameCreator), "CinemachineCamera");
        private static readonly FieldInfo RouterMaintainerField = AccessTools.Field(typeof(RouterManager), "ViewBoundsMaintainer");

        private const float StateLogInterval = 30f;

        private static readonly List<Transform> _localPlayers = new List<Transform>();
        private static float _nextScan;
        // A local player's view is replaced when they switch to or from crane (advanced build) mode: the followed
        // transform is destroyed and a new view appears a frame or more later. Until it is found, the camera keeps
        // framing where the players were (an anchor at their last midpoint) instead of falling back to the vanilla
        // whole-restaurant framing, which read as a jarring zoom-out (playtest 2026-12-03).
        private const float LostViewGraceSeconds = 1.5f;
        private static Transform _anchor;
        private static Vector3 _lastMidpoint;
        private static bool _haveMidpoint;
        private static float _graceUntil;
        private static bool _overriding;
        private static string _lastState;
        private static float _nextStateLog;
        private static int _lastFrame = -1;
        private static bool _started;
        private static CinemachineFramingTransposer _transposer;
        private static CinemachineVirtualCamera _vcam;
        private static float _vanillaFarClip;

        public static CinemachineTargetGroup TargetGroup { get; set; }
        public static ViewBoundsMaintainer Maintainer { get; set; }

        // The bird's-eye control (F6 / controller View-Select-Back button by default, rebindable; see BirdsEyeControl) switches to the
        // vanilla whole-restaurant view and back. Per machine, not saved.
        public static bool BirdsEye { get; private set; }

        // Called by FollowCameraSystem in every world; only the first call per frame does anything.
        public static void Tick(Unity.Entities.EntityManager em)
        {
            if (Time.frameCount == _lastFrame)
            {
                return;
            }
            _lastFrame = Time.frameCount;

            if (!_started)
            {
                _started = true;
                Debug.Log($"[XLR] Follow camera driver started (scene={GameInfo.CurrentScene}, "
                    + $"feature(run lock)={XLRFeatures.IsOn(em, XLRFeatures.FollowCamera)}, "
                    + $"pref={XLRFeatures.Set.GetPreference(XLRFeatures.FollowCamera)})");
            }

            if (BirdsEyeControl.PressedThisFrame())
            {
                BirdsEye = !BirdsEye;
                Debug.Log($"[XLR] Follow camera: bird's-eye {(BirdsEye ? "on" : "off")}");
            }

            FindCameraParts();
            if (FollowCameraSettings.PatienceHud)
            {
                // Created early (HQ) so its one-off font warm-up never lands in service.
                ModCommon.Hud.PatienceHud.Ensure();
            }
            bool inRestaurant = GameInfo.CurrentScene == SceneType.Kitchen;
            ApplyZoomLimits(inRestaurant);

            bool enabled = XLRFeatures.Set.GetPreference(XLRFeatures.FollowCamera);
            bool wanted = TargetGroup != null && !BirdsEye && inRestaurant && enabled;

            if (wanted && Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + RescanInterval;
                ScanLocalPlayers();
            }
            if (_localPlayers.RemoveAll(t => t == null) > 0 && wanted)
            {
                // A followed view went away (crane mode switch): look for its replacement now, and hold the shot.
                ScanLocalPlayers();
                _nextScan = Time.unscaledTime + RescanInterval;
                _graceUntil = Time.unscaledTime + LostViewGraceSeconds;
            }
            if (wanted && _localPlayers.Count == 0 && _overriding && _haveMidpoint && Time.unscaledTime < _graceUntil)
            {
                // Still waiting for the new view: keep it every frame rather than every RescanInterval.
                ScanLocalPlayers();
            }

            if (wanted && _localPlayers.Count > 0)
            {
                Vector3 sum = Vector3.zero;
                foreach (Transform t in _localPlayers)
                {
                    sum += t.position;
                }
                _lastMidpoint = sum / _localPlayers.Count;
                _haveMidpoint = true;
                TargetGroup.m_Targets = _localPlayers
                    .Select(t => new CinemachineTargetGroup.Target { target = t, radius = FollowCameraSettings.PlayerRadius, weight = 1f })
                    .ToArray();
                _overriding = true;
                // Off-screen patience bars (the door queue especially) summarised on the left. Chef View's first
                // person outranks this claim if both mods are installed (see ModCommon PatienceHud).
                if (FollowCameraSettings.PatienceHud)
                {
                    ModCommon.Hud.PatienceHud.Show(ModCommon.Hud.PatienceHud.PriorityFollowCamera);
                }
            }
            else if (wanted && _overriding && _haveMidpoint && Time.unscaledTime < _graceUntil)
            {
                Transform anchor = Anchor();
                anchor.position = _lastMidpoint;
                TargetGroup.m_Targets = new[] { new CinemachineTargetGroup.Target { target = anchor, radius = FollowCameraSettings.PlayerRadius, weight = 1f } };
            }
            else if (_overriding)
            {
                _haveMidpoint = false;
                RestoreVanillaTargets();
                _overriding = false;
            }

            if (inRestaurant)
            {
                string state = !enabled ? "off (preference)"
                    : TargetGroup == null ? "off (camera target group not found)"
                    : BirdsEye ? "bird's-eye"
                    : _localPlayers.Count == 0 ? "waiting for local players"
                    : $"following {_localPlayers.Count} local player(s)";
                if (state != _lastState || Time.unscaledTime >= _nextStateLog)
                {
                    _lastState = state;
                    _nextStateLog = Time.unscaledTime + StateLogInterval;
                    Debug.Log($"[XLR] Follow camera: {state} (targets={TargetGroup?.m_Targets?.Length ?? -1}, "
                        + $"transposer={(_transposer != null ? "found" : "missing")}, maintainer={(Maintainer != null ? "found" : "missing")})");
                }
            }
            else
            {
                _lastState = null;
            }
        }

        // Falls back to the GameCreator's own fields when the constructor patch didn't capture them.
        private static void FindCameraParts()
        {
            GameCreator creator = Session.GameCreator;
            if (creator == null)
            {
                return;
            }
            if (TargetGroup == null)
            {
                TargetGroup = CreatorTargetGroupField?.GetValue(creator) as CinemachineTargetGroup;
            }
            if (Maintainer == null && creator.CurrentWorld != null && creator.CurrentWorld.IsCreated)
            {
                RouterManager router = creator.CurrentWorld.GetExistingSystem<RouterManager>();
                if (router != null)
                {
                    Maintainer = RouterMaintainerField?.GetValue(router) as ViewBoundsMaintainer;
                }
            }
            if (_transposer == null && CreatorCameraField?.GetValue(creator) is CinemachineVirtualCamera vcam && vcam != null)
            {
                _vcam = vcam;
                _vanillaFarClip = vcam.m_Lens.FarClipPlane;
                _transposer = vcam.GetCinemachineComponent<CinemachineFramingTransposer>();
            }
        }

        private static void ApplyZoomLimits(bool inRestaurant)
        {
            if (_transposer == null)
            {
                return;
            }
            _transposer.m_MaximumDistance = inRestaurant ? RestaurantMaxDistance : VanillaMaxDistance;
            _transposer.m_MaximumFOV = inRestaurant ? RestaurantMaxFOV : VanillaMaxFOV;
            if (_vcam != null)
            {
                _vcam.m_Lens.FarClipPlane = inRestaurant ? Mathf.Max(_vanillaFarClip, RestaurantFarClip) : _vanillaFarClip;
            }
        }

        private static Transform Anchor()
        {
            if (_anchor == null)
            {
                var go = new GameObject("XLR follow camera anchor");
                Object.DontDestroyOnLoad(go);
                _anchor = go.transform;
            }
            return _anchor;
        }

        private static void ScanLocalPlayers()
        {
            _localPlayers.Clear();
            foreach (PlayerView view in Object.FindObjectsOfType<PlayerView>())
            {
                if (IsMyPlayerField != null && IsMyPlayerField.GetValue(view) is bool mine && mine)
                {
                    _localPlayers.Add(MovingTransform(view));
                }
            }
        }

        // A local player's movement component moves its RootTransform; follow that rather than the view's own
        // transform in case they differ.
        private static Transform MovingTransform(PlayerView view)
        {
            PlayerMovementComponent movement = view.GetComponentInChildren<PlayerMovementComponent>();
            if (movement != null && MovementRootField?.GetValue(movement) is Transform root && root != null)
            {
                return root;
            }
            return view.transform;
        }

        // The vanilla maintainer only writes the target list when a view changes, so put back what it would show.
        private static void RestoreVanillaTargets()
        {
            if (TargetGroup == null || Maintainer == null)
            {
                return;
            }
            List<CinemachineTargetGroup.Target> targets = MaintainerTargetsField?.GetValue(Maintainer) as List<CinemachineTargetGroup.Target>;
            List<CinemachineTargetGroup.Target> defaults = MaintainerDefaultsField?.GetValue(Maintainer) as List<CinemachineTargetGroup.Target>;
            if (targets != null && targets.Count > 0)
            {
                TargetGroup.m_Targets = targets.ToArray();
            }
            else if (defaults != null)
            {
                TargetGroup.m_Targets = defaults.ToArray();
            }
        }
    }

    // Ticks the follow camera every frame, in the HQ and in restaurants (on every client).
    public class FollowCameraSystem : GenericSystemBase, IModSystem
    {
        protected override void OnUpdate()
        {
            FollowCameraDriver.Tick(EntityManager);
        }
    }
}
