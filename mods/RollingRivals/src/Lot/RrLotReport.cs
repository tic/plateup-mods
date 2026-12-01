using System.Collections.Generic;
using RollingRivals.Lines;
using Kitchen.Layouts;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lot
{
    // Test hook: the running match's geometry as plain fields, for MechChef's "call" command
    // (RollingRivals.Lot.RrLotReport.Host), which turns public fields into JSON. Scenarios read every position they
    // walk to, teleport to or check from here, so a geometry change needs no scenario edits. World positions are
    // Vector3 (x, z); a TileRect edge is where its outer tiles end (tile centre +-0.5), i.e. where a wall stands.
    //
    // Trucks face any direction (LotDesign), so "front", "back", "left" and "right" in the names below are in the truck's
    // own frame (RrTruckSpace): front = towards the court (toCourt), right = the truck's Right (+x for a truck facing the
    // front of the screen), left = the opposite. For a truck facing -z every name means what it did before the court
    // layouts. The to* vectors are tile steps, for the harness's "side" arguments.
    public sealed class RrLotReport
    {
        public sealed class Truck
        {
            public int index;
            // Unit steps in world x/z: out of the hatch towards the court, back towards the apron, along the long side.
            public Vector3 toCourt;
            public Vector3 toBack;
            public Vector3 toLeft;
            public Vector3 toRight;
            // Two tiles to the right, and that one row back or forward (a "side" two tiles away, straight or diagonal).
            public Vector3 toRight2;
            public Vector3 toRight2Back;
            public Vector3 toRight2Court;
            // Two tiles back from a tile (from the serving shelf: the hatch stand, inside the truck).
            public Vector3 toBack2;
            public Vector3 spawn;
            public Vector3 hatchInside;
            public Vector3 hatchStand;
            public Vector3 window;
            public Vector3 doorInside;
            public Vector3 doorOutside;
            public Vector3 lineStart;
            public Vector3 cabinet;
            public Vector3 desk;
            public Vector3 reroll;
            // Area edges in world axes: kitchen, apron, and the whole team area (truck + apron + ring, where the
            // confinement walls stand).
            public Edges kitchen;
            public Edges apron;
            public Edges outer;
            // Named tiles of the team area: the ring's four corners, the middle of each ring side (left/right at the
            // kitchen's middle row), the apron's back corners.
            public Vector3 ringFrontLeft;
            public Vector3 ringFrontRight;
            public Vector3 ringBackLeft;
            public Vector3 ringBackRight;
            public Vector3 ringLeft;
            public Vector3 ringRight;
            public Vector3 ringBack;
            public Vector3 apronLeft;
            public Vector3 apronRight;
            // Outside the ring's right side: the middle of a RingGap-wide buffer, the tile touching the ring and the tile
            // RingGap out; and the apron's front-left tile (the first tile delivered parcels go to).
            public Vector3 gapRight;
            public Vector3 gapNear;
            public Vector3 gapFar;
            public Vector3 apronFrontLeft;
            // Walk targets 3 tiles past each side and corner of the team area (outside it), for confinement tests.
            public Vector3 beyondLeft;
            public Vector3 beyondRight;
            public Vector3 beyondFront;
            public Vector3 beyondBack;
            public Vector3 beyondFrontLeft;
            public Vector3 beyondFrontRight;
            public Vector3 beyondBackLeft;
            public Vector3 beyondBackRight;
            // A court tile in front of the truck, off its line (outside the team area).
            public Vector3 customerSpot;
            public int lineCapacity;
            public List<Vector3> lineSlots = new List<Vector3>();
            // Milestone F: the shop on the apron (letters, reroll trigger, the tile to stand on), and the starting kit's tiles (the four standard appliances, then KitTiles in placement order).
            public List<Vector3> shopTiles = new List<Vector3>();
            public Vector3 rerollTile;
            public Vector3 shopStand;
            public Vector3 dispenserTile;
            public Vector3 counterTile;
            public Vector3 hobTile;
            public Vector3 binTile;
            public List<Vector3> kitTiles = new List<Vector3>();
        }

        public sealed class Edges
        {
            public float minX;
            public float maxX;
            public float minZ;
            public float maxZ;
        }

        private const int Beyond = 3;

        public int truckCount;
        public Edges lot;
        // The court (RrLot.CustomerArea), under both names.
        public Edges customerArea;
        public Edges court;
        public Vector3 frontDoor;
        public Vector3 customerSpawn;
        public List<Truck> trucks = new List<Truck>();

        // Null outside a match.
        public static RrLotReport Host()
        {
            RrLot lot = RrLot.Host(World.DefaultGameObjectInjectionWorld.EntityManager);
            if (lot == null)
            {
                return null;
            }
            var report = new RrLotReport
            {
                truckCount = lot.TruckCount,
                lot = Edge(lot.Bounds),
                customerArea = Edge(lot.CustomerArea),
                court = Edge(lot.CustomerArea),
                frontDoor = W(lot.FrontDoor),
                customerSpawn = lot.CustomerSpawn,
            };
            foreach (RrTruckSpace t in lot.Trucks)
            {
                int ring = LotDimensions.RingWidth;
                // The truck's frame: u from MinU - ring (ring's left side) to MaxU + ring, v from -ring (front ring row)
                // to the back ring row.
                int left = t.MinU - ring;
                int right = t.MaxU + ring;
                int front = -ring;
                int apronBack = t.LocalOf(t.RerollTile).y;
                int back = apronBack + ring;
                int mid = t.LocalOf(t.DoorInside).y / 2;
                int apronFront = t.LocalOf(t.DoorOutside).y;
                Vector3 r = t.RightWorld;
                Vector3 f = t.ForwardWorld;
                var truck = new Truck
                {
                    index = t.Index,
                    toCourt = f,
                    toBack = -f,
                    toBack2 = -2f * f,
                    toLeft = -r,
                    toRight = r,
                    toRight2 = 2f * r,
                    toRight2Back = (2f * r) - f,
                    toRight2Court = (2f * r) + f,
                    spawn = W(t.Spawn),
                    hatchInside = W(t.HatchInside),
                    hatchStand = W(t.HatchStand),
                    window = W(t.WindowTile),
                    doorInside = W(t.DoorInside),
                    doorOutside = W(t.DoorOutside),
                    lineStart = W(t.LineStart),
                    cabinet = W(t.CabinetTile),
                    desk = W(t.DeskTile),
                    reroll = W(t.RerollTile),
                    kitchen = Edge(t.Truck),
                    apron = Edge(t.Apron),
                    outer = Edge(t.Outer),
                    ringFrontLeft = L(t, left, front),
                    ringFrontRight = L(t, right, front),
                    ringBackLeft = L(t, left, back),
                    ringBackRight = L(t, right, back),
                    ringLeft = L(t, left, mid),
                    ringRight = L(t, right, mid),
                    ringBack = L(t, 0, back),
                    apronLeft = L(t, t.MinU, apronBack),
                    apronRight = L(t, t.MaxU, apronBack),
                    gapRight = L(t, right, mid) + (r * ((LotDimensions.RingGap + 1) / 2f)),
                    gapNear = L(t, right + 1, mid),
                    gapFar = L(t, right + LotDimensions.RingGap, mid),
                    apronFrontLeft = L(t, t.MinU, apronFront),
                    beyondLeft = L(t, left - Beyond, mid),
                    beyondRight = L(t, right + Beyond, mid),
                    beyondFront = L(t, 0, front - Beyond),
                    beyondBack = L(t, 0, back + Beyond),
                    beyondFrontLeft = L(t, left - Beyond, front - Beyond),
                    beyondFrontRight = L(t, right + Beyond, front - Beyond),
                    beyondBackLeft = L(t, left - Beyond, back + Beyond),
                    beyondBackRight = L(t, right + Beyond, back + Beyond),
                    // Beside the line's first place, one column past its last column: in the court, off every line.
                    customerSpot = W(t.LineStart) + (new Vector3(t.LineSide.x, 0f, t.LineSide.y) * (Mathf.Max(t.LineColumnOffsets) + 1)),
                    lineCapacity = RrLines.Capacity(lot, t),
                    rerollTile = W(t.RerollTile),
                    shopStand = W(t.ShopStand),
                    dispenserTile = W(t.DispenserTile),
                    counterTile = W(t.CounterTile),
                    hobTile = W(t.HobTile),
                    binTile = W(t.BinTile),
                };
                foreach (LayoutPosition p in t.ShopTiles)
                {
                    truck.shopTiles.Add(W(p));
                }
                foreach (LayoutPosition p in t.KitTiles)
                {
                    truck.kitTiles.Add(W(p));
                }
                for (int k = 0; k < truck.lineCapacity; k++)
                {
                    truck.lineSlots.Add(RrLines.Slot(lot, t, k));
                }
                report.trucks.Add(truck);
            }
            return report;
        }

        private static Vector3 W(LayoutPosition p) => RrTruckSpace.World(p);

        private static Vector3 L(RrTruckSpace t, int u, int v) => W(t.Local(u, v));

        private static Edges Edge(TileRect r) => new Edges { minX = r.MinX - 0.5f, maxX = r.MaxX + 0.5f, minZ = r.MinY - 0.5f, maxZ = r.MaxY + 0.5f };
    }
}
