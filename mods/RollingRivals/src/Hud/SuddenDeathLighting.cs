using Kitchen;
using UnityEngine;

namespace RollingRivals.Hud
{
    // User request 2026-12-03: "Sudden death should start during night time, with the scene being dark." Vanilla darkens
    // the scene over a service day through the global shader float _NightFade, which only KM TimeDisplayView.UpdateData
    // writes (on every machine, from its view data): SmoothStep(0.4, 0.9, STime.TimeOfDay) by day, 0 at night (prep is
    // lit), 0 if the AccessibilityEnableNightFade preference is off or the setting is AlwaysLight. Sudden death stops the
    // clock (STime.ForcePause) at TimeOfDay 0, so its day stayed fully lit. Here every machine, from the HUD payload,
    // holds _NightFade at 1 (full dusk; NightSwitch objects switch to their night look above 0.8) for the whole
    // sudden-death service and its results; the clock, arrivals and STime are untouched. TimeDisplayView writes the
    // value only when its data changes, so the per-frame write wins; the next scene (HQ) gets vanilla's value again.
    // Not covered: SWeatherDarkness (host ManageDarknessWeather, TimeOfDay > 0.75) stays off.
    public static class SuddenDeathLighting
    {
        private static readonly int NightFade = Shader.PropertyToID("_NightFade");

        // True while this machine holds the sudden-death darkness (test hook RrHudClient.Report).
        public static bool Active { get; private set; }

        public static float CurrentFade => Shader.GetGlobalFloat(NightFade);

        // Every frame (RrHudView.Update).
        public static void Tick()
        {
            HudState s = RrHudClient.State;
            bool want = s != null && s.InMatch && s.SuddenDeath && (s.Phase == 'V' || s.Phase == 'R') && FadeAllowed();
            if (want && Shader.GetGlobalFloat(NightFade) != 1f)
            {
                Shader.SetGlobalFloat(NightFade, 1f);
            }
            if (want != Active)
            {
                Active = want;
                Debug.Log($"[RR] Sudden death: night lighting {(want ? "on (_NightFade 1)" : "off")}");
            }
        }

        private static bool FadeAllowed()
        {
            try
            {
                return Preferences.Get<bool>(Pref.AccessibilityEnableNightFade);
            }
            catch (System.Exception)
            {
                return true;
            }
        }
    }
}
