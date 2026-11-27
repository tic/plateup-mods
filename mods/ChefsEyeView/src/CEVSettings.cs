using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using KitchenLib;
using KitchenLib.Preferences;
using KitchenLib.UI.PlateUp.PreferenceMenus;
using ModCommon;
using UnityEngine;

namespace ChefsEyeView
{
    // The feature toggle. First person only ever runs on the machine that wants it, so the toggle is read as this
    // machine's own preference (like RoT's Follow Camera). There is no run lock: nothing is saved in the run.
    public static class CEVFeatures
    {
        public static readonly FeatureSet Set = new FeatureSet(Mod.MOD_GUID, "CEV");

        public static readonly Feature FirstPerson = Set.Add(
            "firstPerson", "First person", "First-person camera during service (F5 / hold R3 toggles)", defaultOn: false);

        // Parts of first person, each switchable. They only ever act while first person is live.
        public static readonly Feature TargetMarker = Set.Add(
            "targetMarker", "Target marker", "Outline on the tile Grab/Act will reach");

        public static readonly Feature Billboards = Set.Add(
            "billboards", "Readable indicators", "Order bubbles, patience bars, bells and progress bars turn to face you");

        public static readonly Feature TicketRail = Set.Add(
            "ticketRail", "Ticket rail", "Every seated group's order, patience and direction along the top of the screen");

        public static readonly Feature EdgeMarkers = Set.Add(
            "edgeMarkers", "Edge markers", "Arrows at the screen edge for urgent things out of view");

        public static bool FirstPersonOn => Set.GetPreference(FirstPerson);

        public static bool On(Feature feature) => Set.GetPreference(feature);
    }

    // Per-machine camera settings, in Options -> Mod Preferences -> "Chef's Eye View" together with the toggle.
    public static class CEVSettings
    {
        private const string FovKey = "fov";
        private const string SensitivityKey = "sensitivity";
        private const string InvertKey = "invertY";
        private const string SnapKey = "snapFacing";

        public static readonly List<float> FovValues = new List<float> { 60f, 75f, 90f };
        public static readonly List<string> FovNames = new List<string> { "60", "75", "90" };
        public static readonly List<float> SensitivityValues = new List<float> { 0.5f, 1f, 2f };
        public static readonly List<string> SensitivityNames = new List<string> { "Low", "Normal", "High" };

        private static PreferenceManager _prefs;

        public static void Load()
        {
            _prefs = new PreferenceManager(Mod.MOD_GUID + ".camera");
            _prefs.RegisterPreference(new PreferenceInt(FovKey, 1));
            _prefs.RegisterPreference(new PreferenceInt(SensitivityKey, 1));
            _prefs.RegisterPreference(new PreferenceBool(InvertKey, false));
            _prefs.RegisterPreference(new PreferenceBool(SnapKey, false));
            _prefs.Load();
            _prefs.Save();
            MainMenuPreferencesesMenu.RegisterMenu(Mod.MOD_NAME, typeof(CEVMenu));
            PauseMenuPreferencesesMenu.RegisterMenu(Mod.MOD_NAME, typeof(CEVMenu));
        }

        public static int FovIndex
        {
            get => Clamp(_prefs?.GetPreference<PreferenceInt>(FovKey)?.Value ?? 1, FovValues.Count, 1);
            set => SetInt(FovKey, value);
        }

        public static int SensitivityIndex
        {
            get => Clamp(_prefs?.GetPreference<PreferenceInt>(SensitivityKey)?.Value ?? 1, SensitivityValues.Count, 1);
            set => SetInt(SensitivityKey, value);
        }

        public static bool InvertY
        {
            get => _prefs?.GetPreference<PreferenceBool>(InvertKey)?.Value ?? false;
            set => SetBool(InvertKey, value);
        }

        // Snap the facing the host sees (and so the interaction direction) to the nearest 45 degrees.
        public static bool SnapFacing
        {
            get => _prefs?.GetPreference<PreferenceBool>(SnapKey)?.Value ?? false;
            set => SetBool(SnapKey, value);
        }

        public static float Fov => FovValues[FovIndex];

        public static float Sensitivity => SensitivityValues[SensitivityIndex];

        private static int Clamp(int value, int count, int fallback) => value < 0 || value >= count ? fallback : value;

        private static void SetInt(string key, int value)
        {
            _prefs?.GetPreference<PreferenceInt>(key)?.Set(value);
            _prefs?.Save();
        }

        private static void SetBool(string key, bool value)
        {
            _prefs?.GetPreference<PreferenceBool>(key)?.Set(value);
            _prefs?.Save();
        }
    }

    public class CEVMenu : KLMenu
    {
        public CEVMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        public override void Setup(int player_id)
        {
            AddLabel(Mod.MOD_NAME);
            AddInfo("Applies on this machine only. F5 / hold R3 switches first person on and off during service; hold Tab / RB to peek at the overhead view.");
            New<SpacerElement>();

            AddLabel(CEVFeatures.FirstPerson.Name);
            Option<bool> on = new Option<bool>(new List<bool> { false, true }, CEVFeatures.FirstPersonOn, new List<string> { "Off", "On" });
            on.OnChanged += (_, value) => CEVFeatures.Set.SetPreference(CEVFeatures.FirstPerson, value);
            AddSelect(on);

            foreach (Feature feature in CEVFeatures.Set.All)
            {
                if (feature == CEVFeatures.FirstPerson)
                {
                    continue;
                }
                AddLabel(feature.Name);
                Feature captured = feature;
                Option<bool> option = new Option<bool>(new List<bool> { false, true }, CEVFeatures.On(feature), new List<string> { "Off", "On" });
                option.OnChanged += (_, value) => CEVFeatures.Set.SetPreference(captured, value);
                AddSelect(option);
            }

            AddLabel("Field of view");
            Option<int> fov = new Option<int>(new List<int> { 0, 1, 2 }, CEVSettings.FovIndex, CEVSettings.FovNames);
            fov.OnChanged += (_, value) => CEVSettings.FovIndex = value;
            AddSelect(fov);

            AddLabel("Look sensitivity");
            Option<int> sens = new Option<int>(new List<int> { 0, 1, 2 }, CEVSettings.SensitivityIndex, CEVSettings.SensitivityNames);
            sens.OnChanged += (_, value) => CEVSettings.SensitivityIndex = value;
            AddSelect(sens);

            AddLabel("Invert look Y");
            Option<bool> invert = new Option<bool>(new List<bool> { false, true }, CEVSettings.InvertY, new List<string> { "Off", "On" });
            invert.OnChanged += (_, value) => CEVSettings.InvertY = value;
            AddSelect(invert);

            AddLabel("Snap facing to 45 degrees");
            Option<bool> snap = new Option<bool>(new List<bool> { false, true }, CEVSettings.SnapFacing, new List<string> { "Off", "On" });
            snap.OnChanged += (_, value) => CEVSettings.SnapFacing = value;
            AddSelect(snap);

            New<SpacerElement>();
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestPreviousMenu());
        }
    }
}
