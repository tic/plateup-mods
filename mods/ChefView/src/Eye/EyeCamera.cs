using System.Collections.Generic;
using System.Reflection;
using ChefView.Hud;
using ChefView.Inputs;
using Cinemachine;
using Controllers;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using UnityEngine;

namespace ChefView.Eye
{
    // The first-person camera. A second Cinemachine virtual camera at the local chef's head, with a higher priority
    // than the vanilla one while first person is active: the vanilla brain blends to it and back, and the vanilla
    // camera rig (and XLR's follow camera, which only edits the vanilla rig) keeps running underneath untouched.
    //
    // Two layers:
    // - "Active": first person is wanted now (restaurant, day, one local player, not crane, not toggled off, not
    //   peeking). Drives the input/movement patches, the look, the cursor and the eye camera's enabled state.
    // - "EyeWeight": how much of the picture is the eye camera, from the brain's live camera and blend (0 = vanilla,
    //   1 = eye). Drives everything visual (body hiding, sky, held items, indicators, marker, HUD), so those follow the
    //   blend in and out instead of popping.
    //
    // Ticked from EyeCameraSystem (an IModSystem, every frame in every world), not a MonoBehaviour: MonoBehaviours
    // created at mod activation never get updated (see the roadmap's "Lessons that cost time").
    public static class EyeCamera
    {
        public const float DefaultPitch = -10f;
        public const float MinPitch = -70f;
        public const float MaxPitch = 40f;
        // Height of the eye above the chef's root (its feet). Measured in game; see docs/GAME_INTERNALS.md.
        public const float DefaultEyeHeight = 0.95f;
        private const float NearClip = 0.05f;
        private const float FarClip = 150f;
        private const int PriorityBoost = 100;
        private const float RescanInterval = 0.5f;
        private const float StateLogInterval = 30f;
        // The body is hidden once the blend toward the eye is this far along (the camera is about to enter the head)
        // and shown again only when the blend back has gone below 1 - this (the camera has left the head).
        private const float BodyHideWeight = 0.9f;

        private static readonly FieldInfo IsMyPlayerField = AccessTools.Field(typeof(PlayerView), "IsMyPlayer");
        private static readonly AccessTools.FieldRef<PlayerView, PlayerView.ViewData> ViewDataRef =
            AccessTools.FieldRefAccess<PlayerView, PlayerView.ViewData>("Data");
        private static readonly FieldInfo MovementRootField = AccessTools.Field(typeof(PlayerMovementComponent), "RootTransform");
        private static readonly FieldInfo CreatorCameraField = AccessTools.Field(typeof(GameCreator), "CinemachineCamera");

        private static readonly List<PlayerView> _localViews = new List<PlayerView>();
        private static readonly List<PlayerView> _playerViews = new List<PlayerView>();
        private static int _lastFrame = -1;
        private static float _nextScan;
        private static string _lastState;
        private static float _nextStateLog;
        private static GameObject _eye;
        private static CinemachineVirtualCamera _vcam;
        private static CinemachineVirtualCamera _vanillaVcam;
        private static CinemachineBlendDefinition? _vanillaBlend;
        private static CinemachineBrain _blendBrain;
        private static bool _resumeAfterPeek;
        private static bool _bodyHidden;
        private static Vector3 _physicsPrevious;
        private static Vector3 _physicsCurrent;
        private static float _physicsStepTime;

        public const string PeekReason = "peeking";
        private const float PeekBlendSeconds = 0.3f;
        private const float SwitchBlendSeconds = 1f;

        // True while the peek control (Tab / RB) is held, or a test asks for it.
        public static bool Peeking { get; private set; }
        public static bool TestPeek { get; set; }

        // Switched by the toggle control (F5 / hold R3). Per machine, not saved. Switching it off lasts for the rest of
        // the day: it is back on at the start of the next day and of the next run.
        public static bool UserOn { get; set; } = true;

