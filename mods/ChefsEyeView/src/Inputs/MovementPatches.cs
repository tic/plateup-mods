using System;
using System.Collections.Generic;
using ChefsEyeView.Eye;
using Controllers;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace ChefsEyeView.Inputs
{
    // What the host sees of the first-person player's stick.
    //
    // The host aims Grab/Act with AttemptInteraction:
    //   direction = normalizesafe((Movement.x, 0, Movement.y), facing); target point = position + direction * 0.7
    // i.e. it reads the raw stick as a WORLD direction. Vanilla's camera never yaws, so "stick up" is world +z there.
    // In first person "stick up" means "where I look", so the movement sent to the host is replaced by the look
    // direction scaled by the stick's deflection (zero stays zero, and then the host falls back to the facing, which is
    // also the look direction). Grab/Act therefore always aim where the player looks, moving or not.
    //
    // Local movement doesn't read this value (PlayerWalkingComponent reads the raw stick from the input source), and
    // other machines only use it to predict this chef between position updates.
    //
    // Magnitude. Every reader of the sent Movement (grep of the decompile): AttemptInteraction (host aim: direction
    // only, math.normalizesafe), and on every other machine PlayerWalkingComponent.UpdateMovement(is_my_player: false)
    // (and the crane component at night, when first person is off), which predicts this chef from it: it turns the chef
    // toward it and, only if |MovementVector| > MovementDeadzone (0.5 on the player prefab, read at runtime), pushes it
    // forward and sets IsMoving, which drives the walk animation (Animator "MovementSpeed") and footstep effects.
    // - Walking roughly forward (stick within 45 degrees of straight ahead): the full magnitude is sent, so other
    //   players see the walk animation; their prediction pushes along the facing, at most 45 degrees off the real path,
    //   and RubberBandInterpolator (lerp 0.5 per update toward the reported position) absorbs that.
    // - Strafing or backing up: the magnitude is capped just under the deadzone (0 stays 0). The host's aim is
    //   unchanged (normalizesafe), and other players' prediction only turns the chef instead of pushing it the wrong
    //   way; the reported positions move it. The cost: no walk animation for them while it strafes.
    // The 3 s resend cache in InputSource.SetInputUpdate compares the rewritten state exactly (InputState.Equals,
    // Mathf.Approximately per component), so any change of direction or magnitude is sent at once.
    public static class SentMovement
    {
        // Quantised so turning with the stick held doesn't send a new input state every frame.
        private const float YawStep = 2f;
        private const float FullMagnitudeAngle = 45f;
        private const float UnderDeadzone = 0.9f;

        public static Vector2 LastSent { get; private set; }

        // MovementDeadzone of the walking component (same prefab for every player), refreshed by WalkingPatch.
        public static float RemoteDeadzone { get; set; } = 0.5f;

        // Whether another machine's prediction would push and animate this chef with the last sent movement.
        public static bool RemoteWouldWalk => LastSent.magnitude > RemoteDeadzone;

        public static Vector2 Rewrite(Vector2 stick)
        {
            float magnitude = Mathf.Min(1f, stick.magnitude);
            if (magnitude < 0.01f)
            {
                LastSent = Vector2.zero;
                return Vector2.zero;
            }
            float angle = Mathf.Abs(Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg);
            if (angle > FullMagnitudeAngle)
            {
                magnitude = Mathf.Min(magnitude, RemoteDeadzone * UnderDeadzone);
            }
            Vector3 facing = EyeCamera.YawToForward(Mathf.Round(EyeCamera.BodyYaw / YawStep) * YawStep);
            LastSent = new Vector2(facing.x, facing.z) * magnitude;
            return LastSent;
        }

        // Raw stick of local players whose input reaches the host without going through the input source (test
        // harness players, other mods' injected players), kept for the local movement replacement.
        private static readonly Dictionary<int, (Vector2 Stick, ButtonState Stop, float Time)> _injected =
            new Dictionary<int, (Vector2 Stick, ButtonState Stop, float Time)>();

        public static void RecordInjected(int playerId, Vector2 stick, ButtonState stop) =>
            _injected[playerId] = (stick, stop, Time.unscaledTime);

        public static bool TryGetInjected(int playerId, out Vector2 stick, out ButtonState stop)
        {
            if (_injected.TryGetValue(playerId, out (Vector2 Stick, ButtonState Stop, float Time) entry) && Time.unscaledTime - entry.Time < 0.5f)
            {
                stick = entry.Stick;
                stop = entry.Stop;
                return true;
            }
            stick = Vector2.zero;
            stop = ButtonState.Up;
            return false;
        }
    }

    // Real local input: InputSource.Update builds each player's state, stores the raw copy (what
    // GetCurrentInputData and local movement read), then calls SetInputUpdate, which sends it on unless it is unchanged
    // and less than 3 s old. Rewriting here, before that cache, is what makes turning with the stick held send again.
    [HarmonyPatch(typeof(InputSource), "SetInputUpdate")]
    public static class SetInputUpdatePatch
    {
        public static void Prefix(int player_id, ref InputState state)
        {
            if (EyeCamera.Active && player_id == EyeCamera.PlayerId)
            {
                state.Movement = SentMovement.Rewrite(state.Movement);
            }
        }
    }

    // Local input that didn't come through the input source (on the host only). Real local input was already
    // rewritten above, so it is left alone here.
    [HarmonyPatch(typeof(PlayerManager), nameof(PlayerManager.HandleNewInputData))]
    public static class HandleNewInputDataPatch
    {
        public static void Prefix(ref UserInputUpdate update)
        {
            if (!EyeCamera.Active || update.Data.User != EyeCamera.PlayerId
                || (int)update.SourceIdentifier != (int)InputSourceIdentifier.Identifier
                || CEVControls.OwnsPlayer(update.Data.User))
            {
                return;
            }
            SentMovement.RecordInjected(update.Data.User, update.Data.State.Movement, update.Data.State.StopMoving);
            update.Data.State.Movement = SentMovement.Rewrite(update.Data.State.Movement);
        }
    }

    // Local movement of the first-person chef. Vanilla (PlayerWalkingComponent.UpdateMovement) turns the chef toward
    // the camera-relative stick at 1080 deg/s and only pushes along its forward once within 60 degrees, so there is no
    // strafing. In first person the chef faces the look direction and is pushed along the stick direction relative to
    // the look, with vanilla's force, deadzone and StopMoving. Everyone else's chefs run vanilla, but their predicted
    // movement uses world axes (see CameraVectorsPatch).
    [HarmonyPatch(typeof(PlayerWalkingComponent), nameof(PlayerWalkingComponent.UpdateMovement))]
    public static class WalkingPatch
    {
        private static readonly AccessTools.FieldRef<PlayerMovementComponent, Transform> RootRef =
            AccessTools.FieldRefAccess<PlayerMovementComponent, Transform>("RootTransform");
        private static readonly AccessTools.FieldRef<PlayerWalkingComponent, Rigidbody> RigidbodyRef =
            AccessTools.FieldRefAccess<PlayerWalkingComponent, Rigidbody>("Rigidbody");
        private static readonly AccessTools.FieldRef<PlayerWalkingComponent, Animator> AnimatorRef =
            AccessTools.FieldRefAccess<PlayerWalkingComponent, Animator>("Animator");
        private static readonly AccessTools.FieldRef<PlayerWalkingComponent, float> DeadzoneRef =
            AccessTools.FieldRefAccess<PlayerWalkingComponent, float>("MovementDeadzone");
        private static readonly int MovementSpeedHash = Animator.StringToHash("MovementSpeed");

        [ThreadStatic]
        public static bool PredictingOther;

        public static Vector3 LastMovementVector { get; private set; }

        public static bool Prefix(PlayerWalkingComponent __instance, bool is_my_player, int player_id, CInputData inputs, float speed_factor, float base_speed)
        {
            if (!EyeCamera.Active)
            {
                return true;
            }
            if (!is_my_player || player_id != EyeCamera.PlayerId)
            {
                PredictingOther = !is_my_player;
                return true;
            }

            Transform root = RootRef(__instance);
            if (Mathf.Abs(root.position.y) > 0.001f)
            {
                Vector3 p = root.position;
                p.y = 0f;
                root.position = p;
            }

            Vector2 stick = Vector2.zero;
            ButtonState stop = ButtonState.Up;
            if (!inputs.IsCaptured)
            {
                if (InputSourceIdentifier.DefaultInputSource != null && InputSourceIdentifier.DefaultInputSource.GetCurrentInputData(player_id, out InputState state))
                {
                    stick = state.Movement;
                    stop = state.StopMoving;
                }
                else if (!SentMovement.TryGetInjected(player_id, out stick, out stop))
                {
                    stick = Vector2.zero;
                }
            }

            // Movement is relative to the camera yaw (what the player sees); the chef faces BodyYaw (the look, or the
            // look snapped to 45 degrees), which is what the host aims with. Facing is set directly, not turned at
            // RotationSpeed * speed_factor like vanilla: see GAME_INTERNALS "Facing".
            Vector3 forward = EyeCamera.YawToForward(EyeCamera.Yaw);
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            Vector3 movement = (forward * stick.y) + (right * stick.x);
            LastMovementVector = movement;
            root.rotation = Quaternion.Euler(0f, EyeCamera.BodyYaw, 0f);

            float deadzone = DeadzoneRef(__instance);
            SentMovement.RemoteDeadzone = deadzone;
            bool stopping = stop == ButtonState.Held || stop == ButtonState.Pressed;
            bool moving = movement.magnitude > deadzone && !stopping;
            __instance.IsMoving = moving;
            if (moving)
            {
                Vector3 force = movement.normalized * (base_speed * speed_factor * Time.deltaTime);
                force.y = 0f;
                RigidbodyRef(__instance).AddForce(force);
            }
            Animator animator = AnimatorRef(__instance);
            if (animator != null)
            {
                animator.SetFloat(MovementSpeedHash, moving ? 1 : 0);
            }
            return false;
        }

        public static void Postfix() => PredictingOther = false;
    }

    // Other chefs are predicted from their sent stick through this machine's camera. Their sticks are world-space
    // (vanilla cameras don't yaw, and a first-person player's mod sends world-space), so use world axes for them while
    // this machine's camera is yawed.
    [HarmonyPatch(typeof(PlayerMovementComponent), "GetCameraVectors")]
    public static class CameraVectorsPatch
    {
        public static bool Prefix(ref (Vector3, Vector3) __result)
        {
            if (!EyeCamera.Active || !WalkingPatch.PredictingOther)
            {
                return true;
            }
            __result = (Vector3.forward, Vector3.right);
            return false;
        }
    }

    // ViewHelpers.WorldToScreen drops the depth, so a world-to-screen indicator behind the camera lands mirrored on
    // screen. Never happens top-down; in first person, push such points off screen.
    [HarmonyPatch(typeof(ViewHelpers), nameof(ViewHelpers.WorldToScreen))]
    public static class WorldToScreenPatch
    {
        public static void Postfix(UnityEngine.Camera camera, Vector3 position, ref Vector3 __result)
        {
            if (EyeCamera.EyeWeight > 0f && camera != null && camera.WorldToScreenPoint(position).z <= 0f)
            {
                __result = new Vector3(-10f, -10f, 0f);
            }
        }
    }
}
