using System.Collections.Generic;

namespace AdvancedRestaurantMechanics.OrderDisplay
{
    // Test hook (MechChef `call AdvancedRestaurantMechanics.OrderDisplay.OrderDisplayHudReport.Report`): the Order
    // Display HUD row on this machine. Read-only.
    public static class OrderDisplayHudReport
    {
        public static Dictionary<string, object> Report() => new Dictionary<string, object>
        {
            // "native" (vanilla UI prefabs), "fallback" (IMGUI) or "none" (not built yet).
            ["Look"] = OrderDisplayHudView.Look,
            ["RowShown"] = OrderDisplayHudView.RowShown,
            // True while Chef View's first-person ticket rail is up and the row stands down for it.
            ["StoodDownForChefView"] = OrderDisplayHudView.StoodDownForChefView,
            ["Slots"] = OrderDisplayHudView.SlotsShown,
        };
    }
}
