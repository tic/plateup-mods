using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Runs a group's CPlateReturnTrip in two phases.
    // 1. For PlateReturnRules.CollectWindow seconds the members stay at the table (no CCustomerLeaving, no
    //    CMoveToLocation) while the last course's plates appear.
    // 2. The table's plates are shared out, up to PlateReturnRules.MaxCarry per member, as evenly as possible. Each
    //    member with plates, in turn, takes the closest reachable Plate Return with at least that many free slots
    //    (counting slots tablemates just claimed), picks the plates up and walks there as a CPlateReturnCourier. A member
    //    without plates, or without a return with enough room, leaves as normal and their share stays on the table.
    // CustomerView sends customers with CCustomerLeaving to the front door, so couriers get a CMoveToLocation pointing
    // at their return instead until they deliver (or give up after PlateReturnRules.TripTimeout).
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateAfter(typeof(GroupHandleStartLeaving))]
    public class RunPlateReturnTrips : GameSystemBase, IModSystem
    {
        private EntityQuery TripGroups;
        private EntityQuery PlateReturns;
        private EntityQuery Couriers;

        protected override void Initialise()
        {
            base.Initialise();
            // CGroupLeaving is added by GroupHandleStartLeaving's command buffer, together with each member's
            // CCustomerLeaving, so requiring it guarantees we act after vanilla has finished its leaving setup.
            TripGroups = GetEntityQuery(
                ComponentType.ReadWrite<CPlateReturnTrip>(),
                ComponentType.ReadOnly<CGroupMember>(),
                ComponentType.ReadOnly<CGroupLeaving>());
            PlateReturns = PlateReturnQueries.PlacedReturns(this);
            Couriers = GetEntityQuery(ComponentType.ReadOnly<CPlateReturnCourier>());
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
            List<Entity> members = new List<Entity>();
            foreach (CGroupMember member in EntityManager.GetBuffer<CGroupMember>(group))
            {
                members.Add(member.Customer);
            }

            if (!trip.Decided)
            {
                foreach (Entity customer in members)
                {
                    Hold(customer);
                }
                trip.CollectTime += dt;
                if (trip.CollectTime < PlateReturnRules.CollectWindow)
                {
                    EntityManager.SetComponentData(group, trip);
                    return;
                }
                trip.Decided = true;
                if (Decide(group, trip, members) == 0)
                {
                    EntityManager.RemoveComponent<CPlateReturnTrip>(group);
                    return;
                }
            }

            trip.Elapsed += dt;
            bool timedOut = trip.Elapsed >= PlateReturnRules.TripTimeout;
            int remaining = 0;
            foreach (Entity customer in members)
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
                if (arrived || timedOut)
                {
                    Debug.Log($"[PlateReturn] Customer {customer.Index} delivering {courier.Count} plate(s) to return {courier.Return.Index}: arrived={arrived}, elapsed={trip.Elapsed:F1}s");
                    Deposit(courier.Return, courier.ItemID);
                    if (courier.Count > 1)
                    {
                        Deposit(courier.Return, courier.ItemID2);
                    }
                    SendOut(customer);
                    continue;
                }
                remaining++;
            }

            if (remaining == 0)
            {
                EntityManager.RemoveComponent<CPlateReturnTrip>(group);
                return;
            }
            EntityManager.SetComponentData(group, trip);
        }

        // Keeps a member where they are (seated) until the plates are shared out.
        private void Hold(Entity customer)
        {
            if (Has<CCustomerLeaving>(customer))
            {
                EntityManager.RemoveComponent<CCustomerLeaving>(customer);
            }
            if (Has<CMoveToLocation>(customer))
            {
                EntityManager.RemoveComponent<CMoveToLocation>(customer);
            }
        }

        // Shares the table's plates out and sends members with plates to a return with room for all of them.
        // Returns the number of couriers.
        private int Decide(Entity group, CPlateReturnTrip trip, List<Entity> members)
        {
            Debug.Log($"[PlateReturn] Group {group.Index} finished collecting; {TablePlates.Describe(EntityManager, trip.Table)}");
            List<TablePlates.Plate> plates = TablePlates.Find(EntityManager, trip.Table, trip.LeftoversRoll);
            int shared = Mathf.Min(plates.Count, members.Count * PlateReturnRules.MaxCarry);
            int next = 0;
            int couriers = 0;
            for (int i = 0; i < members.Count; i++)
            {
                Entity customer = members[i];
                int share = Share(shared, members.Count, i);
                if (share == 0)
                {
                    Debug.Log($"[PlateReturn] Customer {customer.Index} has no plate; leaving");
                    SendOut(customer);
                    continue;
                }
                Vector3 origin = EntityManager.GetComponentData<CPosition>(customer).Position;
                if (!ReturnFinder.TryFind(EntityManager, PlateReturns, Couriers, origin, share, out Entity plateReturn, out Vector3 target))
                {
                    Debug.Log($"[PlateReturn] Group {group.Index} customer {customer.Index}: no reachable Plate Return with {share} free slot(s); plates stay on the table");
                    next += share;
                    SendOut(customer);
                    continue;
                }

                CPlateReturnCourier courier = new CPlateReturnCourier { Return = plateReturn, Target = target, Count = share };
                for (int k = 0; k < share; k++)
                {
                    TablePlates.Plate plate = plates[next++];
                    TablePlates.Remove(EntityManager, plate);
                    if (k == 0)
                    {
                        courier.ItemID = plate.ItemID;
                    }
                    else
                    {
                        courier.ItemID2 = plate.ItemID;
                    }
                }
                // Adding the component is a structural change, so the Couriers query (and with it FreeSlots) counts
                // this claim when the next member looks for a return.
                EntityManager.AddComponentData(customer, courier);
                Debug.Log($"[PlateReturn] Group {group.Index} customer {customer.Index} picked up {share} plate(s) ({courier.ItemID},{courier.ItemID2}) for return {plateReturn.Index}, walking to {target}");
                StartWalking(customer, courier);
                couriers++;
            }
            return couriers;
        }

        // Member `index`'s share of `plates` spread as evenly as possible over `members` (earlier members get the extras).
        public static int Share(int plates, int members, int index)
        {
            return (plates / members) + (index < plates % members ? 1 : 0);
        }

        private void StartWalking(Entity customer, CPlateReturnCourier courier)
        {
            Vector3 facing = EntityManager.GetComponentData<CPosition>(courier.Return).Position;
            SetOrAdd(customer, new CMoveToLocation
            {
                Location = courier.Target,
                DesiredFacing = facing,
                StoppingDistance = 0.1f,
            });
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
