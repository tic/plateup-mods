using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Runs just before the vanilla GroupHandleStartLeaving, while the group still has its CAssignedTable.
    // If some member can reach a Plate Return with a free slot, the group gets a CPlateReturnTrip and remembers its
    // table. RunPlateReturnTrips then waits for the table's plates (which mostly appear after this point), shares them
    // out and sends members to returns with enough room. Otherwise the group leaves as normal.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateBefore(typeof(GroupHandleStartLeaving))]
    public class SendGroupsToPlateReturn : GameSystemBase, IModSystem
    {
        private EntityQuery LeavingGroups;
        private EntityQuery PlateReturns;
        private EntityQuery Couriers;

        protected override void Initialise()
        {
            base.Initialise();
            LeavingGroups = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<CGroupStartLeaving>(),
                    ComponentType.ReadOnly<CGroupMember>(),
                    ComponentType.ReadOnly<CAssignedTable>(),
                },
                None = new[] { ComponentType.ReadOnly<CPlateReturnTrip>() },
            });
            PlateReturns = PlateReturnQueries.PlacedReturns(this);
            Couriers = GetEntityQuery(ComponentType.ReadOnly<CPlateReturnCourier>());
            RequireForUpdate(LeavingGroups);
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.PlateReturn))
            {
                return;
            }

            if (PlateReturns.CalculateEntityCount() == 0)
            {
                return;
            }

            using NativeArray<Entity> groups = LeavingGroups.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                TrySend(group);
            }
        }

        private void TrySend(Entity group)
        {
            Entity table = EntityManager.GetComponentData<CAssignedTable>(group).Table;
            if (table == Entity.Null || !EntityManager.HasComponent<CTableSetParts>(table))
            {
                return;
            }

            List<Entity> members = new List<Entity>();
            foreach (CGroupMember member in EntityManager.GetBuffer<CGroupMember>(group))
            {
                members.Add(member.Customer);
            }
            if (members.Count == 0)
            {
                return;
            }

            Debug.Log($"[PlateReturn] Group {group.Index} leaving; {TablePlates.Describe(EntityManager, table)}");

            // Only hold the group back if someone could return at least one plate; the exact choice (which needs to
            // know each member's plate count) is made once the plates are on the table.
            bool any = false;
            foreach (Entity customer in members)
            {
                Vector3 origin = EntityManager.GetComponentData<CPosition>(customer).Position;
                if (ReturnFinder.TryFind(EntityManager, PlateReturns, Couriers, origin, 1, out _, out _))
                {
                    any = true;
                    break;
                }
            }
            if (!any)
            {
                Debug.Log($"[PlateReturn] Group {group.Index}: no reachable Plate Return with space");
                return;
            }

            EntityManager.AddComponentData(group, new CPlateReturnTrip
            {
                Table = table,
                LeftoversRoll = !GroupHasLeftoversBag(members) && HasStatus(RestaurantStatus.LeaveExtendedDirt),
            });
        }

        private bool GroupHasLeftoversBag(List<Entity> members)
        {
            foreach (Entity member in members)
            {
                if (Has<CCustomerHasLeftoversBag>(member))
                {
                    return true;
                }
            }
            return false;
        }
    }

    public static class PlateReturnQueries
    {
        // Placed Plate Returns (not ghosts or blueprints) with a position and storage.
        public static EntityQuery PlacedReturns(ComponentSystemBase system)
        {
            return system.EntityManager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<CPlateReturn>(),
                    ComponentType.ReadOnly<CPosition>(),
                    ComponentType.ReadOnly<CItemStored>(),
                },
                None = new[]
                {
                    ComponentType.ReadOnly<CApplianceGhost>(),
                    ComponentType.ReadOnly<CApplianceBlueprint>(),
                },
            });
        }
    }
}
