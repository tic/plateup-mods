using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using UnityEngine;

namespace FoodTruckFrenzy.Lot
{
    // Designs the match lot (roadmap decision "Lot layouts around a shared court", 2026-11-26). Every team block (truck,
    // apron behind it, ring round both) stands round an open court; customers come in at the front door in the middle of
    // the lot's front row (low z) and line up in the court:
    //  - 2 trucks: truck 0 left of the court facing +x, truck 1 right of it facing -x, both standing vertically (long
    //    side along z), hatch rows level;
    //  - 3 trucks: the same plus truck 2 across the top of the court, horizontal, facing -z (down into the court),
    //    RingGap above the side trucks (the court, LotDimensions.CourtWidth, is too narrow to hold it between them);
    //  - 4 trucks: two such left/right rows, trucks 0 and 1 at the bottom, 2 (left) and 3 (right) above, RingGap apart.
    // Lines run down the court towards the entrance (FtfLot.Derive), a lane between them. Numbers: docs/GAME_INTERNALS.md
    // "Lot layouts".
    //
    // Only the trucks and aprons are rooms in the floorplan. Everything else (rings, gaps, court) is left out, i.e.
    // NoRoom, "outside" to vanilla:
    //  - Truck: RoomType.Kitchen, enclosed. LayoutBuilder builds kitchen floor and walls (with colliders) around it, so
    //    customers can't walk in and appliances placed in it are indoors. A Door feature in the middle of its back wall
    //    opens onto the apron, and a Hatch feature in the middle of its front wall (FtfTruckSpace.HatchInside ->
    //    WindowTile) gives the vanilla hatch wall piece where milestone C puts the serving hatch.
    //  - Apron: RoomType.Garden. Not NoRoom, so MarkOutsideAppliancesForDestruction leaves what stands there alone and
    //    appliances keep working; not "inside" (LayoutHelpers.IsInside), so LayoutBuilder builds no floor and no wall
    //    from the apron side against the truck (only the truck's wall, replaced by the door), and puts the vanilla fence
    //    on the apron's outer edges. MatchLotView removes those fences on every machine so apron and ring are one space.
    //    The apron behind the truck is also what tells every machine which way the truck faces (FtfLot.Derive).
    //  - Ring: NoRoom, like the vanilla sidewalk, so vanilla's own MarkOutsideAppliancesForDestruction (night) and
    //    DestroyAppliancesAtDay (start of day) clear it. NoRoom also means RoomID 0, so vanilla PickUpAndDropAppliance
    //    refuses unsellable appliances there, as it does outside a normal restaurant.
    //  - Court: NoRoom. The FrontDoor feature sits on the lot's front edge between two NoRoom tiles: LayoutBuilder only
    //    builds features whose Tile1 is a floorplan tile, so no door is drawn, but GetFrontDoor (queue, customers
    //    leaving, CFrontDoorMarker) works as usual.
    // Keeping the outside out of the floorplan also avoids LayoutBuilder building each truck wall twice (once as the
    // truck's external wall, once as the outside tile's "internal" wall), which happens whenever a non-inside tile is
    // in the floorplan next to an inside one.
    public static class LotDesign
    {
        public static LayoutBlueprint Build(int truckCount)
        {
            int ring = LotDimensions.RingWidth;
            // A team block: along the long side ring + truck + ring, across it ring + truck + apron + ring.
            int blockLong = LotDimensions.TruckWidth + (2 * ring);
            int blockDeep = LotDimensions.TruckDepth + LotDimensions.ApronDepth + (2 * ring);
            int court = LotDimensions.CourtWidth;

            int rightMinX = LotDimensions.LotMaxX - blockDeep + 1;
            int courtMinX = rightMinX - court;
            int leftMinX = courtMinX - blockDeep;
            int courtMidX = courtMinX + (court / 2);
            // The lot's front row (the walkway with the front door) is the row under the side blocks; a side truck's line runs
            // down from its hatch row (ring + TruckWidth / 2 above the block's bottom) and stops above the front row
            // (FtfLines.ColumnLength).
            int hatchRow = ring + (LotDimensions.TruckWidth / 2);
            const int bottomOffset = 1;
            // The upper row of blocks (the top truck, or the upper pair) stands RingGap above the lower one, as the court is
            // too narrow for the top truck to stand between the side trucks with RingGap either side, and high enough for the
            // top truck's line (LineDepth places down from its window) to stay above the side trucks' hatch row.
            int upperOffset = Mathf.Max(bottomOffset + blockLong + LotDimensions.RingGap,
                bottomOffset + hatchRow + 1 + LotDimensions.LineDepth);
            int height = truckCount >= 4 ? upperOffset + blockLong
                : truckCount == 3 ? upperOffset + blockDeep
                : bottomOffset + blockLong;
            int front = Mathf.Clamp(-(height / 2), LotDimensions.MinFrontZ, LotDimensions.MaxLotZ - height + 1);
            // Sizes too big for the navmesh can't be fixed here: the lot is built anyway (players aren't on the navmesh, and
            // customers only use the court) with a warning.
            if (front < LotDimensions.MinFrontZ || front + height - 1 > LotDimensions.MaxLotZ || court < (2 * LotDimensions.SideLineColumns) + 1)
            {
                Debug.LogWarning($"[FTF] Lot design: {truckCount} trucks don't fit the navmesh, the court or the buffer with these sizes (height {height}, front {front}, court {court})");
            }

            var x = new LayoutPosition(1, 0);
            var blocks = new (TileRect Outer, LayoutPosition Forward)[truckCount];
            int bottom = front + bottomOffset;
            int upper = front + upperOffset;
            blocks[0] = (Block(leftMinX, bottom, blockDeep, blockLong), x);
            blocks[1] = (Block(rightMinX, bottom, blockDeep, blockLong), new LayoutPosition(-1, 0));
            if (truckCount == 3)
            {
                blocks[2] = (Block(courtMidX - (blockLong / 2), upper, blockLong, blockDeep), new LayoutPosition(0, -1));
            }
            else if (truckCount >= 4)
            {
                blocks[2] = (Block(leftMinX, upper, blockDeep, blockLong), x);
                blocks[3] = (Block(rightMinX, upper, blockDeep, blockLong), new LayoutPosition(-1, 0));
            }

            LayoutBlueprint bp = LayoutBlueprint.New;
            for (int i = 0; i < truckCount; i++)
            {
                Rooms(blocks[i].Outer, blocks[i].Forward, out TileRect truck, out TileRect apron);
                var truckRoom = new Room(FtfLot.TruckRoomId(i), RoomType.Kitchen);
                var apronRoom = new Room(FtfLot.ApronRoomId(i), RoomType.Garden);
                foreach (LayoutPosition p in truck.Tiles())
                {
                    bp[p] = truckRoom;
                }
                foreach (LayoutPosition p in apron.Tiles())
                {
                    bp[p] = apronRoom;
                }
                FtfTruckSpace space = FtfLot.Derive(i, truck, apron);
                bp.Features.Add(new Feature(space.DoorInside, space.DoorOutside, FeatureType.Door));
                // Milestone C's serving hatch: LayoutBuilder builds the vanilla hatch wall piece here instead of the
                // truck's front wall (Tile1 must be the truck tile, the one in the floorplan). The hatch appliance goes
                // on HatchInside; the window customer stands on WindowTile.
                bp.Features.Add(new Feature(space.HatchInside, space.WindowTile, FeatureType.Hatch));
            }

            bp.Features.Add(new Feature(
                new LayoutPosition(courtMidX, front),
                new LayoutPosition(courtMidX, front - 1),
                FeatureType.FrontDoor));
            return bp;
        }

