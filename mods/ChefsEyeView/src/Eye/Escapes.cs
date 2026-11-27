using System;
using HarmonyLib;
using KitchenLib.DevUI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChefsEyeView.Eye
{
    // Things that need the mouse without taking the game's input lock, so first person must let go of the cursor and
    // stop looking around while they are up:
    // - holding Alt (a general "free my mouse" key, e.g. for any mod window);
    // - KitchenLib's DevUI (Ctrl+Shift+T toggles a private isEnabled on its DevUIController);
    // - the Steam overlay (Shift+Tab; Facepunch's SteamFriends.OnGameOverlayActivated). The peek binding also ignores
    //   Tab while Shift is held, so opening the overlay doesn't peek (CEVControls.PeekHeld).
    //
    // The DevUI state is pushed by a postfix on DevUIController.Update, never searched for. The first version looked
    // the controller up every 2 s with AccessTools.TypeByName + FindObjectOfType: measured 240 ms per lookup in game
    // (fp-smooth), the "stutter every couple of seconds" in first person.
    public static class Escapes
    {
        private static bool _subscribed;
        private static bool _steamOverlay;
        private static bool _devUiOpen;
        private static int _devUiFrame = -10;

        public static bool AltHeld => Keyboard.current != null && (Keyboard.current.leftAltKey.isPressed || Keyboard.current.rightAltKey.isPressed);

        public static bool SteamOverlay => _steamOverlay;

        // Open as of the controller's last Update (allowing for either update order this frame or the last).
        public static bool DevUiOpen => _devUiOpen && Time.frameCount - _devUiFrame <= 2;

        public static bool Any => AltHeld || _steamOverlay || DevUiOpen;

        internal static void ReportDevUi(bool open)
        {
            _devUiOpen = open;
            _devUiFrame = Time.frameCount;
        }

        public static void Ensure()
        {
            if (_subscribed)
            {
                return;
            }
            _subscribed = true;
            try
            {
                Steamworks.SteamFriends.OnGameOverlayActivated += active => _steamOverlay = active;
            }
            catch (Exception e)
            {
                Debug.Log($"{Mod.LogPrefix} Steam overlay events unavailable ({e.Message}); Alt still frees the mouse");
            }
        }
    }

    [HarmonyPatch(typeof(DevUIController), nameof(DevUIController.Update))]
    public static class DevUiPatch
    {
        private static readonly AccessTools.FieldRef<DevUIController, bool> IsEnabledRef =
            AccessTools.FieldRefAccess<DevUIController, bool>("isEnabled");

        public static void Postfix(DevUIController __instance) => Escapes.ReportDevUi(IsEnabledRef(__instance));
    }
}
