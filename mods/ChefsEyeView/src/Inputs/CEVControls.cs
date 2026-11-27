using System.Collections;
using System.Reflection;
using Controllers;
using HarmonyLib;
using Kitchen.Modules;
using KitchenData;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChefsEyeView.Inputs
{
    // The first-person toggle and the gamepad look stick as real game actions, added to each local player's
    // InputActionMap the same way RoT adds its bird's-eye control (see RoT's GAME_INTERNALS "Input and rebinding").
    // The toggle is rebindable in the profile's Controls menu; the binding is saved in the profile like vanilla's.
    public static class CEVControls
    {
        public const string ToggleAction = "CEVToggle";
        public const string LookAction = "CEVLook";
        public const string PeekAction = "CEVPeek";
        public const string ToggleLabel = "First person";
        public const string PeekLabel = "Overhead peek (hold)";
        public const string KeyboardPeek = "<Keyboard>/tab";
        // Right shoulder: unbound in vanilla's gamepad map (RoT's GAME_INTERNALS lists the free buttons).
        public const string GamepadPeek = "<Gamepad>/rightShoulder";
        public const string KeyboardToggle = "<Keyboard>/f5";
        // Right stick click, held, so a hard push on the look stick doesn't flip the view by accident.
        public const string GamepadToggle = "<Gamepad>/rightStickPress";
        public const string GamepadToggleInteraction = "hold(duration=0.4)";
        public const string GamepadLook = "<Gamepad>/rightStick";

        // Degrees per mouse count at "Normal" sensitivity, and degrees per second at full stick deflection.
        private const float MouseDegreesPerCount = 0.12f;
        private const float StickDegreesPerSecond = 200f;

        private static readonly FieldInfo PlayersField = AccessTools.Field(typeof(BaseInputSource), "Players");

        public static void AddTo(InputActionMap map, bool keyboard)
        {
            if (map == null || (map.FindAction(ToggleAction) != null && map.FindAction(PeekAction) != null))
            {
                return;
            }
            bool wasEnabled = map.enabled;
            if (wasEnabled)
            {
                map.Disable();
            }
            if (map.FindAction(ToggleAction) == null)
            {
                if (keyboard)
                {
                    map.AddAction(ToggleAction, InputActionType.Button, KeyboardToggle);
                }
                else
                {
                    InputAction toggle = map.AddAction(ToggleAction, InputActionType.Button);
                    toggle.AddBinding(GamepadToggle, interactions: GamepadToggleInteraction);
                    map.AddAction(LookAction, InputActionType.Value, GamepadLook, expectedControlLayout: "Vector2");
                }
            }
            if (map.FindAction(PeekAction) == null)
            {
                map.AddAction(PeekAction, InputActionType.Button, keyboard ? KeyboardPeek : GamepadPeek);
            }
            if (wasEnabled)
            {
                map.Enable();
            }
        }

        // The real input source's data for this player ID, or null (no such local device player, e.g. a test player).
        public static PlayerData GetPlayerData(int playerId)
        {
            if (!(InputSourceIdentifier.DefaultInputSource is BaseInputSource source)
                || !(PlayersField?.GetValue(source) is IDictionary players)
                || !players.Contains(playerId))
            {
                return null;
            }
            return players[playerId] as PlayerData;
        }

        public static bool OwnsPlayer(int playerId) => GetPlayerData(playerId) != null;

        public static bool GlobalLocked => InputSourceIdentifier.DefaultInputSource is BaseInputSource source && source.GlobalLock.IsLocked;

        public static bool IsKeyboard(PlayerData player) => player?.InputData?.Device is Keyboard || player?.InputData?.Device is Mouse;

        private static InputAction FindOrAdd(PlayerData player, string action)
        {
            InputActionMap map = player?.InputData?.Map;
            if (map == null)
            {
                return null;
            }
            if (map.FindAction(ToggleAction) == null || map.FindAction(PeekAction) == null)
            {
                AddTo(map, IsKeyboard(player));
            }
            return map.FindAction(action);
        }

        // True while this player holds the peek binding.
        public static bool PeekHeld(int playerId)
        {
            PlayerData player = GetPlayerData(playerId);
            InputAction action = FindOrAdd(player, PeekAction);
            // Shift+Tab is the Steam overlay, not a peek.
            if (IsKeyboard(player) && Keyboard.current != null && Keyboard.current.shiftKey.isPressed)
            {
                return false;
            }
            return action != null && action.IsPressed();
        }

        // True if this player's toggle binding fired this frame.
        public static bool TogglePressed(int playerId)
        {
            InputAction action = FindOrAdd(GetPlayerData(playerId), ToggleAction);
            return action != null && action.triggered;
        }

        // Look change this frame in degrees (x = yaw, y = pitch, up positive). Mouse for keyboard players, right
        // stick for gamepad players. Zero for players without a device.
        public static Vector2 LookDelta(int playerId)
        {
            PlayerData player = GetPlayerData(playerId);
            if (player == null)
            {
                return Vector2.zero;
            }
            Vector2 delta;
            if (IsKeyboard(player))
            {
                delta = Mouse.current != null ? Mouse.current.delta.ReadValue() * MouseDegreesPerCount : Vector2.zero;
            }
            else
            {
                InputAction look = FindOrAdd(player, LookAction);
                Vector2 stick = look != null ? look.ReadValue<Vector2>() : Vector2.zero;
                // Squared response: fine aim near the centre, fast turns at the rim.
                stick = new Vector2(stick.x * Mathf.Abs(stick.x), stick.y * Mathf.Abs(stick.y));
                delta = stick * (StickDegreesPerSecond * Time.unscaledDeltaTime);
            }
            delta *= CEVSettings.Sensitivity;
            if (CEVSettings.InvertY)
            {
                delta.y = -delta.y;
            }
            return delta;
        }
    }

    [HarmonyPatch(typeof(Maps), nameof(Maps.NewKeyboard))]
    public static class KeyboardMapPatch
    {
        public static void Postfix(InputActionMap __result) => CEVControls.AddTo(__result, true);
    }

    [HarmonyPatch(typeof(Maps), nameof(Maps.NewGamepad))]
    public static class GamepadMapPatch
    {
        public static void Postfix(InputActionMap __result) => CEVControls.AddTo(__result, false);
    }

    // A "First person" row under the vanilla rebind rows, only while the feature is on.
    [HarmonyPatch(typeof(ControlRebindElement), nameof(ControlRebindElement.Setup))]
    public static class RebindMenuPatch
    {
        public static void Postfix(ControlRebindElement __instance)
        {
            if (!CEVFeatures.FirstPersonOn)
            {
                return;
            }
            GlobalLocalisation localisation = GameData.Main?.GlobalLocalisation;
            foreach (string label in new[] { CEVControls.ToggleLabel, CEVControls.PeekLabel })
            {
                if (localisation?.Text != null && !localisation.Text.ContainsKey(label))
                {
                    localisation.Text[label] = label;
                }
            }
            __instance.AddRebindOption(CEVControls.ToggleLabel, CEVControls.ToggleAction);
            __instance.AddRebindOption(CEVControls.PeekLabel, CEVControls.PeekAction);
        }
    }
}
