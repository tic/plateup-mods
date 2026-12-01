using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace XLRestaurants.XL
{
    // Vanilla DespawnCustomerGroups (DestructionGroup) destroys a CGroupLeaving group once every member is outside a
    // fixed box around the origin, |x| or |z| > 10. That box fits a vanilla restaurant, but an XL floor is twice as long
    // and wide, so leaving customers at outer tables vanished on the spot, and AP2 Plate Return couriers were destroyed
    // before collecting or delivering their plate. In an XL run vanilla's system is skipped (prefix below) and this one
    // uses the larger of vanilla's box and the layout's CBounds plus Margin. Destruction goes through the same command
    // buffer as vanilla's (ECB.DestructionGroup).
    [UpdateInGroup(typeof(DestructionGroup))]
    public class XLDespawnCustomerGroups : RestaurantSystem, IModSystem
    {
        private const float VanillaHalfSize = 10f;
        private const float Margin = 2f;

        private EntityQuery _leaving;
        private EntityQuery _layout;

        protected override void Initialise()
        {
            base.Initialise();
            _leaving = GetEntityQuery(typeof(CGroupLeaving), typeof(CGroupMember));
            _layout = GetEntityQuery(ComponentType.ReadOnly<SLayout>(), ComponentType.ReadOnly<CBounds>());
        }

        protected override void OnUpdate()
        {
            if (_leaving.IsEmpty || !XLLayouts.IsXLRun(EntityManager))
            {
                return;
            }
            float minX = -VanillaHalfSize, maxX = VanillaHalfSize, minZ = -VanillaHalfSize, maxZ = VanillaHalfSize;
            if (!_layout.IsEmpty)
            {
                Bounds b = _layout.GetSingleton<CBounds>().Bounds;
                minX = Mathf.Min(minX, b.min.x - Margin);
                maxX = Mathf.Max(maxX, b.max.x + Margin);
                minZ = Mathf.Min(minZ, b.min.z - Margin);
                maxZ = Mathf.Max(maxZ, b.max.z + Margin);
            }
            EntityCommandBuffer ecb = GetCommandBuffer(ECB.DestructionGroup);
            using NativeArray<Entity> groups = _leaving.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
                bool inside = false;
                for (int i = 0; i < members.Length && !inside; i++)
                {
                    Entity m = members[i].Customer;
                    if (EntityManager.HasComponent<CPosition>(m))
                    {
                        Vector3 p = EntityManager.GetComponentData<CPosition>(m).Position;
                        inside = p.x > minX && p.x < maxX && p.z > minZ && p.z < maxZ;
                    }
                }
                if (inside)
                {
                    continue;
                }
                ecb.DestroyEntity(group);
                for (int i = 0; i < members.Length; i++)
                {
                    ecb.DestroyEntity(members[i].Customer);
                }
            }
        }
    }

    // Skips vanilla DespawnCustomerGroups in an XL run (host; clients don't run it), so XLDespawnCustomerGroups decides.
    [HarmonyPatch(typeof(DespawnCustomerGroups), "OnUpdate")]
    public static class SkipVanillaDespawnInXL
    {
        public static bool Prefix(DespawnCustomerGroups __instance)
        {
            return !XLLayouts.IsXLRun(__instance.EntityManager);
        }
    }
}
