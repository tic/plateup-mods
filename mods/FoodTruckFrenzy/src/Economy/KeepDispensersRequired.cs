using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Economy
{
    // User decision (2026-11-26): a truck can't lose its to-go dispenser; it is required for every FTF dish. Vanilla's way
    // of keeping a required appliance is CUnsellableAppliance (what KM ApplianceHelpers gives a GDO with PreventSale):
    //  - KM PickUpAndDropAppliance refuses to put it down on a tile of room ID 0 (in a match: the ring, the buffer and the
    //    customer area, i.e. every tile RM MarkOutsideAppliancesForDestruction clears at the start of the day), and RM
    //    ManageApplianceGhosts draws the placement ghost as refused there. The crane uses the same interaction;
    //  - so it can only stand in its truck's kitchen or apron (a player on the ring can't reach those rooms' tiles: KC
    //    TileManager.CanReach from a tile outside the floor plan), and confinement keeps every crew in its own area.
    // Every other way out was checked (docs/GAME_INTERNALS.md "Economy", the dispenser): carried into the day it is put
    // down in its truck (milestone E's HeldAppliances), a disconnecting carrier's goes back to their truck
    // (ReturnCarriedAppliances), appliances can't be binned, and nothing FTF clears is an appliance on a truck or apron
    // tile. This system gives CUnsellableAppliance to every servingware provider (ShopRules: Reskin, the to-go box
    // dispensers, the kit's StartingKits.DispenserId among them) in a match. TruckKits' nightly replacement stays as a
    // warned fail-soft. Starting kits already count the dispenser (StartingKits.Standard), so Fits and the pool do too.
    public class KeepDispensersRequired : RestaurantSystem, IModSystem
    {
        private EntityQuery _sellable;
        private readonly Dictionary<int, bool> _isDispenser = new Dictionary<int, bool>();

        protected override void Initialise()
        {
            base.Initialise();
            _sellable = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CAppliance) },
                None = new ComponentType[] { typeof(CUnsellableAppliance), typeof(CFtfDispenserChecked) },
            });
        }

        protected override void OnUpdate()
        {
            if (_sellable.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> entities = _sellable.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                int id = EntityManager.GetComponentData<CAppliance>(e).ID;
                if (!_isDispenser.TryGetValue(id, out bool dispenser))
                {
                    dispenser = ShopRules.Judge(id, out _) == ShopVerdict.Reskin;
                    _isDispenser[id] = dispenser;
                }
                if (!dispenser)
                {
                    // Checked once: the query skips it from now on.
                    EntityManager.AddComponent<CFtfDispenserChecked>(e);
                    continue;
                }
                {
                    EntityManager.AddComponent<CUnsellableAppliance>(e);
                    Vector3 p = Has<CPosition>(e) ? EntityManager.GetComponentData<CPosition>(e).Position : Vector3.zero;
                    Debug.Log($"[FTF] To-go dispenser at ({p.x:0},{p.z:0}) is now required: it can't be put down where the day would clear it");
                }
            }
        }
    }
}

namespace FoodTruckFrenzy.Economy
{
    // On an appliance KeepDispensersRequired has found not to be a to-go dispenser, so it is not looked at again.
    public struct CFtfDispenserChecked : Unity.Entities.IComponentData, KitchenMods.IModComponent
    {
    }
}