        public static bool Active { get; private set; }
        public static string Reason { get; private set; } = "not started";
        public static int PlayerId { get; private set; }
        public static int LocalPlayers => _localViews.Count;
        public static PlayerView View { get; private set; }
        public static Transform Root { get; private set; }

        // How much of the picture is the eye camera (0 = vanilla view, 1 = eye), following the brain's blend.
        public static float EyeWeight { get; private set; }

        // A menu, popup, pause or overlay has the input: no look, no cursor lock, no HUD.
        public static bool InputBlocked { get; private set; }

        // The ticket rail / edge markers may be drawn: eye fully shown and nothing has the input.
        public static bool HudVisible => Active && EyeWeight >= 0.99f && !InputBlocked;

        // Look angles in degrees. Yaw 0 = world +z (vanilla "up" on screen), 90 = +x. Movement is relative to Yaw.
        public static float Yaw { get; set; }
        public static float Pitch { get; set; } = DefaultPitch;
        // The yaw the chef faces and the host aims with: Yaw, or Yaw snapped to 45 degrees. Never used for movement.
        public static float BodyYaw { get; private set; }

        // Test hooks: keep the yaw a test set instead of taking the chef's facing on activation; override the eye height.
        public static bool KeepYawOnActivate { get; set; }
        // Test hook: turn the look at this many degrees per second (a perfectly steady mouse), see Testing.CVSmooth.
        public static float TestYawRate { get; set; }
        // Test hook: behave as if the first-person player were a keyboard and mouse player (cursor lock and hiding).
        public static bool TestMouseLook { get; set; }
        public static float? EyeHeightOverride { get; set; }

        public static float EyeHeight => EyeHeightOverride ?? DefaultEyeHeight;
        public static CinemachineVirtualCamera Vcam => _vcam;
        public static CinemachineVirtualCamera VanillaVcam => _vanillaVcam;

        public static Vector3 YawToForward(float yaw)
        {
            float rad = yaw * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
        }

        public static void Tick()
        {
            if (Time.frameCount == _lastFrame)
            {
                return;
            }
            _lastFrame = Time.frameCount;

            if (!CVFeatures.FirstPersonOn)
            {
                if (Active)
                {
                    Deactivate("preference off");
                }
                if (_vcam != null)
                {
                    UpdatePresentation();
                    if (EyeWeight <= 0f)
                    {
                        RestoreBlend();
                    }
                }
                return;
            }
            RenderTweaks.EnsureRegistered();
            Overlay.Ensure();
            ModCommon.Hud.PatienceHud.Ensure();
            Escapes.Ensure();

            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + RescanInterval;
                Testing.CVPerf.Mark(Testing.CVPerf.ScanPlayers);
                ScanLocalPlayers();
            }
            _localViews.RemoveAll(v => v == null);

            PlayerView single = _localViews.Count == 1 ? _localViews[0] : null;
            int singleId = single != null ? PlayerIdOf(single) : 0;
            if (single != null && CVControls.TogglePressed(singleId))
            {
                UserOn = !UserOn;
                Debug.Log($"{Mod.LogPrefix} First person toggled {(UserOn ? "on" : "off")}");
            }
            Peeking = single != null && (TestPeek || CVControls.PeekHeld(singleId));

            string reason = WhyNot(single);
            if (reason != null && reason != PeekReason)
            {
                // Resuming "as before the peek" only makes sense straight after a peek.
                _resumeAfterPeek = false;
            }
            if (reason == null)
            {
                if (!Active || View != single)
                {
                    Activate(single, singleId);
                }
                UpdateActive();
            }
            else if (Active)
            {
                Deactivate(reason);
            }
            else
            {
                Reason = reason;
            }
            if (_vcam != null)
            {
                UpdatePresentation();
            }
            LogState();
        }

