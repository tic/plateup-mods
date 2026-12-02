using System.Collections.Generic;
using System.Text;
using Kitchen;
using Kitchen.Layouts;
using RollingRivals.Match;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lot
{
    // Which of a team's three nested areas a tile is in.
    public enum RrArea
    {
        None,
        Truck,
        Apron,
        Ring,
    }

    // An inclusive rectangle of layout tiles (x, y = world x, z).
    public struct TileRect
    {
        public int MinX;
        public int MinY;
        public int MaxX;
        public int MaxY;

        public TileRect(int minX, int minY, int maxX, int maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public int Width => MaxX - MinX + 1;
        public int Depth => MaxY - MinY + 1;

        public bool Contains(LayoutPosition p) => p.x >= MinX && p.x <= MaxX && p.y >= MinY && p.y <= MaxY;

        public TileRect Expand(int by) => new TileRect(MinX - by, MinY - by, MaxX + by, MaxY + by);

        public TileRect Union(TileRect o) => new TileRect(
            Mathf.Min(MinX, o.MinX), Mathf.Min(MinY, o.MinY), Mathf.Max(MaxX, o.MaxX), Mathf.Max(MaxY, o.MaxY));

        public IEnumerable<LayoutPosition> Tiles()
        {
            for (int y = MinY; y <= MaxY; y++)
            {
                for (int x = MinX; x <= MaxX; x++)
                {
                    yield return new LayoutPosition(x, y);
                }
            }
        }

        public override string ToString() => $"x {MinX}..{MaxX}, z {MinY}..{MaxY}";
    }

    // One team's space: the truck (kitchen), the apron behind it, the buffer ring around both, and the fixed points later
    // milestones use. Everything is in layout tiles; World() turns a tile into a world position.
    //
    // A truck may face any of the four directions (LotDesign). Every point is defined in the truck's own frame and turned
    // into a tile by Local(u, v): u runs along the long side (towards Right, 0 = the hatch column), v runs from the hatch
    // row back (0 hatch row, 1 the stand row, TruckDepth - 1 the back row, TruckDepth.. the apron, -1 the front ring
    // row with the window tile). Forward points from the truck to the customers; Right = Forward turned a quarter to the
    // left seen from above ((-Forward.y, Forward.x)), so a truck facing -z (the front of the screen) has Right = +x.
    public sealed class RrTruckSpace
    {
        public int Index;
        public TileRect Truck;
        public TileRect Apron;
        // Truck + apron + ring: the whole area the crew may stand in.
        public TileRect Outer;

        // The facing (one tile step out of the hatch, towards the court) and the long side's direction.
        public LayoutPosition Forward;
        public LayoutPosition Right;
        // The long side's tiles relative to the hatch column (-2..2 for a 5-wide truck).
        public int MinU;
        public int MaxU;

        public LayoutPosition Local(int u, int v) =>
            new LayoutPosition(HatchInside.x + (u * Right.x) - (v * Forward.x), HatchInside.y + (u * Right.y) - (v * Forward.y));

        // The inverse of Local: (u, v) of a tile.
        public Vector2Int LocalOf(LayoutPosition p)
        {
            int dx = p.x - HatchInside.x;
            int dy = p.y - HatchInside.y;
            return new Vector2Int((dx * Right.x) + (dy * Right.y), -((dx * Forward.x) + (dy * Forward.y)));
        }

        public Vector3 ForwardWorld => new Vector3(Forward.x, 0f, Forward.y);
        public Vector3 RightWorld => new Vector3(Right.x, 0f, Right.y);

        // Hatch (milestone C): the middle tile of the truck's front wall row, the wall edge in front of it, and the ring
        // tile beyond that edge, where the window customer stands. Facing points out of the truck, at the customers.
        public LayoutPosition HatchInside;
        public LayoutPosition WindowTile;
        public Vector3 HatchFacing;
        // The truck tile behind the hatch, where the crew stands to serve facing it. Kept clear of parcels.
        public LayoutPosition HatchStand;

        // The truck's back door to the apron: truck tile and apron tile either side of it.
        public LayoutPosition DoorInside;
        public LayoutPosition DoorOutside;

        // Milestone D: the first customer-area tile of this truck's line (in front of the window tile) and the step from
        // one place in the line to the next.
        public LayoutPosition LineStart;
        public LayoutPosition LineStep;
        // The direction from one column of the line to the next, and the columns' offsets in that direction, in the
        // order they fill (LotDimensions.LineColumns of them).
        public LayoutPosition LineSide;
        public int[] LineColumnOffsets;

        // Where the crew spawns and is put back to: the truck tile beside the hatch stand.
        public LayoutPosition Spawn;
        // Milestone F: the kitchen's middle row (hatch stand and spawn included), the crew's aisle, kept free of the kit so
        // every kit appliance has a free orthogonal side. In game a kit appliance reachable only diagonally could not be
        // used: the interaction picks the nearest interactive to the point the player faces, and a diagonal aim is as near
        // to the two orthogonal neighbours as to the corner (20261126-040722).
        public LayoutPosition[] AisleTiles;

        // Milestone F, the truck's shop on its apron: the tiles its night's blueprint letters are delivered to, its reroll
        // trigger, and the free tiles a player stands on (ShopStand on the apron's front row, BackStand on its back row).
        // v0.2: five letters, two on the apron's front row and three on the ring (letters only exist at night, when the
        // ring is free, and are cleared at the start of the day). Each letter has a free orthogonal neighbour in its own
        // room (the apron door tile, ShopStand, or a free ring tile). v0.2.1: the reroll trigger stands on the ring behind
        // the truck, on its back corner left of the letters (not a letter slot, reachable from the ring's side column), so
        // it takes no apron tile.
        public LayoutPosition[] ShopTiles;
        public LayoutPosition RerollTile;
        public LayoutPosition ShopStand;
        public LayoutPosition BackStand;
        // v0.2: every truck starts with a Blueprint Cabinet and a Research Desk on its apron's back row.
        public LayoutPosition CabinetTile;
        public LayoutPosition DeskTile;

        // Milestone F, the unpacked starting kit (StartingKits): the four standard appliances on fixed tiles, then the
        // tiles for the dish's own appliances in order (the kitchen's four corners, then three apron tiles). Every one has a
        // free orthogonal side by day (the aisle, the back stand, the ring; the last apron tile only once the night's letters are
        // gone). KitTiles lists all of them, the four standard tiles first.
        public LayoutPosition DispenserTile;
        public LayoutPosition CounterTile;
        public LayoutPosition HobTile;
        public LayoutPosition BinTile;
        public LayoutPosition[] KitTiles;

        public Vector3 HatchWallMidpoint => (World(HatchInside) + World(WindowTile)) / 2f;

        public IEnumerable<LayoutPosition> RingTiles()
        {
            foreach (LayoutPosition p in Outer.Tiles())
            {
                if (!Truck.Contains(p) && !Apron.Contains(p))
                {
                    yield return p;
                }
            }
        }

        public RrArea AreaAt(LayoutPosition p)
        {
            if (Truck.Contains(p))
            {
                return RrArea.Truck;
            }
            if (Apron.Contains(p))
            {
                return RrArea.Apron;
            }
            return Outer.Contains(p) ? RrArea.Ring : RrArea.None;
        }

        public static Vector3 World(LayoutPosition p) => new Vector3(p.x, 0f, p.y);
    }

    // The match lot's geometry: the trucks round the court customers line up in (LotDesign). The host designs it
    // (LotDesign) and every machine reads it back from the floorplan (TryRead), so clients never use their own config.
    public sealed class RrLot
    {
        // Fixed room IDs that mark the lot in a floorplan ("FTT0".."FTT3" for trucks, "FTA0".. for aprons as ASCII).
        public const int TruckRoomIdBase = 0x46545430;
        public const int ApronRoomIdBase = 0x46544130;
        public const int MaxTrucks = 4;

        public static int TruckRoomId(int index) => TruckRoomIdBase + index;
        public static int ApronRoomId(int index) => ApronRoomIdBase + index;

        public List<RrTruckSpace> Trucks = new List<RrTruckSpace>();
        // The whole lot: customer area, rings, trucks and the gaps between them.
        public TileRect Bounds;
        // The court customers line up in: between the left and right trucks' blocks, the lot's whole height (the top truck's
        // block, if any, stands in it).
        public TileRect CustomerArea;
        // Vanilla's front door marker (CFrontDoorMarker): the customer-area tile at the middle of the lot's front edge.
        public LayoutPosition FrontDoor;

        public int TruckCount => Trucks.Count;

        // Where arriving customers appear: on the street in front of the lot, west of it like vanilla's spawn
        // (CreateCustomerGroup.NewCustomer: bounds.min.x - 10) and at least a tile and a half past the left edge of what the
        // match camera shows on the widest screen planned for (MatchCamera.ScreenRect), but never past MinSpawnX, which stays on the restaurant navmesh.
        public Vector3 CustomerSpawn
        {
            get
            {
                MatchCamera.ScreenRect(this, MatchCamera.PlanningAspect(), out float visibleMinX, out _, out _, out _);
                float x = Mathf.Min(Bounds.MinX - LotDimensions.SpawnDistance, visibleMinX - 1.5f);
                return new Vector3(Mathf.Max(LotDimensions.MinSpawnX, x), 0f, FrontDoor.y - 2);
            }
        }

        // Reverse lookup: which truck's area a world position is in, and which part of it. -1 and None outside every team.
        public int Locate(Vector3 world, out RrArea area)
        {
            var tile = new LayoutPosition(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z));
            foreach (RrTruckSpace truck in Trucks)
            {
                area = truck.AreaAt(tile);
                if (area != RrArea.None)
                {
                    return truck.Index;
                }
            }
            area = RrArea.None;
            return -1;
        }

        public RrTruckSpace Truck(int index) => index >= 0 && index < Trucks.Count ? Trucks[index] : null;

        // Fills in every derived point of a truck from its truck and apron rectangles. Shared by the design and the read
        // so both always agree. The facing comes from where the apron is: behind the truck.
        public static RrTruckSpace Derive(int index, TileRect truck, TileRect apron)
        {
            float dx = (truck.MinX + truck.MaxX - apron.MinX - apron.MaxX) / 2f;
            float dz = (truck.MinY + truck.MaxY - apron.MinY - apron.MaxY) / 2f;
            LayoutPosition forward = Mathf.Abs(dx) > Mathf.Abs(dz)
                ? new LayoutPosition(dx > 0f ? 1 : -1, 0)
                : new LayoutPosition(0, dz > 0f ? 1 : -1);
            var right = new LayoutPosition(-forward.y, forward.x);
            // Along Forward the truck is TruckDepth deep, along Right it is the long side.
            bool alongX = forward.x != 0;
            int depth = alongX ? truck.Width : truck.Depth;
            int length = alongX ? truck.Depth : truck.Width;
            int apronDepth = alongX ? apron.Width : apron.Depth;
            // The hatch is in the middle of the long front side; the back door is straight behind it in the middle of
            // the back wall, so the middle column is the truck's walkway. The crew spawns beside the hatch stand.
            int frontX = forward.x > 0 ? truck.MaxX : forward.x < 0 ? truck.MinX : truck.MinX + (truck.Width / 2);
            int frontZ = forward.y > 0 ? truck.MaxY : forward.y < 0 ? truck.MinY : truck.MinY + (truck.Depth / 2);
            int standV = Mathf.Min(1, depth - 1);
            var space = new RrTruckSpace
            {
                Index = index,
                Truck = truck,
                Apron = apron,
                Outer = truck.Union(apron).Expand(LotDimensions.RingWidth),
                Forward = forward,
                Right = right,
                HatchInside = new LayoutPosition(frontX, frontZ),
                HatchFacing = new Vector3(forward.x, 0f, forward.y),
                LineStep = forward,
            };
            // u spans the long side; for an even length the extra tile is on the -Right side, as before.
            int sum = (right.x + right.y) > 0 ? 0 : 1;
            space.MinU = -(length / 2) + ((length % 2 == 0) ? sum : 0);
            space.MaxU = space.MinU + length - 1;
            space.WindowTile = space.Local(0, -1);
            space.HatchStand = space.Local(0, standV);
            space.DoorInside = space.Local(0, depth - 1);
            space.DoorOutside = space.Local(0, depth);
            space.Spawn = space.Local(length > 1 ? -1 : 0, standV);
            space.LineStart = space.Local(0, -1 - LotDimensions.RingWidth);
            // The line: a truck standing along z (left or right of the court) lines its customers up down the court towards
            // the entrance (-z) in front of its window, then back up the next column out from the truck, so customers past
            // the last place crowd at the top of that column, beside the window, away from the entrance; a truck facing
            // along z (the top truck) lines them up out of its window, the middle column first, then either side.
            if (alongX)
            {
                space.LineStep = new LayoutPosition(0, -1);
                space.LineSide = forward;
                space.LineColumnOffsets = new int[LotDimensions.SideLineColumns];
                for (int c = 0; c < space.LineColumnOffsets.Length; c++)
                {
                    space.LineColumnOffsets[c] = c;
                }
            }
            else
            {
                space.LineSide = right;
                space.LineColumnOffsets = new int[LotDimensions.LineColumns];
                for (int c = 0; c < space.LineColumnOffsets.Length; c++)
                {
                    // 0, 1, -1, 2, -2, ...
                    space.LineColumnOffsets[c] = ((c + 1) / 2) * (c % 2 == 1 ? 1 : -1);
                }
            }
            DeriveEconomy(space, standV, depth, apronDepth);
            return space;
        }

        // Milestone F's tiles for a 5-wide truck and apron, in the truck's frame (u along the long side, door column 0;
        // kitchen rows y0 hatch, y1 stand, y2 back; apron rows f front, b back), see docs/GAME_INTERNALS.md "Economy".
        // Drawn for a truck facing the front of the screen (-z, Right = +x); the others are the same turned:
        //   ring r:     letter | -      | letter | -       | letter   (free ring tiles between them and at the right end;
        //               the reroll trigger on the ring's back corner left of the first letter, u = MinU - 1)
        //   apron b:    kit 11 | cabinet| stand  | desk    | kit 10
        //   apron f:    kit 9  | letter | door   | stand   | letter
        //   kitchen y2: kit 7  | bin    | door   | hob     | kit 8
        //   kitchen y1: aisle  | spawn  | stand  | aisle   | aisle
        //   kitchen y0: kit 5  | plates | hatch  | counter | kit 6
        // Kit 5 holds the second standard counter (v0.2.1-A), so the dish kit starts at kit 6.
        // Tiles that would fall outside a smaller truck or apron are clamped into it; the fit check (StartingKits) and the
        // shop's fallback to any free tile cover the overlaps that causes.
        private static void DeriveEconomy(RrTruckSpace s, int y1, int depth, int apronDepth)
        {
            int y0 = 0;
            int y2 = depth - 1;
            int f = depth;
            int b = depth + apronDepth - 1;
            LayoutPosition K(int du, int v) => s.Local(Mathf.Clamp(du, s.MinU, s.MaxU), v);
            LayoutPosition A(int du, int v) => s.Local(Mathf.Clamp(du, s.MinU, s.MaxU), v);
            s.AisleTiles = new[] { K(-2, y1), K(-1, y1), K(0, y1), K(1, y1), K(2, y1) };
            // Ring tiles (outside the apron, inside the team's area).
            LayoutPosition R(int du, int v) => s.Local(du, v);
            s.ShopTiles = new[] { A(-1, f), A(2, f), R(-2, b + 1), R(0, b + 1), R(2, b + 1) };
            s.RerollTile = R(s.MinU - 1, b + 1);
            s.ShopStand = A(1, f);
            s.BackStand = A(0, b);
            s.CabinetTile = A(-1, b);
            s.DeskTile = A(1, b);
            s.DispenserTile = K(-1, y0);
            s.CounterTile = K(1, y0);
            s.HobTile = K(1, y2);
            s.BinTile = K(-1, y2);
            s.KitTiles = new[]
            {
                s.DispenserTile, s.CounterTile, s.HobTile, s.BinTile,
                K(-2, y0), K(2, y0), K(-2, y2), K(2, y2),
                A(-2, f), A(2, b), A(-2, b),
            };
        }

        // Recovers the lot from a floorplan: the trucks and aprons are rooms with the fixed IDs above, the front door is
        // the layout's FrontDoor feature. False for any other floorplan (HQ, normal restaurants).
        public static bool TryRead(LayoutBlueprint bp, out RrLot lot, out string describe)
        {
            lot = null;
            describe = "";
            var trucks = new Dictionary<int, TileRect>();
            var aprons = new Dictionary<int, TileRect>();
            foreach (KeyValuePair<LayoutPosition, Room> tile in bp.Tiles)
            {
                int id = tile.Value.ID;
                if (id >= TruckRoomIdBase && id < TruckRoomIdBase + MaxTrucks)
                {
                    Grow(trucks, id - TruckRoomIdBase, tile.Key);
                }
                else if (id >= ApronRoomIdBase && id < ApronRoomIdBase + MaxTrucks)
                {
                    Grow(aprons, id - ApronRoomIdBase, tile.Key);
                }
            }
            if (trucks.Count == 0)
            {
                return false;
            }
            var result = new RrLot();
            for (int i = 0; i < trucks.Count; i++)
            {
                if (!trucks.TryGetValue(i, out TileRect truck) || !aprons.TryGetValue(i, out TileRect apron))
                {
                    describe = $"truck rooms {string.Join(",", trucks.Keys)}, apron rooms {string.Join(",", aprons.Keys)}: truck {i} incomplete";
                    return false;
                }
                result.Trucks.Add(Derive(i, truck, apron));
            }
            TileRect outer = result.Trucks[0].Outer;
            foreach (RrTruckSpace t in result.Trucks)
            {
                outer = outer.Union(t.Outer);
            }
            Vector3 door = bp.GetFrontDoor();
            result.FrontDoor = new LayoutPosition(Mathf.RoundToInt(door.x), Mathf.RoundToInt(door.z));
            int minY = Mathf.Min(result.FrontDoor.y, outer.MinY);
            result.Bounds = new TileRect(outer.MinX - LotDimensions.SideMargin, minY, outer.MaxX + LotDimensions.SideMargin, outer.MaxY);
            // The court: the whole height of the lot between the blocks of the trucks facing right (+x) and left (-x).
            int courtMinX = result.Bounds.MinX;
            int courtMaxX = result.Bounds.MaxX;
            foreach (RrTruckSpace t in result.Trucks)
            {
                if (t.Forward.x > 0)
                {
                    courtMinX = Mathf.Max(courtMinX, t.Outer.MaxX + 1);
                }
                else if (t.Forward.x < 0)
                {
                    courtMaxX = Mathf.Min(courtMaxX, t.Outer.MinX - 1);
                }
            }
            result.CustomerArea = new TileRect(courtMinX, minY, courtMaxX, result.Bounds.MaxY);
            lot = result;
            describe = result.Describe();
            return true;
        }

        private static void Grow(Dictionary<int, TileRect> rects, int index, LayoutPosition p)
        {
            rects[index] = rects.TryGetValue(index, out TileRect r)
                ? r.Union(new TileRect(p.x, p.y, p.x, p.y))
                : new TileRect(p.x, p.y, p.x, p.y);
        }

        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append($"{TruckCount} trucks, lot {Bounds}, court {CustomerArea}, front door ({FrontDoor.x},{FrontDoor.y}), customer spawn ({CustomerSpawn.x},{CustomerSpawn.z})");
            foreach (RrTruckSpace t in Trucks)
            {
                sb.Append($"\n  truck {t.Index}: facing ({t.Forward.x},{t.Forward.y}), kitchen {t.Truck}, apron {t.Apron}, with ring {t.Outer}, hatch ({t.HatchInside.x},{t.HatchInside.y})"
                    + $" -> window ({t.WindowTile.x},{t.WindowTile.y}), door ({t.DoorInside.x},{t.DoorInside.y}), line from ({t.LineStart.x},{t.LineStart.y}),"
                    + $" reroll ({t.RerollTile.x},{t.RerollTile.y}), cabinet ({t.CabinetTile.x},{t.CabinetTile.y}), desk ({t.DeskTile.x},{t.DeskTile.y}), hatch stand ({t.HatchStand.x},{t.HatchStand.y}), spawn ({t.Spawn.x},{t.Spawn.y})");
            }
            return sb.ToString();
        }

        private static World _queryWorld;
        private static EntityQuery _query;
        private static Entity _cacheLayout;
        private static RrLot _cache;

        // Host side: the lot of the running match, read once from the SLayout floorplan and cached. Null outside a match
        // (or if the floorplan isn't an RR lot, which is logged once).
        public static RrLot Host(EntityManager em)
        {
            if (em.World == null || !em.World.IsCreated)
            {
                return null;
            }
            if (_queryWorld != em.World)
            {
                _queryWorld = em.World;
                _query = em.CreateEntityQuery(ComponentType.ReadOnly<SLayout>(), ComponentType.ReadOnly<SRrLot>());
                _cacheLayout = Entity.Null;
                _cache = null;
            }
            if (_query.CalculateEntityCount() != 1)
            {
                return null;
            }
            Entity layout = _query.GetSingletonEntity();
            if (_cacheLayout == layout)
            {
                return _cache;
            }
            _cacheLayout = layout;
            LayoutBlueprint bp = LayoutBlueprint.New;
            bp.FromEntity(em, layout);
            if (!TryRead(bp, out _cache, out string describe))
            {
                Debug.LogWarning($"[RR] Match layout is not an RR lot ({describe}); lot rules are off");
                _cache = null;
            }
            return _cache;
        }
    }
}
