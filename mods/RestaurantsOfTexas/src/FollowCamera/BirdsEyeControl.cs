using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Controllers;
using HarmonyLib;
using Kitchen.Modules;
using KitchenData;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RestaurantsOfTexas.FollowCamera
{
    // The bird's-eye toggle as a real game control, so players can rebind it in the profile's Controls menu.
    //
    // Each local player gets an InputActionMap from Controllers.Maps.NewKeyboard / NewGamepad. The game rebinds by
    // action name (InputSource.RequestRebinding -> map.FindAction) and saves overrides per action name into the
    // profile (Maps.SaveBindingOverridesAsJson walks every action in the map). So adding one more action to those maps
    // is enough for rebinding and saving to work; the Controls menu (ControlRebindElement.Setup) just needs a row.
    public static class BirdsEyeControl
    {
        public const string Action = "RoTBirdsEye";
        public const string Label = "Bird's-eye view";
        public const string KeyboardDefault = "<Keyboard>/f6";
        // Select / View / Share / Back: the only gamepad button Controllers.Maps.NewGamepad leaves unbound (face buttons,
        // triggers, left shoulder, d-pad and left stick are gameplay or menu, start is the pause menu). Right stick click
        // was the old default; it is unbound in vanilla too, but players reported it clashing in prep, so it moved.
        public const string GamepadDefault = "<Gamepad>/select";
        public const string OldGamepadDefault = "<Gamepad>/rightStickPress";

        private static readonly FieldInfo PlayersField = AccessTools.Field(typeof(BaseInputSource), "Players");

        public static void AddTo(InputActionMap map, string binding)
        {
            if (map == null || map.FindAction(Action) != null)
            {
                return;
            }
            bool wasEnabled = map.enabled;
            if (wasEnabled)
            {
                map.Disable();
            }
            map.AddAction(Action, InputActionType.Button, binding);
            if (wasEnabled)
            {
                map.Enable();
            }
        }

        private static readonly HashSet<InputAction> _migrated = new HashSet<InputAction>();

        // Maps built by this version get the new default. A profile can still hold a saved override to right stick
        // click (rebinding it to the old default writes one); treat that as the old default and move it to select.
        private static void MigrateOldDefault(InputAction action)
        {
            if (!_migrated.Add(action) || action.bindings.Count == 0)
            {
                return;
            }
            InputBinding binding = action.bindings[0];
            if (binding.effectivePath == OldGamepadDefault)
            {
                action.RemoveBindingOverride(0);
                if (action.bindings[0].effectivePath == OldGamepadDefault)
                {
                    action.ApplyBindingOverride(0, GamepadDefault);
                }
                Debug.Log($"[RoT] Bird's-eye: moved gamepad binding from {OldGamepadDefault} to {action.bindings[0].effectivePath}");
            }
        }

        // True if any local player's bird's-eye binding was pressed this frame. Maps created before the mod loaded
        // don't have the action yet; give it to them here.
        public static bool PressedThisFrame()
        {
            if (!(InputSourceIdentifier.DefaultInputSource is BaseInputSource source)
                || !(PlayersField?.GetValue(source) is IDictionary players))
            {
                return false;
            }
            bool pressed = false;
            foreach (object value in players.Values)
            {
                if (!(value is PlayerData player) || player.InputData?.Map == null)
                {
                    continue;
                }
                InputActionMap map = player.InputData.Map;
                InputAction action = map.FindAction(Action);
                if (action == null)
                {
                    AddTo(map, player.InputData.Device is Keyboard || player.InputData.Device is Mouse ? KeyboardDefault : GamepadDefault);
                    continue;
                }
                MigrateOldDefault(action);
                pressed |= action.triggered;
            }
            return pressed;
        }
    }

    [HarmonyPatch(typeof(Maps), nameof(Maps.NewKeyboard))]
    public static class KeyboardMapPatch
    {
        public static void Postfix(InputActionMap __result) => BirdsEyeControl.AddTo(__result, BirdsEyeControl.KeyboardDefault);
    }

    [HarmonyPatch(typeof(Maps), nameof(Maps.NewGamepad))]
    public static class GamepadMapPatch
    {
        public static void Postfix(InputActionMap __result) => BirdsEyeControl.AddTo(__result, BirdsEyeControl.GamepadDefault);
    }

    // Adds a "Bird's-eye view" row under the vanilla rebind rows (profile Controls menu and the pause view's list).
    [HarmonyPatch(typeof(ControlRebindElement), nameof(ControlRebindElement.Setup))]
    public static class RebindMenuPatch
    {
        public static void Postfix(ControlRebindElement __instance)
        {
            GlobalLocalisation localisation = GameData.Main?.GlobalLocalisation;
            if (localisation?.Text != null && !localisation.Text.ContainsKey(BirdsEyeControl.Label))
            {
                localisation.Text[BirdsEyeControl.Label] = BirdsEyeControl.Label;
            }
            __instance.AddRebindOption(BirdsEyeControl.Label, BirdsEyeControl.Action);
        }
    }
}
