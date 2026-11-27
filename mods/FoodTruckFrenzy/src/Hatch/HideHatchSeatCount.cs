using HarmonyLib;
using Kitchen;
using TMPro;
using UnityEngine;

namespace FoodTruckFrenzy.Hatch
{
    // The white "1" box over each serving shelf is vanilla's table set indicator (KM ManageTableIndicators,
    // TableIndicatorView): its CountText shows the set's CTableSet.ChairCount at night, here the hatch's one place. It
    // says nothing in a match (every hatch seats one) and, since the shelf moved outside, it floated in the court. On every
    // machine, while a match lot is loaded (ClientMatch), the count and the box around it are switched off; the effect
    // icons the same view draws (a hob or bin touching the window) stay.
    [HarmonyPatch(typeof(TableIndicatorView), "UpdateData")]
    public static class HideHatchSeatCount
    {
        private static readonly System.Reflection.FieldInfo CountField = AccessTools.Field(typeof(TableIndicatorView), "CountText");
        private static readonly System.Reflection.FieldInfo IconsField = AccessTools.Field(typeof(TableIndicatorView), "Icons");
        private static readonly System.Reflection.FieldInfo ExpandedField = AccessTools.Field(typeof(TableIndicatorView), "IconsExpanded");
        private static bool _logged;

        public static void Postfix(TableIndicatorView __instance)
        {
            if (!Identity.ClientMatch.Active || !(CountField?.GetValue(__instance) is TextMeshPro count) || count == null)
            {
                return;
            }
            // The count and its box: the count's parent and everything under it that isn't an effect icon set.
            Transform box = count.transform.parent != null && count.transform.parent != __instance.transform ? count.transform.parent : count.transform;
            Transform icons = (IconsField?.GetValue(__instance) as Component)?.transform;
            Transform expanded = (ExpandedField?.GetValue(__instance) as Component)?.transform;
            int hidden = 0;
            foreach (Renderer r in box.GetComponentsInChildren<Renderer>(true))
            {
                if ((icons != null && r.transform.IsChildOf(icons)) || (expanded != null && r.transform.IsChildOf(expanded)))
                {
                    continue;
                }
                if (r.enabled)
                {
                    r.enabled = false;
                    hidden++;
                }
            }
            if (!_logged && hidden > 0)
            {
                _logged = true;
                Debug.Log($"[FTF] Table seat count hidden in a match: '{box.name}' ({hidden} renderers) under '{__instance.name}'");
            }
        }
    }
}
