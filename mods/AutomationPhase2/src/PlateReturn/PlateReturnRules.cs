using System.Collections.Generic;
using Kitchen;
using KitchenLib.References;
using Unity.Collections;
using Unity.Entities;

namespace AutomationPhase2.PlateReturn
{
    public static class PlateReturnRules
    {
        public const int Capacity = 4;

        // Customers give up walking to the return after this long and leave anyway.
        public const float TripTimeout = 20f;

        public const float ArrivalDistance = 0.6f;

        // The last course's dirty plates only appear on the table after the group starts leaving, so a group that may
        // return plates sits on for this long before sharing out the plates on the table.
        public const float CollectWindow = 1.5f;

        // Where a courier's carried plate is drawn on the customer's view (local space): in front, at hand height. At
        // 0.35 forward the plate's back half sat inside the customer's body; the walk animation's bob pushing the
        // body mesh in and out through it is the likely cause of the reported flicker. 0.5 keeps the rim clear.
        public const float CarryForward = 0.5f;
        public const float CarryHeight = 0.7f;

        // Most plates one customer carries. Plates beyond MaxCarry per group member stay on the table.
        public const int MaxCarry = 2;

        // Vertical gap between plates carried as a stack (the table pile uses about the same).
        public const float StackStep = 0.06f;

        // Ghost (being carried) and blueprint copies carry the appliance's properties but aren't the placed return.
        public static bool IsPlacedReturn(EntityManager em, Entity e)
        {
            return em.Exists(e) && em.HasComponent<CPlateReturn>(e)
                && !em.HasComponent<CApplianceGhost>(e) && !em.HasComponent<CApplianceBlueprint>(e);
        }

        // Dirty plates, plus the "leftovers" variants that SpawnTableDirt swaps in via Item.ExtendedDirtItem.
        private static readonly HashSet<int> AcceptedItems = new HashSet<int>
        {
            ItemReferences.PlateDirty,
            ItemReferences.PlateDirtywithfood,
            ItemReferences.PlateDirtywithBone,
        };

        public static bool IsAcceptedPlate(int itemId) => AcceptedItems.Contains(itemId);

        // Slots promised to customers on their way to this return: one per plate each courier carries.
        public static int Reserved(EntityManager em, EntityQuery couriers, Entity plateReturn)
        {
            int reserved = 0;
            using NativeArray<Entity> customers = couriers.ToEntityArray(Allocator.Temp);
            foreach (Entity customer in customers)
            {
                if (em.GetComponentData<CPlateReturnCourier>(customer).Return == plateReturn)
                {
                    reserved += em.GetComponentData<CPlateReturnCourier>(customer).Count;
                }
            }
            return reserved;
        }

        // Plate slots left for customers. A return holding something other than a plate acts like a counter and is full.
        public static int FreeSlots(EntityManager em, EntityQuery couriers, Entity plateReturn)
        {
            List<Entity> items = Items(em, plateReturn);
            foreach (Entity item in items)
            {
                if (!IsAcceptedPlate(ItemId(em, item)))
                {
                    return 0;
                }
            }
            return Capacity - items.Count - Reserved(em, couriers, plateReturn);
        }

        // Live items on the return: the held top item plus everything in storage. Dead entries (pruned each frame by
        // KeepTopPlateActive) are skipped so one can't block the return in the meantime.
        public static List<Entity> Items(EntityManager em, Entity plateReturn)
        {
            List<Entity> items = new List<Entity>();
            if (em.HasComponent<CItemHolder>(plateReturn))
            {
                Entity held = em.GetComponentData<CItemHolder>(plateReturn).HeldItem;
                if (IsLive(em, held))
                {
                    items.Add(held);
                }
            }
            foreach (CItemStored entry in em.GetBuffer<CItemStored>(plateReturn))
            {
                if (IsLive(em, entry.StoredItem))
                {
                    items.Add(entry.StoredItem);
                }
            }
            return items;
        }

        public static bool IsLive(EntityManager em, Entity item) => item != Entity.Null && em.Exists(item);

        // Counter rules: an empty return takes one of anything; once it holds plates (or customers are on their way
        // with plates) it only takes more plates, up to Capacity.
        public static bool CanAccept(EntityManager em, EntityQuery couriers, Entity plateReturn, int itemId)
        {
            bool empty = Items(em, plateReturn).Count == 0 && Reserved(em, couriers, plateReturn) == 0;
            if (empty)
            {
                return true;
            }
            return IsAcceptedPlate(itemId) && FreeSlots(em, couriers, plateReturn) > 0;
        }

        private static int ItemId(EntityManager em, Entity item)
        {
            if (em.HasComponent<CItem>(item))
            {
                return em.GetComponentData<CItem>(item).ID;
            }
            if (em.HasComponent<CCreateItem>(item))
            {
                return em.GetComponentData<CCreateItem>(item).ID;
            }
            return 0;
        }
    }
}
