using System.Collections.Generic;
using FoodTruckFrenzy.Lot;
using FoodTruckFrenzy.Match;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace FoodTruckFrenzy.Identity
{
    // On a truck's nameplate (a vanilla Nameplate appliance): which truck it names.
    public struct CFtfNameplate : IComponentData, IModComponent
    {
        public int Truck;
    }

    // One vanilla Nameplate appliance per truck (host, once per truck, like CreateServingHatches): the truck's name sign,
    // on the ring tile in front of the side facing the bottom of the screen, at the end away from the window (TruckSign,
    // where vanilla puts a restaurant's: one tile out from the front wall). It blocks no tile the crew needs. Vanilla does the whole rename: KM
    // PseudoRenameNameplate makes Act possible on any CRenameRestaurant, KM NameplateView.UpdateView sends
    // RequestingInputSource to the actor's machine, which opens vanilla's text box (TextInputView, 24 characters) and
    // answers NameplateView.ResponseData (a vanilla type, so it crosses the network), and UpdateView writes the answer into
    // that entity's CRenameRestaurant.Name. CImmovable keeps it off the day-start clearing of ring tiles
    // (MarkOutsideAppliancesForDestruction's query excludes it) and out of players' hands.
    // Several CRenameRestaurant in one run are fine for every reader except RM CreateEndgameStatsEntity (GetSingleton under
    // SGameOver), which milestone E skips in a match.
    public class CreateTruckNameplates : RestaurantSystem, IModSystem
    {
        private EntityQuery _plates;

        protected override void Initialise()
        {
            base.Initialise();
            _plates = GetEntityQuery(typeof(CFtfNameplate));
        }

        protected override void OnUpdate()
        {
            if (!Require(out SFtfMatch match) || _plates.CalculateEntityCount() >= match.TruckCount)
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            var present = new HashSet<int>();
            using (NativeArray<CFtfNameplate> plates = _plates.ToComponentDataArray<CFtfNameplate>(Allocator.Temp))
            {
                foreach (CFtfNameplate p in plates)
                {
                    present.Add(p.Truck);
                }
            }
            foreach (FtfTruckSpace truck in lot.Trucks)
            {
                if (present.Contains(truck.Index))
                {
                    continue;
                }
                Vector3 tile = SignTile(truck);
                Entity e = EntityManager.CreateEntity();
                EntityManager.AddComponentData(e, new CCreateAppliance { ID = AssetReference.Nameplate });
                EntityManager.AddComponentData(e, new CPosition(tile, quaternion.LookRotation(new float3(0f, 0f, 1f), new float3(0f, 1f, 0f))));
                EntityManager.AddComponentData(e, new CFtfNameplate { Truck = truck.Index });
                EntityManager.AddComponentData(e, new CImmovable());
                TileManager.SetOccupant(tile, e);
                Debug.Log($"[FTF] Nameplate created for truck {truck.Index} at ({tile.x},{tile.z})");
            }
        }

        // Where a truck's nameplate stands: the bottom-facing sign's tile (TruckSign.For, the same call TruckVisual makes,
        // so the rename spot and the drawn sign always agree).
        public static Vector3 SignTile(FtfTruckSpace truck)
        {
            Rect footprint = Rect.MinMaxRect(truck.Truck.MinX - 0.5f, truck.Truck.MinY - 0.5f, truck.Truck.MaxX + 0.5f, truck.Truck.MaxY + 0.5f);
            Vector3 door = (FtfTruckSpace.World(truck.DoorInside) + FtfTruckSpace.World(truck.DoorOutside)) / 2f;
            Vector3 tile = TruckSign.For(footprint, truck.HatchFacing, truck.HatchWallMidpoint, door).Bottom.OutsideTile;
            // Never on the apron (letters, the ready pad): past it, on the ring.
            while (truck.Apron.Contains(new Kitchen.Layouts.LayoutPosition(Mathf.RoundToInt(tile.x), Mathf.RoundToInt(tile.z))))
            {
                tile.z -= 1f;
            }
            return tile;
        }
    }

    // The truck names, host side (roadmap: a team can rename its truck during any setup phase, never in the HQ):
    //  - a nameplate is interactive only while the match is in setup (FtfPhases.InSetup) and its truck is still in.
    //    KC AttemptInteraction only targets CIsInteractive entities, so out of setup no Act reaches it and vanilla never
    //    opens the text box;
    //  - in setup, a new name on the nameplate becomes the truck's (CFtfTruckName, which the HUD carries); an empty name, a
    //    name longer than 24 or another truck's name is refused and the nameplate shows the truck's name again;
    //  - out of setup the nameplate is put back to the truck's name, so an answer from a text box opened before the
    //    countdown changes nothing.
    // The first frames after creation, vanilla AttachApplianceProperties gives the nameplate the GDO's empty name; that is
    // put back to the truck's name without a log line.
    public class ManageTruckNames : RestaurantSystem, IModSystem
    {
        private EntityQuery _plates;

        protected override void Initialise()
        {
            base.Initialise();
            _plates = GetEntityQuery(typeof(CFtfNameplate));
        }

        protected override void OnUpdate()
        {
            if (_plates.IsEmpty || !FTFFeatures.IsMatch(EntityManager) || !Require(out SFtfMatch match))
            {
                return;
            }
            bool setup = FtfPhases.InSetup(EntityManager) && !match.Ended;
            using NativeArray<Entity> plates = _plates.ToEntityArray(Allocator.Temp);
            foreach (Entity plate in plates)
            {
                int index = EntityManager.GetComponentData<CFtfNameplate>(plate).Truck;
                Entity truck = FtfTrucks.Find(EntityManager, index);
                if (truck == Entity.Null)
                {
                    continue;
                }
                bool interactive = setup && !FtfTrucks.IsEliminated(EntityManager, truck);
                if (interactive != Has<CIsInteractive>(plate))
                {
                    if (interactive)
                    {
                        EntityManager.AddComponentData(plate, new CIsInteractive());
                    }
                    else
                    {
                        EntityManager.RemoveComponent<CIsInteractive>(plate);
                    }
                }
                if (!Require(plate, out CRenameRestaurant shown))
                {
                    continue;
                }
                // Fast path, every frame: the plate already shows the truck's stored name (fixed strings, no allocation).
                if (Require(truck, out CFtfTruckName stored) && stored.Name.Length > 0 && stored.Name == shown.Name)
                {
                    continue;
                }
                string current = FtfTrucks.Name(EntityManager, truck, index);
                string wanted = shown.Name.ToString();
                if (wanted == current)
                {
                    continue;
                }
                string refused = wanted.Trim().Length == 0 ? "empty" : !setup ? "not in setup" : wanted.Length > TruckNames.MaxLength ? "too long"
                    : TakenByOther(wanted, index) ? "another truck has it" : null;
                if (refused == null)
                {
                    Set(truck, new CFtfTruckName { Name = wanted });
                    Debug.Log($"[FTF] Truck {index} renamed: '{current}' -> '{wanted}'");
                    continue;
                }
                if (wanted.Length > 0)
                {
                    Debug.Log($"[FTF] Truck {index} rename to '{wanted}' refused ({refused}); keeps '{current}'");
                }
                shown.Name = current;
                EntityManager.SetComponentData(plate, shown);
            }
        }

        private bool TakenByOther(string name, int self)
        {
            if (!Require(out SFtfMatch match))
            {
                return false;
            }
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity t = FtfTrucks.Find(EntityManager, i);
                if (i != self && t != Entity.Null && string.Equals(FtfTrucks.Name(EntityManager, t, i), name.Trim(), System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