        private static TileRect Block(int minX, int minZ, int width, int depth) => new TileRect(minX, minZ, minX + width - 1, minZ + depth - 1);

        // The truck and apron rooms of a team block facing forward (towards the court): from the front, ring, truck, apron,
        // ring; ring on both ends of the long side.
        private static void Rooms(TileRect outer, LayoutPosition forward, out TileRect truck, out TileRect apron)
        {
            int ring = LotDimensions.RingWidth;
            int d = LotDimensions.TruckDepth;
            int a = LotDimensions.ApronDepth;
            if (forward.x != 0)
            {
                int zMin = outer.MinY + ring;
                int zMax = outer.MaxY - ring;
                int frontX = forward.x > 0 ? outer.MaxX - ring : outer.MinX + ring;
                int backX = frontX - (forward.x * (d - 1));
                truck = new TileRect(Mathf.Min(frontX, backX), zMin, Mathf.Max(frontX, backX), zMax);
                int apronNear = backX - forward.x;
                int apronFar = backX - (forward.x * a);
                apron = new TileRect(Mathf.Min(apronNear, apronFar), zMin, Mathf.Max(apronNear, apronFar), zMax);
            }
            else
            {
                int xMin = outer.MinX + ring;
                int xMax = outer.MaxX - ring;
                int frontZ = forward.y > 0 ? outer.MaxY - ring : outer.MinY + ring;
                int backZ = frontZ - (forward.y * (d - 1));
                truck = new TileRect(xMin, Mathf.Min(frontZ, backZ), xMax, Mathf.Max(frontZ, backZ));
                int apronNear = backZ - forward.y;
                int apronFar = backZ - (forward.y * a);
                apron = new TileRect(xMin, Mathf.Min(apronNear, apronFar), xMax, Mathf.Max(apronNear, apronFar));
            }
        }
    }
}
