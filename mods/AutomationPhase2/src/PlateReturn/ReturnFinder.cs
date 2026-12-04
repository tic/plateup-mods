using System.Collections.Generic;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace AutomationPhase2.PlateReturn
{
    // Picks the Plate Return a customer walks to: the closest by navmesh path length (any room) that has at least
    // the number of free slots the customer needs, standing on one of its access tiles.
    public static class ReturnFinder
    {
        public static bool TryFind(EntityManager em, EntityQuery plateReturns, EntityQuery couriers, Vector3 origin, int slots,
            out Entity best, out Vector3 bestTarget)
        {
            best = Entity.Null;
            bestTarget = default;
            float bestDistance = float.MaxValue;

            // Seated customers can sit just off the navmesh, so search generously for the start point.
            bool haveOrigin = NavMesh.SamplePosition(origin, out NavMeshHit originHit, 2f, NavMesh.AllAreas);
            NavMeshPath path = new NavMeshPath();

            using NativeArray<Entity> returns = plateReturns.ToEntityArray(Allocator.Temp);
            foreach (Entity plateReturn in returns)
            {
                if (PlateReturnRules.FreeSlots(em, couriers, plateReturn) < slots)
                {
                    continue;
                }

                CPosition position = em.GetComponentData<CPosition>(plateReturn);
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
