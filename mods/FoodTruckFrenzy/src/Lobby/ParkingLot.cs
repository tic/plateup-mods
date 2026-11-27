using System.Collections.Generic;
using System.Reflection;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // Host-side record of the parking lot built into this HQ. Layout coordinates equal world x/z (the HQ layout view
    // sits at the origin). Lateral runs along the loading-bay wall, depth runs away from it. DoorInside/DoorOutside are the
    // tiles either side of the middle of the opening.
    public struct SFtfParkingLot : IComponentData, IModComponent
    {
        public Vector3 DoorInside;
        public Vector3 DoorOutside;
        public Vector3 Min;
        public Vector3 Max;
    }

    // Camera bound marker at a lot corner. FollowPlayersIntoLot adds CMaintainInView while a player is in the lot.
    public struct CFtfLotBoundPoint : IComponentData, IModComponent
    {
    }

    public static class ParkingLotLayout
    {
        // RoomID of every lot tile. HQ room IDs are random ints; this one is fixed so every client can recognise the lot
        // in the floor plan it receives ("FTF!" as ASCII). The lot's RoomType is Garden: outdoors, no floor prefab, and
        // LayoutBuilder puts the vanilla fence (with its collider) on its outer edges.
        public const int RoomId = 0x46544621;

        // Size: laterally the lot spans the HQ's full extent along the exit wall (min..max of all HQ room tiles, so its
        // edges line up with the HQ's outer walls); outward it reaches FtfConfig.ParkingLotDepth tiles. Tiles inside
        // that rectangle that belong to the HQ are left alone. Beyond the far fence, FoliageDepth tiles of decorative
        // planting (visual only, outside the fence, not part of the floor plan) are drawn and kept in camera view.
        public const int MinDepth = 2;
        public const int FoliageDepth = 2;
        // Camera margin in front of the lot (low z, the bottom of the screen, where the player bar is), in tiles.
        public const float BottomMargin = 2.5f;

        public static bool IsLot(Room room) => room.ID == RoomId;

        // The lot rectangle in layout tiles: Origin is the tile just outside the middle of the shutter wall, Inside the
        // exit-room tile behind it, Forward points away from the HQ. GapFrom..GapTo is the opened stretch of wall (the
        // exit room's whole exterior run on that side) in lateral tiles.
        public struct Plan
        {
            public LayoutPosition Inside;
            public LayoutPosition Origin;
            public LayoutPosition Forward;
            public LayoutPosition Right;
            public int Left;
            public int RightExtent;
            public int Depth;
            public int GapFrom;
            public int GapTo;

            public static Plan FromExit(Exit exit)
            {
                LayoutPosition forward = exit.Outside - exit.Inside;
                return new Plan
                {
                    Inside = exit.Inside,
                    Origin = exit.Outside,
                    Forward = forward,
                    Right = new LayoutPosition(forward.y, -forward.x),
                    GapFrom = exit.GapFrom,
                    GapTo = exit.GapTo,
                };
            }

            public LayoutPosition Tile(int lateral, int depth) => new LayoutPosition(
                Origin.x + (Right.x * lateral) + (Forward.x * depth),
                Origin.y + (Right.y * lateral) + (Forward.y * depth));

            // World position of a point in lot space (fractional tiles), at height y.
            public Vector3 World(float lateral, float depth, float y) => new Vector3(
                Origin.x + (Right.x * lateral) + (Forward.x * depth),
                y,
                Origin.y + (Right.y * lateral) + (Forward.y * depth));

            // Rotation whose local +z points along Forward (away from the door).
            public Quaternion Facing => Quaternion.LookRotation(new Vector3(Forward.x, 0f, Forward.y), Vector3.up);
        }

        // The room the lot hangs off: the HQ "Loading Bay" (RoomType.Garage; it holds the start selector at
        // LobbyPositionAnchors.StartMarker). Its big roll-up shutter is on its outer wall, not a layout door feature.
        public const RoomType ExitRoomType = RoomType.Garage;

        // Preferred side of the exit room: -x, the left outer wall in the isometric HQ view, where the shutter is.
        public static readonly LayoutPosition PreferredSide = new LayoutPosition(-1, 0);

        private static readonly LayoutPosition[] Sides =
        {
            new LayoutPosition(-1, 0), new LayoutPosition(1, 0), new LayoutPosition(0, -1), new LayoutPosition(0, 1),
        };

        public struct Exit
        {
            public LayoutPosition Inside;
            public LayoutPosition Outside;
            public int GapFrom;
            public int GapTo;
        }

        // Finds the exterior wall of the exit room the lot attaches to: the longest straight run of exit-room tiles whose
        // neighbour on one side is outdoors (NoRoom, or the lot itself, which is Garden and so not "inside"). The -x side
        // wins whenever it has such a run. Inside is the middle tile of the run, Outside the tile beyond the wall, and
        // GapFrom..GapTo the run's lateral extent relative to Inside (in Plan.Right units). Deterministic, so the host
        // (before adding the lot) and the clients (from the received floor plan) agree. describe lists every side.
        public static bool TryFindExit(LayoutBlueprint bp, out Exit exit, out string describe)
        {
            exit = default;
            var room = new List<LayoutPosition>();
            foreach (KeyValuePair<LayoutPosition, Room> tile in bp.Tiles)
            {
                if (tile.Value.Type == ExitRoomType)
                {
                    room.Add(tile.Key);
                }
            }
            var sb = new System.Text.StringBuilder();
            sb.Append($"{ExitRoomType} room: {room.Count} tiles");
            if (room.Count > 0)
            {
                int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
                foreach (LayoutPosition p in room)
                {
                    minX = Mathf.Min(minX, p.x);
                    maxX = Mathf.Max(maxX, p.x);
                    minY = Mathf.Min(minY, p.y);
                    maxY = Mathf.Max(maxY, p.y);
                }
                sb.Append($", x {minX}..{maxX}, y {minY}..{maxY}");
            }
            bool found = false;
            int bestLength = 0;
            bool bestPreferred = false;
            foreach (LayoutPosition side in Sides)
            {
                var right = new LayoutPosition(side.y, -side.x);
                // Exterior edge tiles on this side, grouped by wall line (dot with side), sorted by lateral position.
                var lines = new Dictionary<int, List<int>>();
                foreach (LayoutPosition t in room)
                {
                    LayoutPosition beyond = t + side;
                    if (LayoutHelpers.IsInside(bp[beyond].Type))
                    {
                        continue;
                    }
                    int line = (t.x * side.x) + (t.y * side.y);
                    if (!lines.TryGetValue(line, out List<int> lats))
                    {
                        lats = new List<int>();
                        lines[line] = lats;
                    }
                    lats.Add((t.x * right.x) + (t.y * right.y));
                }
                sb.Append($"\n  side ({side.x},{side.y}):");
                if (lines.Count == 0)
                {
                    sb.Append(" no exterior wall");
                }
                foreach (KeyValuePair<int, List<int>> line in lines)
                {
                    line.Value.Sort();
                    int runStart = 0;
                    for (int i = 1; i <= line.Value.Count; i++)
                    {
                        if (i < line.Value.Count && line.Value[i] == line.Value[i - 1] + 1)
                        {
                            continue;
                        }
                        int from = line.Value[runStart];
                        int to = line.Value[i - 1];
                        int length = to - from + 1;
                        int mid = from + ((to - from) / 2);
                        // Tile with (dot side == line, dot right == mid). side and right are orthonormal.
                        var inside = new LayoutPosition((side.x * line.Key) + (right.x * mid), (side.y * line.Key) + (right.y * mid));
                        LayoutPosition outside = inside + side;
                        sb.Append($" [{length} tiles, mid ({inside.x},{inside.y}) -> ({outside.x},{outside.y}) {bp[outside].Type}]");
                        bool preferred = side == PreferredSide;
                        bool better = !found || (preferred && !bestPreferred) || (preferred == bestPreferred && length > bestLength);
                        if (better)
                        {
                            found = true;
                            bestLength = length;
                            bestPreferred = preferred;
                            exit = new Exit { Inside = inside, Outside = outside, GapFrom = from - mid, GapTo = to - mid };
                        }
                        runStart = i;
                    }
                }
            }
            if (found)
            {
                sb.Append($"\n  chosen: ({exit.Inside.x},{exit.Inside.y}) -> ({exit.Outside.x},{exit.Outside.y}), gap lateral {exit.GapFrom}..{exit.GapTo}");
            }
            describe = sb.ToString();
            return found;
        }

        // A tile is free for the lot when the HQ has nothing there (or an explicit NoRoom tile), or it is already lot.
        private static bool Free(LayoutBlueprint bp, LayoutPosition p)
        {
            Room room = bp[p];
            return room.Type == RoomType.NoRoom || IsLot(room);
        }

        // Lateral extent of the HQ (every indoor, non-lot tile) relative to the exit's Inside tile, in Plan.Right units.
        public static bool HqLateralExtent(LayoutBlueprint bp, Plan plan, out int min, out int max)
        {
            min = int.MaxValue;
            max = int.MinValue;
            int insideLat = (plan.Inside.x * plan.Right.x) + (plan.Inside.y * plan.Right.y);
            foreach (KeyValuePair<LayoutPosition, Room> tile in bp.Tiles)
            {
                if (IsLot(tile.Value) || !LayoutHelpers.IsInside(tile.Value.Type))
                {
                    continue;
                }
                int lat = (tile.Key.x * plan.Right.x) + (tile.Key.y * plan.Right.y) - insideLat;
                min = Mathf.Min(min, lat);
                max = Mathf.Max(max, lat);
            }
            return min <= max;
        }

        // The lot rectangle: the HQ's whole lateral extent along the exit wall, ParkingLotDepth tiles outward. Every
        // tile of the opening's row must be free; other HQ tiles inside the rectangle are skipped (see Free).
        public static bool TryPlan(LayoutBlueprint bp, Exit exit, int depth, out Plan plan, out string describe)
        {
            plan = Plan.FromExit(exit);
            describe = "";
            if (!HqLateralExtent(bp, plan, out int min, out int max))
            {
                describe = "no HQ tiles";
                return false;
            }
            plan.Left = Mathf.Max(-min, -plan.GapFrom);
            plan.RightExtent = Mathf.Max(max, plan.GapTo);
            plan.Depth = Mathf.Max(depth, MinDepth);
            int skipped = 0;
            for (int d = 0; d < plan.Depth; d++)
            {
                for (int a = -plan.Left; a <= plan.RightExtent; a++)
                {
                    if (!Free(bp, plan.Tile(a, d)))
                    {
                        skipped++;
                    }
                }
            }
            describe = $"HQ lateral extent {min}..{max} relative to the opening, depth {plan.Depth}, {skipped} HQ tiles inside the rectangle skipped";
            for (int a = plan.GapFrom; a <= plan.GapTo; a++)
            {
                if (!Free(bp, plan.Tile(a, 0)))
                {
                    describe += $"; opening row blocked at lateral {a}";
                    return false;
                }
            }
            return true;
        }

        // The plan as built: every lot tile in the floor plan, and the wall it hangs off. Used by clients.
        public static bool TryReadPlan(LayoutBlueprint bp, out Plan plan, out string describe)
        {
            plan = default;
            if (!TryFindExit(bp, out Exit exit, out describe) || !IsLot(bp[exit.Outside]))
            {
                return false;
            }
            plan = Plan.FromExit(exit);
            // Bounding box of all lot tiles in lot space (the lot may have holes where HQ tiles were skipped).
            int insideLat = (plan.Inside.x * plan.Right.x) + (plan.Inside.y * plan.Right.y);
            int originDepth = (plan.Origin.x * plan.Forward.x) + (plan.Origin.y * plan.Forward.y);
            int minLat = 0, maxLat = 0, maxDepth = 0;
            foreach (KeyValuePair<LayoutPosition, Room> tile in bp.Tiles)
            {
                if (!IsLot(tile.Value))
                {
                    continue;
                }
                int lat = (tile.Key.x * plan.Right.x) + (tile.Key.y * plan.Right.y) - insideLat;
                int depth = (tile.Key.x * plan.Forward.x) + (tile.Key.y * plan.Forward.y) - originDepth;
                minLat = Mathf.Min(minLat, lat);
                maxLat = Mathf.Max(maxLat, lat);
                maxDepth = Mathf.Max(maxDepth, depth);
            }
            plan.Left = -minLat;
            plan.RightExtent = maxLat;
            plan.Depth = maxDepth + 1;
            return true;
        }

        // World-space corners of the lot (tile edges, not centres), optionally extended outward by extraDepth tiles.
        public static void WorldRect(Plan plan, out Vector3 min, out Vector3 max, int extraDepth = 0)
        {
            Vector3 a = plan.World(-plan.Left, 0, 0f);
            Vector3 b = plan.World(plan.RightExtent, plan.Depth - 1 + extraDepth, 0f);
            min = new Vector3(Mathf.Min(a.x, b.x) - 0.5f, 0f, Mathf.Min(a.z, b.z) - 0.5f);
            max = new Vector3(Mathf.Max(a.x, b.x) + 0.5f, 0f, Mathf.Max(a.z, b.z) + 0.5f);
        }
    }

    // Option A of docs/RESEARCH.md 1b: right after CreateFranchise builds the HQ floor plan onto the SLayout entity, append
    // the parking-lot room outside the loading bay's roll-up-shutter wall. Runs only where the ECS world runs, i.e. on the
    // host, so the lot (and with it the opened shutter wall, see GarageDoor.cs) exists exactly when the host has FTF. Clients get the lot tiles
    // inside the floor plan the host's LayoutView sends them. The HQ floor plan is rebuilt on every HQ load and never
    // saved, so this leaves nothing behind.
    [UpdateInGroup(typeof(ChangeModeGroup))]
    [UpdateAfter(typeof(CreateFranchise))]
    public class AddParkingLot : GenericSystemBase, IModSystem
    {
        private static readonly MethodInfo GetReachability =
            typeof(LayoutExtensions).GetMethod("GetReachability", BindingFlags.NonPublic | BindingFlags.Static);

        private EntityQuery _layouts;

        protected override void Initialise()
        {
            base.Initialise();
            _layouts = GetEntityQuery(typeof(SLayout), typeof(CLayoutRoomTile), typeof(CLayoutFeature));
        }

        protected override void OnUpdate()
        {
            if (!Has<SFranchiseMarker>() || Has<SFtfParkingLot>() || _layouts.IsEmpty)
            {
                return;
            }
            using NativeArray<Entity> layouts = _layouts.ToEntityArray(Allocator.Temp);
            Entity layout = layouts[0];
            LayoutBlueprint bp = LayoutBlueprint.New;
            bp.FromEntity(EntityManager, layout);

            // Mark as handled whatever happens, so a failure is logged once per HQ load.
            Entity marker = EntityManager.CreateEntity();
            bool hasExit = ParkingLotLayout.TryFindExit(bp, out ParkingLotLayout.Exit exit, out string describe);
            Debug.Log("[FTF] Parking lot (host): exit search\n  " + describe);
            if (!hasExit)
            {
                EntityManager.AddComponentData(marker, new SFtfParkingLot());
                Debug.LogWarning($"[FTF] Parking lot: no exterior wall on the {ParkingLotLayout.ExitRoomType} room (loading bay); lot not built");
                return;
            }
            // Never shallower than the lobby needs (a saved preference may still hold the old default of 9).
            int depth = Mathf.Max(FtfConfig.ParkingLotDepth, LobbyLayout.Depth);
            if (!ParkingLotLayout.TryPlan(bp, exit, depth, out ParkingLotLayout.Plan plan, out string planDescribe))
            {
                EntityManager.AddComponentData(marker, new SFtfParkingLot());
                Debug.LogWarning($"[FTF] Parking lot: no room outside the loading-bay wall at ({exit.Outside.x},{exit.Outside.y})"
                    + $" ({planDescribe}; tile there is {bp[exit.Outside].Type}); lot not built");
                return;
            }

            Room lot = new Room(ParkingLotLayout.RoomId, RoomType.Garden);
            int lotTiles = 0;
            for (int d = 0; d < plan.Depth; d++)
            {
                for (int a = -plan.Left; a <= plan.RightExtent; a++)
                {
                    LayoutPosition p = plan.Tile(a, d);
                    Room existing = bp[p];
                    if (existing.Type == RoomType.NoRoom || ParkingLotLayout.IsLot(existing))
                    {
                        bp[p] = lot;
                        lotTiles++;
                    }
                }
            }
            WriteTiles(bp, layout);

            ParkingLotLayout.WorldRect(plan, out Vector3 min, out Vector3 max);
            EntityManager.AddComponentData(marker, new SFtfParkingLot
            {
                DoorInside = plan.Inside,
                DoorOutside = plan.Origin,
                Min = min,
                Max = max,
            });
            if (EntityManager.HasComponent<CBounds>(layout))
            {
                EntityManager.SetComponentData(layout, new CBounds { Bounds = bp.GetWorldBounds() });
            }
            int hqPoints = TagHqBoundPoints();
            // Extra room at the front (low z): the player bar along the bottom of the screen would cover truck 0's zone.
            // Camera bounds cover the lot plus the foliage strip beyond its far fence.
            ParkingLotLayout.WorldRect(plan, out Vector3 viewMin, out Vector3 viewMax, ParkingLotLayout.FoliageDepth);
            AddBoundPoint(new Vector3(viewMin.x - 0.5f, 0f, viewMin.z - ParkingLotLayout.BottomMargin));
            AddBoundPoint(new Vector3(viewMin.x - 0.5f, 0f, viewMax.z + 0.5f));
            AddBoundPoint(new Vector3(viewMax.x + 0.5f, 0f, viewMin.z - ParkingLotLayout.BottomMargin));
            AddBoundPoint(new Vector3(viewMax.x + 0.5f, 0f, viewMax.z + 0.5f));
            Debug.Log($"[FTF] Parking lot built outside the loading-bay wall ({plan.Inside.x},{plan.Inside.y})->({plan.Origin.x},{plan.Origin.y}),"
                + $" facing ({plan.Forward.x},{plan.Forward.y}), opening lateral {plan.GapFrom}..{plan.GapTo}; {planDescribe}:"
                + $" {plan.Left + plan.RightExtent + 1}x{plan.Depth} tiles ({lotTiles} lot tiles), lateral {-plan.Left}..{plan.RightExtent},"
                + $" world x {min.x}..{max.x}, z {min.z}..{max.z}; camera bounds with foliage x {viewMin.x}..{viewMax.x}, z {viewMin.z}..{viewMax.z};"
                + $" {hqPoints} HQ bound markers tagged");
        }

        // The four camera bound markers FM CreateFranchise.AddBoundPoint just made (CRequiresView Marker + CMaintainInView;
        // nothing else in HQ has both at this point), tagged so FollowPlayersIntoLot can frame the lot alone.
        private int TagHqBoundPoints()
        {
            using EntityQuery markers = EntityManager.CreateEntityQuery(
                ComponentType.ReadOnly<CRequiresView>(), ComponentType.ReadOnly<CMaintainInView>(), ComponentType.Exclude<CFtfLotBoundPoint>());
            using NativeArray<Entity> entities = markers.ToEntityArray(Allocator.Temp);
            int tagged = 0;
            foreach (Entity e in entities)
            {
                if (EntityManager.GetComponentData<CRequiresView>(e).Type == ViewType.Marker)
                {
                    EntityManager.AddComponentData(e, new CFtfHqBoundPoint());
                    tagged++;
                }
            }
            return tagged;
        }

        // Rewrites the room-tile buffer from the blueprint, like LayoutExtensions.ToEntity, so the HQ tiles next to the
        // lot get their reachability recomputed. (The opening is not a layout feature, so the tiles stay unreachable
        // through it for AI pathing; players only need the wall gone, which GarageDoor.cs does on every client.)
        private void WriteTiles(LayoutBlueprint bp, Entity layout)
        {
            var tiles = new List<CLayoutRoomTile>(bp.Tiles.Count);
            foreach (KeyValuePair<LayoutPosition, Room> tile in bp.Tiles)
            {
                tiles.Add(new CLayoutRoomTile
                {
                    Position = tile.Key,
                    Type = tile.Value.Type,
                    RoomID = tile.Value.ID,
                    HasFeature = bp.HasFeature(tile.Key),
                    Reachability = (Reachability)GetReachability.Invoke(null, new object[] { bp, tile.Key.x, tile.Key.y }),
                });
            }
            DynamicBuffer<CLayoutRoomTile> buffer = EntityManager.GetBuffer<CLayoutRoomTile>(layout);
            buffer.Clear();
            foreach (CLayoutRoomTile t in tiles)
            {
                buffer.Add(t);
            }
        }

        private void AddBoundPoint(Vector3 p)
        {
            Entity e = EntityManager.CreateEntity(typeof(CRequiresView), typeof(CPosition), typeof(CFtfLotBoundPoint));
            EntityManager.SetComponentData(e, new CRequiresView { Type = ViewType.Marker });
            EntityManager.SetComponentData(e, new CPosition(p));
        }
    }

    // The HQ camera frames fixed bound points around the HQ (CreateFranchise). The lot's corner points join them only while
    // a player is in the lot, so the camera widens to follow players out and settles back when everyone is inside. While
    // every player is in the lot (the lobby), the HQ's own markers (CFtfHqBoundPoint) leave the frame.
    public class FollowPlayersIntoLot : FranchiseSystem, IModSystem
    {
        private EntityQuery _players;
        private EntityQuery _points;
        private EntityQuery _hqPoints;
        private EntityQuery _startPad;
        private const float StartPadRadius = 4f;

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
            _points = GetEntityQuery(typeof(CFtfLotBoundPoint));
            _hqPoints = GetEntityQuery(typeof(CFtfHqBoundPoint));
            _startPad = GetEntityQuery(typeof(SBeginGameSelector));
            RequireSingletonForUpdate<SFtfParkingLot>();
        }

        protected override void OnUpdate()
        {
            SFtfParkingLot lot = GetSingleton<SFtfParkingLot>();
            bool anyInLot = false;
            bool allInLot = false;
            if (lot.Max.x > lot.Min.x)
            {
                using NativeArray<CPosition> positions = _players.ToComponentDataArray<CPosition>(Allocator.Temp);
                allInLot = positions.Length > 0;
                foreach (CPosition pos in positions)
                {
                    Vector3 p = pos.Position;
                    // A little slack so the camera starts widening as a player reaches the doorway.
                    anyInLot |= p.x >= lot.Min.x - 1f && p.x <= lot.Max.x + 1f && p.z >= lot.Min.z - 1f && p.z <= lot.Max.z + 1f;
                    allInLot &= p.x >= lot.Min.x && p.x <= lot.Max.x && p.z >= lot.Min.z && p.z <= lot.Max.z;
                }
            }
            Maintain(_points, anyInLot);
            // With everyone out in the lot the HQ's own markers leave the frame, so the camera frames the lot (and the
            // loading bay's start pad, which keeps its own CMaintainInView) instead of the HQ and the lot together.
            Maintain(_hqPoints, !allInLot);
            // So does the loading bay's start pad (FM CreateFranchise.CreateStartSelector: CMaintainInView { Radius 4 }).
            Maintain(_startPad, !allInLot, StartPadRadius);
        }

        private void Maintain(EntityQuery query, bool maintain, float radius = 0f)
        {
            using NativeArray<Entity> points = query.ToEntityArray(Allocator.Temp);
            foreach (Entity point in points)
            {
                bool has = EntityManager.HasComponent<CMaintainInView>(point);
                if (maintain && !has)
                {
                    EntityManager.AddComponentData(point, new CMaintainInView { Radius = radius });
                }
                else if (!maintain && has)
                {
                    EntityManager.RemoveComponent<CMaintainInView>(point);
                }
            }
        }
    }
}
