using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // Client side of the loading-bay exit (milestone M1, docs/RESEARCH.md 1b). Runs on every machine right after a layout
    // view is first built:
    //  - it logs the layout's door features ("[FTF] HQ doors") and the loading-bay exit search ("[FTF] Exit search");
    //  - if the floor plan contains the parking lot (added by the host's AddParkingLot, so only when the HOST runs FTF),
    //    it builds the lot's look (ParkingLotView), which also removes the HQ wall pieces between the loading bay and
    //    the lot. The open state is derived from the floor plan the host sends, so every client follows the host with
    //    no extra sync;
    //  - in the HQ it attaches a ShutterProbe, which finds the roll-up shutter (scenery that is not part of the layout
    //    walls and spawns after the layout), hides it when the lot is open, and logs what stands on the loading bay's
    //    exterior walls.
    //
    // The arched glass door between the loading bay and the workshop (FeatureType.GarageDoor) is NOT touched.
    [HarmonyPatch(typeof(LayoutView), "UpdateData")]
    public static class GarageDoorPatch
    {
        public static void Prefix(LayoutView __instance, out bool __state)
        {
            __state = __instance.IsInitialised;
        }

        public static void Postfix(LayoutView __instance, LayoutView.InitialViewData view_data, bool __state)
        {
            // Only the first UpdateData builds the geometry.
            if (__state || !__instance.IsInitialised || __instance.Builder == null || view_data.Floorplan == null)
            {
                return;
            }
            LayoutBlueprint blueprint = view_data.Floorplan;
            bool isHq = false;
            List<string> lines = new List<string>();
            foreach (Feature feature in blueprint.Features)
            {
                if (!feature.Type.IsDoor())
                {
                    continue;
                }
                lines.Add($"{feature.Type} ({feature.Tile1.x},{feature.Tile1.y}) {blueprint[feature.Tile1].Type}"
                    + $" -> ({feature.Tile2.x},{feature.Tile2.y}) {blueprint[feature.Tile2].Type}");
                isHq |= feature.Type == FeatureType.GarageDoor;
            }
            if (!isHq)
            {
                return;
            }
            Debug.Log("[FTF] HQ doors:\n" + string.Join("\n", lines));

            bool hasPlan = ParkingLotLayout.TryReadPlan(blueprint, out ParkingLotLayout.Plan plan, out string describe);
            Debug.Log("[FTF] Exit search (client):\n  " + describe);
            Transform lotRoot = null;
            if (hasPlan)
            {
                lotRoot = ParkingLotView.Build(__instance.Builder, blueprint, plan, __instance.transform);
            }
            else
            {
                Debug.Log("[FTF] No parking lot in the received HQ floor plan (host without FTF, or the host could not fit it):"
                    + " shutter left closed");
            }
            ShutterProbe probe = __instance.gameObject.AddComponent<ShutterProbe>();
            probe.Init(blueprint, hasPlan, plan, lotRoot);
        }
    }
}