        private static void LogState()
        {
            string key = Active ? "on" : Reason;
            // Peeking is a routine, frequent state; don't log every press. Outside restaurants only log changes.
            bool quiet = Reason == PeekReason || (key == "on" && _lastState == PeekReason);
            bool periodic = GameInfo.CurrentScene == SceneType.Kitchen && Time.unscaledTime >= _nextStateLog;
            if (quiet && !periodic)
            {
                _lastState = key;
            }
            else if (key != _lastState || periodic)
            {
                _lastState = key;
                _nextStateLog = Time.unscaledTime + StateLogInterval;
                Testing.CVPerf.Mark(Testing.CVPerf.StateLog);
                // Built only when logged: this runs every frame.
                string state = Active ? $"on (player {PlayerId}, yaw {BodyYaw:0}, eye {EyeHeight:0.00})" : $"off ({Reason})";
                Debug.Log($"{Mod.LogPrefix} First person: {state}, scene={GameInfo.CurrentScene}, prep={GameInfo.IsPreparationTime}, local players={_localViews.Count}");
            }
        }

        private static string WhyNot(PlayerView single)
        {
            // Switching first person off lasts for the rest of the day: it is back on at the start of the next day
            // (and of the next run).
            if (GameInfo.CurrentScene != SceneType.Kitchen)
            {
                UserOn = true;
                return "not in a restaurant";
            }
            if (GameInfo.IsPreparationTime)
            {
                UserOn = true;
                return "prep / night";
            }
            if (_localViews.Count == 0)
            {
                return "no local player";
            }
            if (single == null)
            {
                return $"{_localViews.Count} local players share this screen";
            }
            if (single.GetComponentInChildren<PlayerCraneMovementComponent>() != null)
            {
                return "crane mode";
            }
            if (!UserOn)
            {
                return "switched off";
            }
            if (Peeking)
            {
                return PeekReason;
            }
            return MovingTransform(single) == null ? "player view not ready" : null;
        }

        private static void Activate(PlayerView view, int playerId)
        {
            bool fromPeek = _resumeAfterPeek && View == view;
            if (View != view)
            {
                BodyHider.RestoreAll();
                _bodyHidden = false;
            }
            View = view;
            PlayerId = playerId;
            Root = MovingTransform(view);
            if (!KeepYawOnActivate && !fromPeek)
            {
                Yaw = Root.eulerAngles.y;
                Pitch = DefaultPitch;
            }
            _resumeAfterPeek = false;
            BodyYaw = SnapYaw(Yaw);
            EnsureCamera();
            if (_vcam == null)
            {
                Reason = "no camera";
                return;
            }
            Active = true;
            Reason = null;
            _physicsPrevious = _physicsCurrent = Root.position;
            _physicsStepTime = Time.fixedTime;
            PlaceEye();
            SetBlend(fromPeek ? PeekBlendSeconds : SwitchBlendSeconds);
            _vcam.enabled = true;
            if (!fromPeek)
            {
                Debug.Log($"{Mod.LogPrefix} First person on: player {PlayerId}, yaw {Yaw:0}, eye height {EyeHeight:0.00}, "
                    + $"vcam priority {_vcam.Priority} (vanilla {(_vanillaVcam != null ? _vanillaVcam.Priority.ToString() : "?")})");
            }
        }

        // Only the decision layer switches off here; the visuals follow EyeWeight back to the vanilla view.
        private static void Deactivate(string reason)
        {
            Active = false;
            Reason = reason;
            _resumeAfterPeek = reason == PeekReason;
            SetBlend(_resumeAfterPeek ? PeekBlendSeconds : SwitchBlendSeconds);
            if (_vcam != null)
            {
                _vcam.enabled = false;
            }
            TargetMarker.Hide();
            CursorControl.Release();
            if (!_resumeAfterPeek)
            {
                Debug.Log($"{Mod.LogPrefix} First person off: {reason}");
            }
        }

