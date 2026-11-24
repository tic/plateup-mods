using System.Collections.Generic;
using System.Reflection;
using Kitchen;
using ModCommon;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.GarbageDisposal
{
    public static class DisposalRules
    {
        public const int Capacity = 4;

        public static int ScrapsId => Mod.FoodScrapsItem?.ID ?? 0;

        public static bool IsLive(EntityManager em, Entity item) => item != Entity.Null && em.Exists(item);

        public static bool IsPlacedDisposal(EntityManager em, Entity e) => ModUtil.IsPlaced(em, e) && em.HasComponent<CGarbageDisposal>(e);

        public static int Count(EntityManager em, Entity disposal)
        {
            int count = 0;
            if (em.HasComponent<CItemHolder>(disposal) && IsLive(em, em.GetComponentData<CItemHolder>(disposal).HeldItem))
            {
                count++;
            }
            if (em.HasComponent<CItemStored>(disposal))
            {
                foreach (CItemStored entry in em.GetBuffer<CItemStored>(disposal))
                {
                    if (IsLive(em, entry.StoredItem))
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        public static int FreeSlots(EntityManager em, Entity disposal) => Capacity - Count(em, disposal);

        // The first disposal next to the sink with room, clockwise from up (Coverage.Neighbours' order).
        public static Entity FirstWithRoom(EntityManager em, TileManager tiles, CPosition sink)
        {
            foreach (Entity e in Coverage.Neighbours(tiles, sink))
            {
                if (IsPlacedDisposal(em, e) && FreeSlots(em, e) > 0)
                {
                    return e;
                }
            }
            return Entity.Null;
        }

        public static bool AnyNextTo(EntityManager em, TileManager tiles, CPosition sink)
        {
            foreach (Entity e in Coverage.Neighbours(tiles, sink))
            {
                if (IsPlacedDisposal(em, e))
                {
                    return true;
                }
            }
            return false;
        }

        // Puts a loose item (no holder, no storage) into a disposal: the top slot if it's free, otherwise the stack.
        public static void Insert(EntityManager em, Entity disposal, Entity item)
        {
            CItemHolder holder = em.GetComponentData<CItemHolder>(disposal);
            if (!IsLive(em, holder.HeldItem))
            {
                em.SetComponentData(disposal, new CItemHolder { HeldItem = item });
                SetOrAdd(em, item, new CHeldBy { Holder = disposal });
                return;
            }
            em.GetBuffer<CItemStored>(disposal).Add(new CItemStored { StoredItem = item });
            SetOrAdd(em, item, new CStoredBy { Storage = disposal });
        }

        public static void SetOrAdd<T>(EntityManager em, Entity e, T component) where T : struct, IComponentData
        {
            if (em.HasComponent<T>(e))
            {
                em.SetComponentData(e, component);
            }
            else
            {
                em.AddComponentData(e, component);
            }
        }

        // ResolveTransfers builds its acceptor lookup before mod systems exist (see docs/GAME_INTERNALS.md).
        public static void RegisterWithResolver(World world, TransferAcceptSystem system)
        {
            ResolveTransfers resolver = world.GetExistingSystem<ResolveTransfers>();
            if (resolver == null)
            {
                return;
            }
            FieldInfo field = typeof(ResolveTransfers).GetField("AcceptTransfers", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(resolver) is Dictionary<SystemReference, IAcceptTransfers> acceptors && !acceptors.ContainsKey(system))
            {
                acceptors[system] = system;
                Debug.Log($"[AP2] Registered {system.GetType().Name} with ResolveTransfers");
            }
        }
    }
}
