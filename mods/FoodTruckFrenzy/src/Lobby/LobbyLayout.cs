using System.Collections.Generic;
using FoodTruckFrenzy.Lot;
using Kitchen.Layouts;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // Where milestone G's lobby stands in the HQ parking lot. Pure: computed from the lot plan alone, so the host (which
    // creates the entities) and every client (which draws the parked trucks from the floorplan it received) agree.
    //
    // Lot space (ParkingLotLayout.Plan): depth d counts rows out from the HQ wall, lateral a runs along it from a0 (the
    // lot's first column). On the vanilla HQ the lot runs along the west wall, d = 0 is x -12, a0 is z -8.
    //   d 0       entry aisle (the opening into the loading bay is at d 0)
    //   d 1, 2    recipe table: one dish pedestal per recipe card, from the column after the opening to a0 + 15
    //   d 3       aisle
    //   d 4, 5    four 3-wide start zones, truck k at a0 + 4k .. a0 + 4k + 2, one empty column between them
    //   d 6       truck k's recipe pedestal (first column of its zone) and paint station (last column)
    //   d 7..11   parked truck k, 5 long and 3 wide, windshield toward its zone
    // Signs (settings, status) in the 1-tile lanes between zones 0 and 1 and zones 1 and 2, row 4. 12 deep and 16 wide:
    // AddParkingLot never builds a shallower lot.
    public sealed class LobbyLayout
    {
        public const int ParkedTrucks = 4;
        public const int Depth = 12;
        public const int Width = 16;
        public const int TruckLength = 5;
        public const int TruckWidth = 3;

        private const int TableFirstRow = 1;
        private const int TableRows = 2;
        private const int ZoneRow = 4;
        private const int ZoneDepth = 2;
        private const int PedestalRow = 6;
        private const int TruckRow = 7;

        private const int LastTableColumn = 15;

        public ParkingLotLayout.Plan Plan;
        public readonly Bounds[] Zones = new Bounds[ParkedTrucks];
        public readonly LayoutPosition[] Pedestals = new LayoutPosition[ParkedTrucks];
        public readonly LayoutPosition[] PaintStations = new LayoutPosition[ParkedTrucks];
        // World centre (y 0) of each parked truck's 5 x 3 footprint.
        public readonly Vector3[] TruckCentres = new Vector3[ParkedTrucks];
        // Table pedestals, the first row filled first.
        public readonly List<LayoutPosition> TableSlots = new List<LayoutPosition>();
        public LayoutPosition SettingsSign;
        public LayoutPosition StatusSign;
        // Turns a parked truck's local frame (length along +x, windshield end at +x, hatch side at -z) into the lot: the
        // windshield points back toward the HQ wall, i.e. at the truck's zone.
        public Quaternion TruckRotation;

        public static bool TryCreate(LayoutBlueprint bp, ParkingLotLayout.Plan plan, out LobbyLayout layout, out string why)
        {
            layout = null;
            int width = plan.Left + plan.RightExtent + 1;
            if (plan.Depth < Depth || width < Width)
            {
                why = $"the lot is {width}x{plan.Depth}, the lobby needs {Width}x{Depth}";
                return false;
            }
            int a0 = -plan.Left;
            var l = new LobbyLayout { Plan = plan };
            var used = new List<LayoutPosition>();
            for (int k = 0; k < ParkedTrucks; k++)
            {
                int aMin = a0 + (4 * k);
                int aMax = aMin + TruckWidth - 1;
                l.Zones[k] = WorldBox(plan, aMin, ZoneRow, aMax, ZoneRow + ZoneDepth - 1);
                l.Pedestals[k] = plan.Tile(aMin, PedestalRow);
                l.PaintStations[k] = plan.Tile(aMax, PedestalRow);
                Bounds truck = WorldBox(plan, aMin, TruckRow, aMax, TruckRow + TruckLength - 1);
                l.TruckCentres[k] = new Vector3(truck.center.x, 0f, truck.center.z);
                for (int a = aMin; a <= aMax; a++)
                {
                    for (int d = ZoneRow; d < TruckRow + TruckLength; d++)
                    {
                        used.Add(plan.Tile(a, d));
                    }
                }
            }
            int first = Mathf.Max(a0 + 4, plan.GapTo + 1);
            for (int r = 0; r < TableRows; r++)
            {
                for (int a = first; a <= a0 + LastTableColumn; a++)
                {
                    l.TableSlots.Add(plan.Tile(a, TableFirstRow + r));
                }
            }
            used.AddRange(l.TableSlots);
            // In the 1-tile lanes between the first three zones, beside where the players stand.
            l.SettingsSign = plan.Tile(a0 + 3, ZoneRow);
            l.StatusSign = plan.Tile(a0 + 7, ZoneRow);
            used.Add(l.SettingsSign);
            used.Add(l.StatusSign);
            foreach (LayoutPosition p in used)
            {
                if (!ParkingLotLayout.IsLot(bp[p]))
                {
                    why = $"tile ({p.x},{p.y}) is not part of the lot";
                    return false;
                }
            }
            l.TruckRotation = Quaternion.FromToRotation(Vector3.right, new Vector3(-plan.Forward.x, 0f, -plan.Forward.y));
            layout = l;
            why = "";
            return true;
        }

        // World bounds (tile edges, 10 high like vanilla's start pad) of the lot-space rectangle a1..a2 x d1..d2.
        private static Bounds WorldBox(ParkingLotLayout.Plan plan, int a1, int d1, int a2, int d2)
        {
            LayoutPosition p = plan.Tile(a1, d1);
            LayoutPosition q = plan.Tile(a2, d2);
            float minX = Mathf.Min(p.x, q.x) - 0.5f;
            float maxX = Mathf.Max(p.x, q.x) + 0.5f;
            float minZ = Mathf.Min(p.y, q.y) - 0.5f;
            float maxZ = Mathf.Max(p.y, q.y) + 0.5f;
            return new Bounds(new Vector3((minX + maxX) / 2f, 0f, (minZ + maxZ) / 2f), new Vector3(maxX - minX, 10f, maxZ - minZ));
        }

        public static Vector3 World(LayoutPosition p) => new Vector3(p.x, 0f, p.y);
    }
}
