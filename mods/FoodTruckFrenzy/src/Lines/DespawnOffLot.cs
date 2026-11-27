using FoodTruckFrenzy.Lot;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lines
{
    // Where leaving customers disappear in a match. Vanilla DespawnCustomerGroups (DestructionGroup) destroys a
    // CGroupLeaving group once every member is outside a fixed box, Bounds(Vector3.zero, (20, 10, 20)), i.e. |x| or
    // |z| > 10, which on the FTF lot is the middle of the customer area. In a match vanilla's system is skipped (prefix
    // below) and this one destroys a leaving group once every member is more than DespawnMargin outside what the match
    // camera shows on the widest screen planned for (MatchCamera.ScreenRect, from the lot's camera bound markers), so leavers visibly walk off the screen
    // first. The west edge is never further out than LeaveX: leavers walk to vanilla's leave point (-30, 0, front door
    // z - 1) (CustomerView: CCustomerLeaving), at the edge of the restaurant navmesh, so they always cross it. On the
    // 4-truck lot that edge is at most about a tile past the screen edge. Only CGroupLeaving groups are looked at, like
    // vanilla: customers arriving from the spawn (FtfLot.CustomerSpawn, off screen to the west) or waiting in a line are
    // never touched. A leaver stuck on the lot is put on the leave point by WindowWatchdogs after LeaveTimeoutSeconds, so
    // nothing holds the day open (vanilla AdvanceTime waits for zero CCustomerGroup). Destruction goes through the same
    // command buffer as vanilla's (ECB.DestructionGroup).
    [UpdateInGroup(typeof(DestructionGroup))]
    public class DespawnOffLot : RestaurantSystem, IModSystem
    {
        private const float DespawnMargin = 1f;
        private const float LeaveX = -29.5f;

        private EntityQuery _leaving;

        protected override void Initialise()
        {
            base.Initialise();
            _leaving = GetEntityQuery(typeof(CGroupLeaving), typeof(CGroupMember));
        }

        protected override void OnUpdate()
        {
            if (_leaving.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            // What the match camera shows, plus the margin; never further west than LeaveX, so leavers walking to vanilla's
            // leave point (-30, front door z - 1) always cross it.
            MatchCamera.ScreenRect(lot, MatchCamera.PlanningAspect(), out float minX, out float maxX, out _, out _);
            MatchCamera.ScreenRect(lot, MatchCamera.NarrowestAspect, out _, out _, out float minZ, out float maxZ);
            // The rectangle from the markers is smaller than what a 16:9 screen really shows (on the 2-truck lot the screen reaches
            // about 3 tiles further west, seen in game), so the west line is never nearer than where arrivals appear
            // (FtfLot.CustomerSpawn), which was off screen in game for 2 and 4 trucks.
            minX = Mathf.Max(Mathf.Min(minX - DespawnMargin, lot.CustomerSpawn.x), LeaveX);
            maxX += DespawnMargin;
            minZ -= DespawnMargin;
            maxZ += DespawnMargin;
            EntityCommandBuffer ecb = GetCommandBuffer(ECB.DestructionGroup);
            using NativeArray<Entity> groups = _leaving.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
                bool onLot = false;
                for (int i = 0; i < members.Length && !onLot; i++)
                {
                    Entity m = members[i].Customer;
                    if (EntityManager.HasComponent<CPosition>(m))
                    {
                        Vector3 p = EntityManager.GetComponentData<CPosition>(m).Position;
                        onLot = p.x > minX && p.x < maxX && p.z > minZ && p.z < maxZ;
                    }
                }
                if (onLot)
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

    // Skips vanilla DespawnCustomerGroups during an FTF match (host; clients don't run it), so DespawnOffLot decides.
    [HarmonyPatch(typeof(DespawnCustomerGroups), "OnUpdate")]
    public static class SkipVanillaDespawnInMatch
    {
        private static bool _logged;

        public static bool Prefix(DespawnCustomerGroups __instance)
        {
            if (!FTFFeatures.IsMatch(__instance.EntityManager))
            {
                return true;
            }
            if (!_logged)
            {
                _logged = true;
                Debug.Log("[FTF] Vanilla DespawnCustomerGroups skipped in the match; leaving customers despawn off the lot (DespawnOffLot)");
            }
            return false;
        }
    }
}
