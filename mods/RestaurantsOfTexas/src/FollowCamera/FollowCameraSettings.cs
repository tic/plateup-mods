using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using KitchenLib;
using KitchenLib.Preferences;
using KitchenLib.UI.PlateUp.PreferenceMenus;
using UnityEngine;

namespace RestaurantsOfTexas.FollowCamera
{
    // Per-player camera settings (this machine only, never run-locked), in Options -> Mod Preferences -> "RoT Camera".
    // Kept in their own PreferenceManager so they don't share a file with the feature toggles in RoTFeatures.Set.
    public static class FollowCameraSettings
    {
        private const string ZoomKey = "followZoom";

        // Room kept around each followed player, in tiles. The framing transposer fits the target group, so a bigger
        // radius means a wider view. "Normal" frames roughly what vanilla shows of a regular-size restaurant.
        public static readonly List<float> ZoomRadii = new List<float> { 3f, 6f, 8.5f, 11f };
        public static readonly List<string> ZoomNames = new List<string> { "Close", "Normal", "Far", "Very far" };
        public const int DefaultZoom = 1;

        private static PreferenceManager _prefs;

        public static void Load()
        {
            _prefs = new PreferenceManager(Mod.MOD_GUID + ".camera");
            _prefs.RegisterPreference(new PreferenceInt(ZoomKey, DefaultZoom));
            _prefs.Load();
            _prefs.Save();
            MainMenuPreferencesesMenu.RegisterMenu("RoT Camera", typeof(FollowCameraMenu));
            PauseMenuPreferencesesMenu.RegisterMenu("RoT Camera", typeof(FollowCameraMenu));
        }

        public static int Zoom
        {
            get
            {
                int value = _prefs?.GetPreference<PreferenceInt>(ZoomKey)?.Value ?? DefaultZoom;
                return value < 0 || value >= ZoomRadii.Count ? DefaultZoom : value;
            }
            set
            {
                _prefs?.GetPreference<PreferenceInt>(ZoomKey)?.Set(value);
                _prefs?.Save();
            }
        }

        // Read every frame by the driver, so a change applies immediately.
        public static float PlayerRadius => ZoomRadii[Zoom];
    }

    public class FollowCameraMenu : KLMenu
    {
        public FollowCameraMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        public override void Setup(int player_id)
        {
            AddLabel("RoT Camera");
            AddInfo("Applies on this machine only.");
            New<SpacerElement>();
            AddLabel("Follow zoom");
            Option<int> zoom = new Option<int>(new List<int> { 0, 1, 2, 3 }, FollowCameraSettings.Zoom, FollowCameraSettings.ZoomNames);
            zoom.OnChanged += (_, value) => FollowCameraSettings.Zoom = value;
            AddSelect(zoom);
            New<SpacerElement>();
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestPreviousMenu());
        }
    }
}
