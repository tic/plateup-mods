using System.Collections.Generic;
using ModCommon;

namespace XLRestaurants.FollowCamera
{
    // Per-player camera settings (this machine only, never run-locked), declared in settings.json as the "camera" group
    // (prefs "tic.xlrestaurants.camera", kept apart from the feature toggles) and shown on the "XLR Camera" page.
    public static class FollowCameraSettings
    {
        // Room kept around each followed player, in tiles. The framing transposer fits the target group, so a bigger
        // radius means a wider view. "Normal" frames roughly what vanilla shows of a regular-size restaurant. The index
        // is the choice value in settings.json (Close, Normal, Far, Very far).
        public static readonly List<float> ZoomRadii = new List<float> { 3f, 6f, 8.5f, 11f };

        private static readonly ChoiceSetting ZoomChoice = XLRFeatures.All.Choice("camera.followZoom");
        private static readonly BoolSetting PatienceHudSetting = XLRFeatures.All.Bool("camera.patienceHud");

        // The patience summary on the left of the screen while the camera follows this machine's players.
        public static bool PatienceHud => PatienceHudSetting.Value;

        public static int Zoom => ZoomChoice.Value;

        // Read every frame by the driver, so a change applies immediately.
        public static float PlayerRadius => ZoomRadii[Zoom];
    }
}
