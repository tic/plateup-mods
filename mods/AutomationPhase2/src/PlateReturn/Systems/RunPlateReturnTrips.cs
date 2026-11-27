using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Walks each CPlateReturnCourier to its own Plate Return, drops off its one plate, then lets that customer leave.
    // CustomerView sends customers with CCustomerLeaving to the front door, so couriers get a CMoveToLocation pointing
    // at their return instead until they deliver (or give up after PlateReturnRules.TripTimeout). Tablemates without
    // a courier slot keep vanilla's CCustomerLeaving and walk straight out.
    // For the first PlateReturnRules.CollectWindow seconds it also hands plates appearing on the table to couriers.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateAfter(typeof(GroupHandleStartLeaving))]
    public class RunPlateReturnTrips : GameSystemBase, IModSystem
    {
        private EntityQuery TripGroups;

        protected override void Initialise()
        {
            base.Initialise();
            // CGroupLeaving is added by GroupHandleStartLeaving's command buffer, together with each member's
            // CCustomerLeaving, so requiring it guarantees we act after vanilla has finished its leaving setup.
            TripGroups = GetEntityQuery(
                ComponentType.ReadWrite<CPlateReturnTrip>(),
                ComponentType.ReadOnly<CGroupMember>(),
                ComponentType.ReadOnly<CGroupLeaving>());
            RequireForUpdate(TripGroups);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.PlateReturn))
            {
                return;
            }

            float dt = Time.DeltaTime;
            using NativeArray<Entity> groups = TripGroups.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                UpdateTrip(group, dt);
            }
        }

        private void UpdateTrip(Entity group, float dt)
        {
            CPlateReturnTrip trip = EntityManager.GetComponentData<CPlateReturnTrip>(group);
            List<Entity> couriers = new List<Entity>();
            foreach (CGroupMember member in EntityManager.GetBuffer<CGroupMember>(group))
            {
                if (Has<CPlateReturnCourier>(member.Customer))
                {
                    couriers.Add(member.Customer);
                }
            }

            if (!trip.Started)
            {
                foreach (Entity customer in couriers)
                {
                    StartWalking(customer);
                }
                trip.Started = true;
            }

            bool collecting = trip.CollectTime < PlateReturnRules.CollectWindow;
            if (collecting)
            {
                Collect(group, trip, couriers);
                trip.CollectTime += dt;
                if (trip.CollectTime >= PlateReturnRules.CollectWindow)
                {
                    collecting = false;
                    Debug.Log($"[PlateReturn] Group {group.Index} finished collecting; {TablePlates.Describe(EntityManager, trip.Table)}");
                    // Couriers who never got a plate give their slot back and leave.
                    foreach (Entity customer in couriers)
                    {
                        if (EntityManager.GetComponentData<CPlateReturnCourier>(customer).ItemID == 0)
                        {
                            Debug.Log($"[PlateReturn] Customer {customer.Index} got no plate; leaving");
                            SendOut(customer);
                        }
                    }
                }
            }

            trip.Elapsed += dt;
            bool timedOut = trip.Elapsed >= PlateReturnRules.TripTimeout;
            int remaining = 0;
            foreach (Entity customer in couriers)
            {
                if (!Has<CPlateReturnCourier>(customer))
                {
                    continue;
                }
                CPlateReturnCourier courier = EntityManager.GetComponentData<CPlateReturnCourier>(customer);
                if (!PlateReturnRules.IsPlacedReturn(EntityManager, courier.Return))
                {
                    Debug.Log($"[PlateReturn] Customer {customer.Index}: return {courier.Return.Index} is gone; leaving");
                    SendOut(customer);
                    continue;
                }

                bool arrived = Vector3.Distance(EntityManager.GetComponentData<CPosition>(customer).Position, courier.Target) < PlateReturnRules.ArrivalDistance;
                if (!collecting && (arrived || timedOut))
                {
                    Debug.Log($"[PlateReturn] Customer {customer.Index} delivering to return {courier.Return.Index}: arrived={arrived}, elapsed={trip.Elapsed:F1}s");
                    Deposit(courier.Return, courier.ItemID);
                    SendOut(customer);
                    continue;
                }
                remaining++;
            }

            if (remaining == 0 && !collecting)
            {
                EntityManager.RemoveComponent<CPlateReturnTrip>(group);
                return;
            }
            EntityManager.SetComponentData(group, trip);
        }

        private void StartWalking(Entity customer)
        {
            CPlateReturnCourier courier = EntityManager.GetComponentData<CPlateReturnCourier>(customer);
            Vector3 facing = PlateReturnRules.IsPlacedReturn(EntityManager, courier.Return)
                ? EntityManager.GetComponentData<CPosition>(courier.Return).Position
                : courier.Target;
            if (Has<CCustomerLeaving>(customer))
            {
                EntityManager.RemoveComponent<CCustomerLeaving>(customer);
            }
            SetOrAdd(customer, new CMoveToLocation
            {
                Location = courier.Target,
                DesiredFacing = facing,
                StoppingDistance = 0.1f,
            });
        }

        // Hands plates found on the table to couriers that don't have one yet, one plate each.
        private void Collect(Entity group, CPlateReturnTrip trip, List<Entity> couriers)
        {
            List<Entity> waiting = couriers.FindAll(c => EntityManager.GetComponentData<CPlateReturnCourier>(c).ItemID == 0);
            if (waiting.Count == 0)
            {
                return;
            }
            List<TablePlates.Plate> plates = TablePlates.Find(EntityManager, trip.Table, trip.LeftoversRoll);
            for (int i = 0; i < plates.Count && i < waiting.Count; i++)
            {
                TablePlates.Remove(EntityManager, plates[i]);
                CPlateReturnCourier courier = EntityManager.GetComponentData<CPlateReturnCourier>(waiting[i]);
                courier.ItemID = plates[i].ItemID;
                EntityManager.SetComponentData(waiting[i], courier);
                Debug.Log($"[PlateReturn] Group {group.Index} customer {waiting[i].Index} picked up {courier.ItemID} for return {courier.Return.Index}");
            }
        }

        private void SendOut(Entity customer)
        {
            if (Has<CPlateReturnCourier>(customer))
            {
                EntityManager.RemoveComponent<CPlateReturnCourier>(customer);
            }
            if (Has<CMoveToLocation>(customer))
            {
                EntityManager.RemoveComponent<CMoveToLocation>(customer);
            }
            if (!Has<CCustomerLeaving>(customer))
            {
                EntityManager.AddComponent<CCustomerLeaving>(customer);
            }
        }

        // Mirrors how SpawnTableDirt puts dirty plates onto a table: create the item straight into storage. If the
        // held top slot is empty, UpdateForcedStackStorage moves it up from storage.
        private void Deposit(Entity plateReturn, int itemId)
        {
            if (PlateReturnRules.Items(EntityManager, plateReturn).Count >= PlateReturnRules.Capacity)
            {
                Debug.Log($"[PlateReturn] Return {plateReturn.Index} unexpectedly full; plate {itemId} dropped");
                return;
            }
            Entity item = EntityManager.CreateEntity();
            EntityManager.AddComponentData(item, new CCreateItem { ID = itemId });
            EntityManager.AddComponentData(item, new CStoredBy { Storage = plateReturn });
            EntityManager.GetBuffer<CItemStored>(plateReturn).Add(new CItemStored { StoredItem = item });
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
