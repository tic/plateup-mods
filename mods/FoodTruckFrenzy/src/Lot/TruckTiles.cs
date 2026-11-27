using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lot
{
    // Which tiles of a truck's area are taken, and where a delivered thing (parcel, letter, kit appliance) may go. Shared by
    // MoveLettersIntoTrucks, the starting kits and the truck shops (src/Economy/).
    //
    // Occupancy comes from positions, not TileManager: moving a letter by setting its CPosition does not update TileManager,
    // so trusting it let two letters land on one tile (the second could never be opened: the interaction picks the
    // appliance the first one became). Counts per tile, so a tile holding two things is visible.
    public static class TruckTiles
    {
        private static World _world;
        private static EntityQuery _standing;
        private static EntityQuery _standingNoLetters;

        // Everything that takes a tile: appliances (letters included) and appliances still waiting to be created. With
        // ignoreLetters, letters (parcels and blueprint letters) don't count: in a match vanilla's parcels and forbidden letters
        // are dropped as they appear (DropVanillaParcels) and any other letter on a taken tile is moved (MoveLettersIntoTrucks),
        // so the starting kits are placed as if no letter were there.
        public static Dictionary<LayoutPosition, int> Occupancy(EntityManager em, bool ignoreLetters = false)
        {
            if (_world != em.World)
            {
                _world = em.World;
                _standing = em.CreateEntityQuery(new EntityQueryDesc
                {
                    All = new ComponentType[] { typeof(CPosition) },
                    Any = new ComponentType[] { typeof(CAppliance), typeof(CLetter), typeof(CCreateAppliance) },
                    None = new ComponentType[] { typeof(CHeldBy), typeof(CHeldAppliance) },
                });
                _standingNoLetters = em.CreateEntityQuery(new EntityQueryDesc
                {
                    All = new ComponentType[] { typeof(CPosition) },
                    Any = new ComponentType[] { typeof(CAppliance), typeof(CCreateAppliance) },
                    None = new ComponentType[] { typeof(CHeldBy), typeof(CHeldAppliance), typeof(CLetter) },
                });
            }
            var occupied = new Dictionary<LayoutPosition, int>();
            using NativeArray<CPosition> standing = (ignoreLetters ? _standingNoLetters : _standing).ToComponentDataArray<CPosition>(Allocator.Temp);
            foreach (CPosition p in standing)
            {
                Occupy(occupied, Tile(p.Position), 1);
            }
            return occupied;
        }

        public static bool IsOccupied(Dictionary<LayoutPosition, int> occupied, LayoutPosition p) => occupied.TryGetValue(p, out int n) && n > 0;

        public static void Occupy(Dictionary<LayoutPosition, int> occupied, LayoutPosition p, int by)
        {
            occupied.TryGetValue(p, out int n);
            occupied[p] = n + by;
        }

        public static LayoutPosition Tile(Vector3 p) => new LayoutPosition(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z));

        // A player can reach the tile: an orthogonal neighbour in the same room and the same team area is free. (Players
        // reach diagonally too in principle, but in game a parcel with no free orthogonal side could not be opened.)
        public static bool HasFreeSide(TileManager tiles, FtfTruckSpace truck, LayoutPosition p, Dictionary<LayoutPosition, int> occupied)
        {
            int room = tiles.GetRoom(FtfTruckSpace.World(p));
            foreach (LayoutPosition n in new[] { new LayoutPosition(p.x + 1, p.y), new LayoutPosition(p.x - 1, p.y), new LayoutPosition(p.x, p.y + 1), new LayoutPosition(p.x, p.y - 1) })
            {
                if (truck.Outer.Contains(n) && !IsOccupied(occupied, n) && tiles.GetRoom(FtfTruckSpace.World(n)) == room)
                {
                    return true;
                }
            }
            return false;
        }

        // The tiles of a rectangle of the truck's area in the order a truck facing the front of the screen lists them
        // (TileRect.Tiles: front row first, left to right), or back row first, whichever way the truck faces.
        public static List<LayoutPosition> InFrameOrder(FtfTruckSpace truck, TileRect rect, bool backFirst = false)
        {
            var tiles = new List<LayoutPosition>(rect.Tiles());
            tiles.Sort((a, b) => ByRow(truck, a, b, backFirst));
            return tiles;
        }

        // Row by row in the truck's frame (front rows first, or back rows first), then along the long side.
        private static int ByRow(FtfTruckSpace truck, LayoutPosition a, LayoutPosition b, bool backFirst)
        {
            Vector2Int la = truck.LocalOf(a);
            Vector2Int lb = truck.LocalOf(b);
            return la.y != lb.y ? (backFirst ? lb.y.CompareTo(la.y) : la.y.CompareTo(lb.y)) : la.x.CompareTo(lb.x);
        }

        // A free tile of the truck's area for a delivered letter, in a fixed order: apron, then the truck from the back row
        // forward, then the ring except its front row (the window tile, where the window customer stands, and the tiles
        // beside it). Reserved tiles (MoveLettersIntoTrucks.Reserved) are skipped, and every tile used has a free
        // orthogonal neighbour in its room, so letters placed together can't wedge each other.
        public static LayoutPosition? FreeTile(TileManager tiles, FtfTruckSpace truck, Dictionary<LayoutPosition, int> occupied)
        {
            HashSet<LayoutPosition> avoid = MoveLettersIntoTrucks.Reserved(truck);
            // In the truck's own frame (FtfTruckSpace.LocalOf: x = u along the long side, y = v from the hatch row back).
            List<LayoutPosition> order = InFrameOrder(truck, truck.Apron);
            var inside = new List<LayoutPosition>(truck.Truck.Tiles());
            inside.Sort((a, b) => ByRow(truck, a, b, backFirst: true));
            order.AddRange(inside);
            foreach (LayoutPosition p in InFrameOrder(truck, truck.Outer))
            {
                if (truck.AreaAt(p) == FtfArea.Ring && truck.LocalOf(p).y >= 0)
                {
                    order.Add(p);
                }
            }
            foreach (LayoutPosition p in order)
            {
                if (!avoid.Contains(p) && !IsOccupied(occupied, p) && HasFreeSide(tiles, truck, p, occupied))
                {
                    return p;
                }
            }
            return null;
        }
    }
}
