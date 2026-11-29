using System.Collections.Generic;
using ModCommon;

namespace ChefsEyeView
{
    // CEV's settings, declared in settings.json: the feature toggles ("features" group, prefs "tic.chefseyeview") and
    // the camera settings ("camera" group, prefs "tic.chefseyeview.camera"). Both sit on one page in Options -> Mod
    // Preferences -> "Chef's Eye View", which ModSettings builds. Everything here is per machine: there is no run lock,
    // nothing is saved in the run.
    public static class CEVSettings
    {
        public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "CEV");

        // What each choice value means. The labels live in settings.json.
        public static readonly List<float> FovValues = new List<float> { 60f, 75f, 90f };
        public static readonly List<float> SensitivityValues = new List<float> { 0.5f, 1f, 2f };

        private static readonly ChoiceSetting FovChoice = All.Choice("camera.fov");
        private static readonly ChoiceSetting SensitivityChoice = All.Choice("camera.sensitivity");
        private static readonly BoolSetting InvertYSetting = All.Bool("camera.invertY");
        private static readonly BoolSetting SnapFacingSetting = All.Bool("camera.snapFacing");

        public static bool InvertY => InvertYSetting.Value;

        // Snap the facing the host sees (and so the interaction direction) to the nearest 45 degrees.
        public static bool SnapFacing
        {
            get => SnapFacingSetting.Value;
            set => SnapFacingSetting.Set(value);
        }

        public static float Fov => FovValues[FovChoice.Value];

        public static float Sensitivity => SensitivityValues[SensitivityChoice.Value];
    }

    // The feature toggles. First person only ever runs on the machine that wants it, so each toggle is read as this
    // machine's own preference (like RoT's Follow Camera).
    public static class CEVFeatures
    {
        public static readonly FeatureSet Set = CEVSettings.All.Features;

        public static readonly Feature FirstPerson = Set.Get("firstPerson");

        // Parts of first person, each switchable. They only ever act while first person is live.
        public static readonly Feature TargetMarker = Set.Get("targetMarker");

        public static readonly Feature Billboards = Set.Get("billboards");

        public static readonly Feature TicketRail = Set.Get("ticketRail");

        public static readonly Feature EdgeMarkers = Set.Get("edgeMarkers");

        public static bool FirstPersonOn => Set.GetPreference(FirstPerson);

        public static bool On(Feature feature) => Set.GetPreference(feature);
    }
}
