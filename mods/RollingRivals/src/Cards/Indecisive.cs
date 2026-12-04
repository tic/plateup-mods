using Kitchen;
using KitchenMods;
using RollingRivals.Match;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Cards
{
    // On an RR window customer whose ordering time this choice was already scaled (removed when it stops choosing, so a
    // customer that transfers and is seated at another window is scaled again).
    public struct CRrOrderTimeScaled : IComponentData, IModComponent
    {
    }

    // Indecisive (easy): customers take 10% longer to order, per copy (RrCardEffects.OrderTimeFactor). "Ordering" is
    // vanilla's thinking time: a seated group gets CGroupChoosingOrder, and the frame GroupHandleChoosingOrder picks the
    // course it sets HasSelectedCourse and RemainingTime = CCustomerSettings.Patience.Thinking (3 s by default, randomised
    // per group by CRandomisedWaitTimes); when it runs out the group is ready to order and the window bar starts. This
    // runs right after that system and multiplies RemainingTime once per choice. Host only; a no-op with the factor at 1.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateAfter(typeof(GroupHandleChoosingOrder))]
    public class IndecisiveOrdering : GameSystemBase, IModSystem
    {
        // For tests: the last scaled choice's vanilla and scaled seconds, and how many were scaled.
        public static float LastBase { get; private set; } = -1f;
        public static float LastScaled { get; private set; } = -1f;
        public static int Count { get; private set; }

        private EntityQuery _choosing;
        private EntityQuery _done;

        protected override void Initialise()
        {
            base.Initialise();
            _choosing = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CGroupChoosingOrder) },
                None = new ComponentType[] { typeof(CRrOrderTimeScaled) },
            });
            _done = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrOrderTimeScaled) },
                None = new ComponentType[] { typeof(CGroupChoosingOrder) },
            });
        }

        protected override void OnUpdate()
        {
            if (!_done.IsEmpty)
            {
                EntityManager.RemoveComponent<CRrOrderTimeScaled>(_done);
            }
            float factor = RrCardEffects.OrderTimeFactor;
            if (_choosing.IsEmpty || Mathf.Approximately(factor, 1f) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> groups = _choosing.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                CGroupChoosingOrder choosing = EntityManager.GetComponentData<CGroupChoosingOrder>(group);
                if (!choosing.HasSelectedCourse)
                {
                    continue;
                }
                LastBase = choosing.RemainingTime;
                choosing.RemainingTime *= factor;
                LastScaled = choosing.RemainingTime;
                Count++;
                EntityManager.SetComponentData(group, choosing);
                EntityManager.AddComponent<CRrOrderTimeScaled>(group);
            }
        }
    }
}
