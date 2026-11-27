namespace FoodTruckFrenzy.Lot
{
    // Every size of the match lot, in tiles. The one place to change the truck, apron, ring, lines and court (roadmap:
    // "Sizes are provisional"). The host designs the lot from these (LotDesign); clients read truck and apron sizes,
    // positions and facings back from the floorplan the host sent, and only use RingWidth and SideMargin from here (see
    // FtfLot.TryRead), so both sides must run the same FTF build.
    //
    // Layouts (user decision 2026-11-26, "Lot layouts around a shared court"): the trucks stand round an open court that
    // customers enter from the bottom (low z, the front of the screen). 2 trucks stand left and right of the court, long
    // side vertical, windows facing it; 3 add one across the top, window facing down; 4 are two such rows, one above the
    // other. See LotDesign.
    public static class LotDimensions
    {
        // The enclosed kitchen: its long side (TruckWidth) faces the court and holds the hatch in its middle (user decision
        // 2026-11-25: food trucks serve from a long side); TruckDepth runs from the hatch to the back door.
        public const int TruckWidth = 5;
        public const int TruckDepth = 3;

        // Behind the truck, as wide as the truck.
        public const int ApronDepth = 2;

        // Tiles of buffer ring around truck and apron.
        public const int RingWidth = 1;

        // Least number of lot tiles between the rings of two teams: the unwalkable buffer between teams (roadmap
        // decision). Two, because a player reaches the tile they face, diagonals included: with one gap tile, players of
        // both neighbouring trucks could reach it, drop an appliance there and hand it across. With two, the tiles each
        // team can reach from its ring never overlap.
        public const int RingGap = 2;

        // Lot tiles between the outermost rings and the lot's side edges.
        public const int SideMargin = 0;

        // A line (FtfLines): snaking columns of up to LineDepth places that never reach the lot's front row. A side truck's
        // line runs down the court from in front of its window in SideLineColumns columns stepping away from the truck (2 x 4
        // places for the lower trucks, 2 x 5 for the upper pair of a 4-truck lot); the top truck's runs down from its window
        // in LineColumns columns (15). Customers past the last place crowd on it (user 2026-11-26: "Customers can gather in a
        // blob, or straight lines off the map, whatever").
        public const int LineDepth = 5;
        public const int LineColumns = 3;
        public const int SideLineColumns = 2;

        // Tiles of court between the left and right trucks' rings (user decision 2026-11-26: "the courtyard can be as
        // little as 5 tiles wide (the tiles between walkable tiles for each truck)", to bring the camera in). 5 = each side
        // truck's line (SideLineColumns 2) plus a 1-tile lane down the middle. Narrower than RingGap + 2 x RingWidth +
        // TruckWidth (11), so the top truck of a 3-truck lot stands above the side trucks, not between them.
        public const int CourtWidth = 5;

        // Where the lot sits in the world. Customers walk on the restaurant navmesh, which LayoutView bakes over a fixed
        // box x -30..10, z -10..10 (usable tile centres x -29..9, z -9..9). The lot's right edge is at x = LotMaxX; its
        // front row (the walkway along the bottom, front door in its middle) is centred in z as far as MinFrontZ and
        // MaxLotZ allow: MinFrontZ keeps FtfLot.CustomerSpawn (front row - 2) on the navmesh.
        public const int LotMaxX = 9;
        public const int MinFrontZ = -7;
        public const int MaxLotZ = 9;

        // How far west of the lot arriving customers appear (FtfLot.CustomerSpawn), like vanilla's bounds.min.x - 10,
        // but never past MinSpawnX, which stays on the navmesh (its walkable floor ends at x -30, less the agent radius; vanilla itself spawns as far out as x -29).
        public const int SpawnDistance = 10;
        public const float MinSpawnX = -29f;
    }
}
