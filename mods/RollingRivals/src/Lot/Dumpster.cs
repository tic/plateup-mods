using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using KitchenMods;
using RollingRivals.Lines;
using RollingRivals.Match;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lot
{
    // v0.2 (playtest 1: "need somewhere to put garbage bags ... a shared dumpster accessible by all players"): one vanilla
    // Wheelie Bin (the outdoor bin vanilla's layout decorators put beside a restaurant's front door: CApplianceExternalBin,
    // CImmovable, so vanilla AcceptIntoBin takes bin bags into it and MarkOutsideAppliancesForDestruction leaves it on the
    // NoRoom court) stands on the court for every team. Players reach it because confinement is off by default
    // (RrConfig.ConfinePlayers). Where: the court's top row (the far end from the customer entrance), the tile nearest the
    // middle that is in no team's area and on no truck's line place (RrLines.Slot), so customers never queue into it. Made
    // once per match on the host like the hatches (CCreateAppliance + CPosition, the tile claimed in TileManager).
    public class CreateDumpster : RestaurantSystem, IModSystem
    {
        public const int WheelieBin = 2073091578;

        private EntityQuery _bins;
        private EntityQuery _pending;
        private int _madeFor = -1;

        public static Vector3? Position { get; private set; }

        protected override void Initialise()
        {
            base.Initialise();
            _bins = GetEntityQuery(typeof(CApplianceExternalBin), typeof(CPosition));
            _pending = GetEntityQuery(typeof(CCreateAppliance), typeof(CPosition));
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match) || !RRFeatures.IsMatch(EntityManager) || _madeFor == match.MatchId)
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null || lot.TruckCount == 0)
            {
                return;
            }
            _madeFor = match.MatchId;
            if (!_bins.IsEmpty || PendingBin())
            {
                Debug.Log("[RR] Shared dumpster already on the lot");
                return;
            }
            LayoutPosition? tile = Tile(lot);
            if (tile == null)
            {
                Debug.LogWarning("[RR] No free court tile for the shared dumpster");
                return;
            }
            Vector3 pos = RrTruckSpace.World(tile.Value);
            Entity e = EntityManager.CreateEntity();
            EntityManager.AddComponentData(e, new CCreateAppliance { ID = WheelieBin });
            EntityManager.AddComponentData(e, new CPosition(pos, Quaternion.LookRotation(Vector3.back, Vector3.up)));
            TileManager.SetOccupant(pos, e);
            Position = pos;
            Debug.Log($"[RR] Shared dumpster (Wheelie Bin) at ({tile.Value.x},{tile.Value.y})");
        }

        private bool PendingBin()
        {
            using Unity.Collections.NativeArray<CCreateAppliance> pending = _pending.ToComponentDataArray<CCreateAppliance>(Unity.Collections.Allocator.Temp);
            foreach (CCreateAppliance c in pending)
            {
                if (c.ID == WheelieBin)
                {
                    return true;
                }
            }
            return false;
        }

        // The court's top row, from the middle outwards: the first tile in no team's area and on no line place. Then the
        // rows below it, the same way.
        public static LayoutPosition? Tile(RrLot lot)
        {
            var slots = new HashSet<LayoutPosition>();
            foreach (RrTruckSpace t in lot.Trucks)
            {
                int capacity = RrLines.Capacity(lot, t);
                for (int k = 0; k < capacity; k++)
                {
                    slots.Add(TruckTiles.Tile(RrLines.Slot(lot, t, k)));
                }
                slots.Add(t.WindowTile);
            }
            TileRect court = lot.CustomerArea;
            int mid = (court.MinX + court.MaxX) / 2;
            for (int z = court.MaxY; z >= court.MinY; z--)
            {
                for (int d = 0; d <= court.Width; d++)
                {
                    foreach (int x in new[] { mid - d, mid + d })
                    {
                        var p = new LayoutPosition(x, z);
                        if (x < court.MinX || x > court.MaxX || slots.Contains(p) || p.Equals(lot.FrontDoor) || lot.Locate(RrTruckSpace.World(p), out _) >= 0)
                        {
                            continue;
                        }
                        return p;
                    }
                }
            }
            return null;
        }
    }
}