        // Visuals that follow the camera blend: body, sky, marker, view cache (held items and indicators read
        // EyeWeight in RenderTweaks; the HUD reads HudVisible).
        private static void UpdatePresentation()
        {
            EyeWeight = ComputeEyeWeight();
            if (!_bodyHidden && EyeWeight >= BodyHideWeight)
            {
                _bodyHidden = true;
            }
            else if (_bodyHidden && EyeWeight <= 1f - BodyHideWeight)
            {
                _bodyHidden = false;
                BodyHider.RestoreAll();
            }
            if (_bodyHidden && View != null)
            {
                BodyHider.Refresh(View);
            }
            Sky.Apply(EyeWeight);
            if (EyeWeight > 0f)
            {
                ViewCache.Tick();
            }
            if (Active && EyeWeight >= 0.99f && !InputBlocked && CVFeatures.On(CVFeatures.TargetMarker))
            {
                TargetMarker.Show(Root.position, BodyYaw);
            }
            else
            {
                TargetMarker.Hide();
            }
        }

        private static float ComputeEyeWeight()
        {
            CinemachineBrain brain = UnityEngine.Camera.main != null ? UnityEngine.Camera.main.GetComponent<CinemachineBrain>() : null;
            if (brain == null || _vcam == null)
            {
                return 0f;
            }
            CinemachineBlend blend = brain.ActiveBlend;
            if (blend != null)
            {
                if (ReferenceEquals(blend.CamB, _vcam))
                {
                    return Mathf.Clamp01(blend.BlendWeight);
                }
                if (ReferenceEquals(blend.CamA, _vcam))
                {
                    return Mathf.Clamp01(1f - blend.BlendWeight);
                }
                return 0f;
            }
            return ReferenceEquals(brain.ActiveVirtualCamera, _vcam) ? 1f : 0f;
        }

