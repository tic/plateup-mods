using System.Collections.Generic;
using ChefView.Eye;
using ModCommon.Hud;

namespace ChefView.Hud
{
    // Test hook (MechChef `call ChefView.Hud.HudReport.Report`): how the first-person HUD and the eye-level indicators
    // look right now on this machine. Read-only.
    public static class HudReport
    {
        public static Dictionary<string, object> Report() => new Dictionary<string, object>
        {
            // "native" (vanilla UI prefabs), "fallback" (IMGUI) or "none" (not built yet).
            ["Look"] = Overlay.Look,
            ["PatienceLook"] = PatienceHud.Look,
            ["HudVisible"] = EyeCamera.HudVisible,
            ["Cards"] = Overlay.NativeCards,
            ["Arrows"] = Overlay.NativeArrows,
            ["CardWidth"] = Overlay.NativeCardWidth,
            // The flag ARM's Order Display row stands down for.
            ["RailFlagUp"] = HudFlags.Up(HudFlags.FirstPersonRail),
            ["PatienceSummaryShown"] = HudFlags.PatienceSummaryShown,
            ["EyeLevel"] = RenderTweaks.LastEyeLevel,
            ["Indicators"] = RenderTweaks.LastIndicatorCount,
            ["Lowered"] = RenderTweaks.LastLoweredCount,
            ["Fading"] = RenderTweaks.LastFadingCount,
            ["Hidden"] = RenderTweaks.LastHiddenCount,
        };
    }
}
