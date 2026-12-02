using System.Collections.Generic;
using RollingRivals.Lot;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Economy
{
    // Test hooks for appliances that cook (the harness's "call RollingRivals.Economy.HobTestHooks.<Method>"), host only:
    // a bought blueprint must turn into an appliance that works (ShopAffordability's CIsInactive must not stay on it).
    public static class HobTestHooks
    {
        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // The appliance's ID from its GDO name or English display name; 0 if none.
        public static int ApplianceId(string name)
        {
            foreach (Appliance a in GameData.Main.Get<Appliance>())
            {
                if (string.Equals(a.name, name, System.StringComparison.OrdinalIgnoreCase) || string.Equals(a.Name, name, System.StringComparison.OrdinalIgnoreCase))
                {
                    return a.ID;
                }
            }
            return 0;
        }

        // An opened letter (for sale, priced as RR prices letters) of that appliance for the truck at (x, z).
        public static string PostOpenedLetter(int truck, string appliance, float x, float z)
        {
            int id = ApplianceId(appliance);
            if (id == 0)
            {
                return "unknown appliance";
            }
            TruckShopPicker.CreateOpenedLetter(Em, new Vector3(x, 0f, z), truck, id);
            Debug.Log($"[RR] Test hook: opened letter of {appliance} for truck {truck} at ({x},{z})");
            return $"letter {id}";
        }

        // Every appliance that can hold an item (placed or carried): its name, truck, holder state and the held item's
        // process progress; "stuckInactive" counts appliances that are not shop entities and not switched off for the
        // night yet carry CIsInactive (nothing processes on them). byName only lists the truck's appliances (and carried ones).
        public static Dictionary<string, object> Report(int truck)
        {
            EntityManager em = Em;
            RrLot lot = RrLot.Host(em);
            var list = new List<Dictionary<string, object>>();
            var byName = new Dictionary<string, object>();
            int stuck = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CAppliance>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    bool shop = em.HasComponent<CForSale>(e) || em.HasComponent<CApplianceBlueprint>(e) || em.HasComponent<CRerollShopAfterDuration>(e)
                        || em.HasComponent<CLetterBlueprint>(e) || em.HasComponent<CDeactivateAtNight>(e);
                    bool inactive = em.HasComponent<CIsInactive>(e);
                    if (inactive && !shop)
                    {
                        stuck++;
                    }
                    if (!em.HasComponent<CItemHolder>(e) || shop)
                    {
                        continue;
                    }
                    int id = em.GetComponentData<CAppliance>(e).ID;
                    GameData.Main.TryGet(id, out Appliance gdo, warn_if_fail: false);
                    var entry = new Dictionary<string, object>
                    {
                        { "name", gdo != null ? gdo.Name : id.ToString() },
                        { "truck", lot != null && em.HasComponent<CPosition>(e) ? RrOwnership.TruckOf(em, lot, e) : -1 },
                        { "carried", em.HasComponent<CHeldBy>(e) },
                        { "inactive", inactive },
                        { "preventUse", em.HasComponent<CPreventUse>(e) },
                        { "item", "" },
                        { "progress", 0f },
                        { "cooking", false },
                    };
                    Entity held = em.GetComponentData<CItemHolder>(e).HeldItem;
                    if (held != Entity.Null && em.Exists(held) && em.HasComponent<CItem>(held))
                    {
                        GameData.Main.TryGet(em.GetComponentData<CItem>(held).ID, out Item item, warn_if_fail: false);
                        entry["item"] = item != null ? item.name : "";
                        if (em.HasComponent<CItemUndergoingProcess>(held))
                        {
                            entry["progress"] = em.GetComponentData<CItemUndergoingProcess>(held).Progress;
                        }
                        // Cooking: its process has started, or it already became something else than the raw item.
                        entry["cooking"] = (float)entry["progress"] > 0f || (item != null && !item.name.EndsWith("Raw"));
                    }
                    list.Add(entry);
                    string key = (string)entry["name"];
                    if (((int)entry["truck"] == truck || (bool)entry["carried"]) && !byName.ContainsKey(key))
                    {
                        byName[key] = entry;
                    }
                }
            }
            return new Dictionary<string, object> { { "appliances", list }, { "byName", byName }, { "stuckInactive", stuck } };
        }
    }
}