        // The brain's default blend (vanilla: EaseInOut 2 s) is only used when CV switches cameras: vanilla never
        // switches virtual cameras. CV shortens it (quick peek, 1 s for other switches) and restores it when the
        // preference is turned off.
        private static void SetBlend(float seconds)
        {
            CinemachineBrain brain = UnityEngine.Camera.main != null ? UnityEngine.Camera.main.GetComponent<CinemachineBrain>() : null;
            if (brain == null)
            {
                return;
            }
            if (_vanillaBlend == null)
            {
                _vanillaBlend = brain.m_DefaultBlend;
                _blendBrain = brain;
            }
            brain.m_DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Style.EaseInOut, seconds);
        }

        private static void RestoreBlend()
        {
            if (_vanillaBlend != null && _blendBrain != null)
            {
                _blendBrain.m_DefaultBlend = _vanillaBlend.Value;
            }
            _vanillaBlend = null;
            _blendBrain = null;
        }

        private static void UpdateActive()
        {
            PlayerData data = CVControls.GetPlayerData(PlayerId);
            // The global lock (local menus such as pause) holds whatever device the player has.
            bool deviceFree = !CVControls.GlobalLocked && (data == null || !(data.Lock?.IsLocked ?? false));
            InputBlocked = !deviceFree || IsCaptured(View) || IsPaused(View) || Escapes.Any;
            bool look = data != null && !InputBlocked && Application.isFocused;
            if (look)
            {
                Vector2 delta = CVControls.LookDelta(PlayerId);
                Yaw = Mathf.Repeat(Yaw + delta.x, 360f);
                Pitch = Mathf.Clamp(Pitch + delta.y, MinPitch, MaxPitch);
            }
            if (TestYawRate != 0f)
            {
                Yaw = Mathf.Repeat(Yaw + (TestYawRate * Time.deltaTime), 360f);
            }
            // TestMouseLook stands in for a keyboard and mouse player in a focused window (harness players have no
            // device, and the harness window is usually unfocused).
            CursorControl.Update((look && CVControls.IsKeyboard(data)) || (TestMouseLook && !InputBlocked));
            BodyYaw = SnapYaw(Yaw);
            _vcam.m_Lens.FieldOfView = CVSettings.Fov;
            PlaceEye();
            if (CVFeatures.On(CVFeatures.TicketRail) || CVFeatures.On(CVFeatures.EdgeMarkers))
            {
                ViewScan.Tick();
                DishIcons.Tick();
            }
            // Tell other mods (ARM's Order Display HUD row) that the ticket rail holds the top of the screen this frame.
            if (HudVisible && CVFeatures.On(CVFeatures.TicketRail))
            {
                ModCommon.Hud.HudFlags.Raise(ModCommon.Hud.HudFlags.FirstPersonRail);
            }
            // The patience summary on the left (shared with XLR's follow camera; first person outranks it).
            if (HudVisible && CVFeatures.On(CVFeatures.PatienceHud))
            {
                ModCommon.Hud.PatienceHud.Show(ModCommon.Hud.PatienceHud.PriorityFirstPerson);
            }
        }

        // The chef's rigidbody is not interpolated (interpolation None, measured) and moves in 0.02 s physics steps,
        // so a camera glued to it judders at high frame rates. The eye follows the same path one physics step behind,
        // interpolating between the last two physics positions, like Rigidbody interpolation would. Only the camera is
        // smoothed: the chef, its rigidbody and the position the client reports to the host are untouched.
        private static void PlaceEye()
        {
            if (Root == null || _eye == null)
            {
                return;
            }
            Vector3 p = Root.position;
            float step = Mathf.Max(0.001f, Time.fixedDeltaTime);
            Vector3 moved = p - _physicsCurrent;
            if (moved.sqrMagnitude > 1f)
            {
                // A jump of more than a tile (teleport, respawn) is not smoothed.
                _physicsPrevious = _physicsCurrent = p;
            }
            else if (Time.fixedTime != _physicsStepTime)
            {
                // One or more physics steps ran since the last frame. With n steps only the end position is known; the
                // position one step earlier is taken on the straight line from the last known one.
                int steps = Mathf.Max(1, Mathf.RoundToInt((Time.fixedTime - _physicsStepTime) / step));
                _physicsPrevious = steps == 1 ? _physicsCurrent : Vector3.Lerp(_physicsCurrent, p, (steps - 1f) / steps);
                _physicsCurrent = p;
            }
            else if (moved.sqrMagnitude > 1e-10f)
            {
                // Moved outside a physics step (a small snap): shift the pair so the eye follows without a jump back.
                _physicsPrevious += moved;
                _physicsCurrent = p;
            }
            _physicsStepTime = Time.fixedTime;
            // Unity's own Rigidbody interpolation: show the body (Time.time - fixedTime) of the way from the previous
            // physics position to the latest one, i.e. exactly one physics step behind, whatever the frame rate.
            float t = Mathf.Clamp01((Time.time - Time.fixedTime) / step);
            Vector3 smoothed = TestLegacySmoothing ? LegacySmoothed(p, step) : Vector3.Lerp(_physicsPrevious, _physicsCurrent, t);
            _eye.transform.SetPositionAndRotation(smoothed + (Vector3.up * EyeHeight), Quaternion.Euler(-Pitch, Yaw, 0f));
        }

        // Test hook: the first version's smoothing, kept so fp-smooth can show its metric catches the judder. It timed
        // the lerp from the frame that first saw a new physics position instead of from Time.fixedTime, so the eye
        // stood still or jumped ahead whenever frames and 0.02 s steps fell out of phase.
        public static bool TestLegacySmoothing { get; set; }
        private static Vector3 _legacyPrevious;
        private static Vector3 _legacyCurrent;
        private static float _legacyTime;

        private static Vector3 LegacySmoothed(Vector3 p, float step)
        {
            if ((p - _legacyCurrent).sqrMagnitude > 1e-10f)
            {
                _legacyPrevious = (p - _legacyCurrent).sqrMagnitude > 1f ? p : _legacyCurrent;
                _legacyCurrent = p;
                _legacyTime = Time.time;
            }
            return Vector3.Lerp(_legacyPrevious, _legacyCurrent, Mathf.Clamp01((Time.time - _legacyTime) / step));
        }

        public static float SnapYaw(float yaw) => CVSettings.SnapFacing ? Mathf.Repeat(Mathf.Round(yaw / 45f) * 45f, 360f) : yaw;

        private static void EnsureCamera()
        {
            if (_vanillaVcam == null && Session.GameCreator != null)
            {
                _vanillaVcam = CreatorCameraField?.GetValue(Session.GameCreator) as CinemachineVirtualCamera;
            }
            if (_vcam != null)
            {
                _vcam.Priority = (_vanillaVcam != null ? _vanillaVcam.Priority : 10) + PriorityBoost;
                return;
            }
            _eye = new GameObject("CV Eye");
            Object.DontDestroyOnLoad(_eye);
            _vcam = _eye.AddComponent<CinemachineVirtualCamera>();
            _vcam.Priority = (_vanillaVcam != null ? _vanillaVcam.Priority : 10) + PriorityBoost;
            LensSettings lens = _vcam.m_Lens;
            lens.FieldOfView = CVSettings.Fov;
            lens.NearClipPlane = NearClip;
            lens.FarClipPlane = FarClip;
            lens.Orthographic = false;
            _vcam.m_Lens = lens;
            _vcam.enabled = false;
        }

        // From the game's view registry, not FindObjectsOfType (about 3 ms a call in a restaurant; see ViewCache).
        private static void ScanLocalPlayers()
        {
            ViewCache.FindViews(_playerViews);
            _localViews.Clear();
            foreach (PlayerView view in _playerViews)
            {
                if (IsMyPlayerField?.GetValue(view) is bool mine && mine)
                {
                    _localViews.Add(view);
                }
            }
        }

        public static int PlayerIdOf(PlayerView view) => view != null ? ViewDataRef(view).PlayerID : 0;

        private static bool IsCaptured(PlayerView view) => view != null && ViewDataRef(view).Inputs.IsCaptured;

        private static bool IsPaused(PlayerView view) => view != null && ViewDataRef(view).IsPaused;

        // The transform the local movement component moves (XLR follows the same one).
        public static Transform MovingTransform(PlayerView view)
        {
            PlayerMovementComponent movement = view != null ? view.GetComponentInChildren<PlayerMovementComponent>() : null;
            if (movement != null && MovementRootField?.GetValue(movement) is Transform root && root != null)
            {
                return root;
            }
            return view != null ? view.transform : null;
        }
    }

    // Locks and hides the mouse while a keyboard player looks around in first person, and frees it for menus.
    //
    // Vanilla's only cursor writer is Controllers.MouseUI.UpdateMouseVisibility, every frame from MouseUI.Update:
    // Cursor.visible = (mouse position moved in the last 10 s). A locked cursor still reports position changes, so
    // vanilla kept showing it pinned at the centre of the screen. While CV holds the lock, MouseUICursorPatch skips
    // that method (no per-frame show/hide fight); on release the cursor is shown and vanilla's rule takes over again
    // from its next frame.
    public static class CursorControl
    {
        private static bool _locked;

        public static void Update(bool wantLocked)
        {
            if (wantLocked == _locked)
            {
                if (_locked && Cursor.visible)
                {
                    Cursor.visible = false;
                }
                return;
            }
            _locked = wantLocked;
            Cursor.lockState = wantLocked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !wantLocked;
        }

        public static void Release() => Update(false);

        public static bool Locked => _locked;
    }

    [HarmonyPatch(typeof(MouseUI), "UpdateMouseVisibility")]
    public static class MouseUICursorPatch
    {
        public static bool Prefix()
        {
            if (!CursorControl.Locked)
            {
                return true;
            }
            if (Cursor.visible)
            {
                Cursor.visible = false;
            }
            return false;
        }
    }

    public class EyeCameraSystem : GenericSystemBase, IModSystem
    {
        protected override void OnUpdate()
        {
            long start = Testing.CVPerf.Now();
            EyeCamera.Tick();
            Testing.CVPerf.AddTick(start);
        }
    }
}
