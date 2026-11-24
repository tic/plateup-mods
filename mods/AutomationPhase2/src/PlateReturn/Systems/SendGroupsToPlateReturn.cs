using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace AutomationPhase2.PlateReturn
{
    // Runs just before the vanilla GroupHandleStartLeaving, while the group still has its CAssignedTable.
    // Each member, in turn, claims one slot on the closest reachable Plate Return that still has space (counting
    // slots tablemates just claimed) and becomes a CPlateReturnCourier. Members who find no slot leave as normal.
    // RunPlateReturnTrips then collects the table's plates (which mostly appear after this point) and walks them over.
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
            PlateReturns = GetEntityQuery(new EntityQueryDesc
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
            bool leftoversRoll = !GroupHasLeftoversBag(members) && HasStatus(RestaurantStatus.LeaveExtendedDirt);

            Debug.Log($"[PlateReturn] Group {group.Index} leaving; {TablePlates.Describe(EntityManager, table)}");

            // Adding CPlateReturnCourier is a structural change, so the Couriers query (and with it FreeSlots)
            // already counts each claim when the next member looks for a slot.
            int couriers = 0;
            foreach (Entity customer in members)
            {
                Vector3 origin = EntityManager.GetComponentData<CPosition>(customer).Position;
                if (!TryFindReturn(origin, out Entity plateReturn, out Vector3 target))
                {
                    Debug.Log($"[PlateReturn] Group {group.Index} customer {customer.Index}: no reachable Plate Return with space");
                    continue;
                }
                Debug.Log($"[PlateReturn] Group {group.Index} customer {customer.Index} claims a slot on return {plateReturn.Index}, walking to {target}");
                EntityManager.AddComponentData(customer, new CPlateReturnCourier
                {
                    Return = plateReturn,
                    Target = target,
                });
                couriers++;
            }

            if (couriers > 0)
            {
                EntityManager.AddComponentData(group, new CPlateReturnTrip
                {
                    Table = table,
                    LeftoversRoll = leftoversRoll,
                });
            }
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

        // Closest (by walking distance) Plate Return with a free slot that customers can path to.
        private bool TryFindReturn(Vector3 origin, out Entity best, out Vector3 bestTarget)
        {
            best = Entity.Null;
            bestTarget = default;
            float bestDistance = float.MaxValue;

            // Seated customers can sit just off the navmesh, so search generously for the start point.
            bool haveOrigin = NavMesh.SamplePosition(origin, out NavMeshHit originHit, 2f, NavMesh.AllAreas);
            NavMeshPath path = new NavMeshPath();

            using NativeArray<Entity> returns = PlateReturns.ToEntityArray(Allocator.Temp);
            foreach (Entity plateReturn in returns)
            {
                if (PlateReturnRules.FreeSlots(EntityManager, Couriers, plateReturn) <= 0)
                {
                    continue;
                }

                CPosition position = EntityManager.GetComponentData<CPosition>(plateReturn);
                foreach (Vector3 access in AccessTiles(position))
                {
                    Vector3 target = access;
                    float distance;
                    if (haveOrigin)
                    {
                        // The sampled point must land on the access tile itself, not snap to a neighbouring tile.
                        if (!NavMesh.SamplePosition(access, out NavMeshHit accessHit, 0.45f, NavMesh.AllAreas)
                            || !NavMesh.CalculatePath(originHit.position, accessHit.position, NavMesh.AllAreas, path)
                            || path.status != NavMeshPathStatus.PathComplete)
                        {
                            continue;
                        }
                        target = accessHit.position;
                        distance = PathLength(path);
                    }
                    else
                    {
                        // No navmesh information available; fall back to straight-line distance and rely on the trip timeout.
                        distance = Vector3.Distance(origin, access);
                    }

                    if (distance < bestDistance)
                    {
                        best = plateReturn;
                        bestTarget = target;
                        bestDistance = distance;
                    }
                }
            }
            return best != Entity.Null;
        }

        // Tiles customers can stand on to use the return. The cloned Workstation's cabinet doors face the
        // appliance's backward direction, so that side is listed first; the others cover returns placed against walls.
        private static IEnumerable<Vector3> AccessTiles(CPosition position)
        {
            yield return position.BackwardPosition;
            yield return position.Position + position.Right(1f);
            yield return position.Position + position.Right(-1f);
            yield return position.ForwardPosition;
        }

        private static float PathLength(NavMeshPath path)
        {
            float length = 0f;
            Vector3[] corners = path.corners;
            for (int i = 1; i < corners.Length; i++)
            {
                length += Vector3.Distance(corners[i - 1], corners[i]);
            }
            return length;
        }
    }
}
