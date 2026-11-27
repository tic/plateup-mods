using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Lets conveyors and grabbers stack plates onto a Plate Return, the way players can. Vanilla PushItems only pushes
    // into an empty CItemHolder, so it handles the first item on an empty return; this system handles the rest: a
    // pusher holding a plate, facing a return whose top slot is occupied and which PlateReturnRules.CanAccept, moves
    // the plate into the return's storage after the pusher's usual Delay.
    // Runs after PushItems and keeps its own timer, since PushItems resets a pusher's Progress when its target is busy.
    [UpdateAfter(typeof(PushItems))]
    [UpdateBefore(typeof(GrabItems))]
    public class PushPlatesIntoPlateReturn : GameSystemBase, IModSystem
    {
        private EntityQuery Pushers;
        private EntityQuery Couriers;
        private readonly Dictionary<Entity, float> Progress = new Dictionary<Entity, float>();

        protected override void Initialise()
        {
            base.Initialise();
            Pushers = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadWrite<CConveyCooldown>(),
                    ComponentType.ReadOnly<CConveyPushItems>(),
                    ComponentType.ReadWrite<CItemHolder>(),
                    ComponentType.ReadOnly<CPosition>(),
                },
                None = new[] { ComponentType.ReadOnly<CDisableAutomation>() },
            });
            Couriers = GetEntityQuery(ComponentType.ReadOnly<CPlateReturnCourier>());
            RequireForUpdate(Pushers);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.PlateReturn))
            {
                return;
            }

            float dt = Time.DeltaTime * (HasStatus(RestaurantStatus.HalloweenTrickSlowConveyors) ? 0.5f : 1f);
            using NativeArray<Entity> pushers = Pushers.ToEntityArray(Allocator.Temp);
            foreach (Entity pusher in pushers)
            {
                if (!TryGetTarget(pusher, out Entity plateReturn, out Entity plate))
                {
                    Progress.Remove(pusher);
                    continue;
                }

                CConveyPushItems push = EntityManager.GetComponentData<CConveyPushItems>(pusher);
                Progress.TryGetValue(pusher, out float progress);
                progress += dt;
                if (progress < push.Delay)
                {
                    Progress[pusher] = progress;
                    continue;
                }

                Progress.Remove(pusher);
                MovePlate(pusher, plate, plateReturn);
            }
        }

        // A ready pusher holding a plate, facing a placed Plate Return with an occupied top slot that will take it.
        private bool TryGetTarget(Entity pusher, out Entity plateReturn, out Entity plate)
        {
            plateReturn = Entity.Null;
            plate = EntityManager.GetComponentData<CItemHolder>(pusher).HeldItem;
            CConveyPushItems push = EntityManager.GetComponentData<CConveyPushItems>(pusher);
            if (!push.Push || push.State == CConveyPushItems.ConveyState.Grab
                || EntityManager.GetComponentData<CConveyCooldown>(pusher).Remaining > 0f
                || !Require(plate, out CItem item) || !PlateReturnRules.IsAcceptedPlate(item.ID))
            {
                return false;
            }

            // Same target tile as PushItems: the pusher's facing (or rotatable target), flipped if reversed.
            CPosition position = EntityManager.GetComponentData<CPosition>(pusher);
            Orientation orientation = Orientation.Up;
            if (Require(pusher, out CConveyPushRotatable rotatable) && rotatable.Target != Orientation.Null)
            {
                orientation = rotatable.Target;
            }
            Vector3 offset = position.Rotation.RotateOrientation(orientation).ToOffset() * (push.Reversed ? -1 : 1);
            Vector3 tile = position.Position + offset;
            if (!TileManager.CanReach(position.Position, tile))
            {
                return false;
            }

            Entity occupant = TileManager.GetOccupant(tile);
            if (!PlateReturnRules.IsPlacedReturn(EntityManager, occupant)
                || Has<CPreventItemTransfer>(occupant)
                || !Require(occupant, out CItemHolder top) || !PlateReturnRules.IsLive(EntityManager, top.HeldItem)
                || !PlateReturnRules.CanAccept(EntityManager, Couriers, occupant, item.ID))
            {
                return false;
            }
            plateReturn = occupant;
            return true;
        }

        private void MovePlate(Entity pusher, Entity plate, Entity plateReturn)
        {
            EntityManager.SetComponentData(pusher, new CItemHolder());
            if (Has<CHeldBy>(plate))
            {
                EntityManager.RemoveComponent<CHeldBy>(plate);
            }
            SetOrAdd(plate, new CStoredBy { Storage = plateReturn });
            EntityManager.GetBuffer<CItemStored>(plateReturn).Add(new CItemStored { StoredItem = plate });

            CConveyCooldown cooldown = EntityManager.GetComponentData<CConveyCooldown>(pusher);
            cooldown.Remaining = cooldown.Total;
            EntityManager.SetComponentData(pusher, cooldown);
            Debug.Log($"[PlateReturn] Pusher {pusher.Index} stacked a plate onto return {plateReturn.Index}");
        }

        private void SetOrAdd<T>(Entity e, T component) where T : struct, IComponentData
        {
            if (EntityManager.HasComponent<T>(e))
            {
                EntityManager.SetComponentData(e, component);
            }
            else
            {
                EntityManager.AddComponentData(e, component);
            }
        }
    }
}
