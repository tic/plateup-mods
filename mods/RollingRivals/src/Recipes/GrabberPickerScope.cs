using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KitchenData;
using RollingRivals.Economy;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Recipes
{
    // Automation: Phase 2's smart grabber picker lists the items "in this run". In a match the run's menu holds every
    // truck's dish, so a player would see rivals' items. AP2 has an extension point for this
    // (AutomationPhase2.GrabberEditing.PickerCatalog.RegisterScope); RR registers a scope by reflection, so neither mod
    // references the other and RR runs fine without AP2.
    //
    // The truck: the grabber's (RrOwnership.TruckOf: CRrOwned, else the area it stands in), since that is what the
    // grabber can reach; if the grabber stands on the court, the editing player's crew truck; if neither, no
    // restriction. The scope: that truck's dish, every opt-in variant's needed items and ingredient (DishVariants, all
    // of them, since a variant can be enabled by the next day), and only providers on that truck (or on nobody's
    // ground, like the court).
    public static class GrabberPickerScope
    {
        private const string PickerCatalogType = "AutomationPhase2.GrabberEditing.PickerCatalog";
        private static bool _registered;

        // Idempotent; called from Mod.OnPostActivate. Logs once whether AP2 was found.
        public static void Register()
        {
            if (_registered)
            {
                return;
            }
            _registered = true;
            Type catalog = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(PickerCatalogType, false)).FirstOrDefault(t => t != null);
            MethodInfo register = catalog?.GetMethod("RegisterScope", BindingFlags.Public | BindingFlags.Static);
            if (register == null)
            {
                Debug.Log("[RR] Smart grabber picker scope: Automation: Phase 2 not loaded");
                return;
            }
            try
            {
                register.Invoke(null, new object[] { new Func<EntityManager, Entity, Entity, ValueTuple<int[], int[], Func<Entity, bool>>>(Scope) });
                Debug.Log("[RR] Smart grabber picker scope registered with Automation: Phase 2");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RR] Smart grabber picker scope: registering failed: {ex.Message}");
            }
        }

        // The truck whose items the picker shows, or -1.
        public static int TruckFor(EntityManager em, RrLot lot, Entity grabber, Entity player)
        {
            int truck = grabber != Entity.Null && em.Exists(grabber) ? RrOwnership.TruckOf(em, lot, grabber) : -1;
            return truck >= 0 ? truck : LetterOwnerLock.CrewTruck(em, player);
        }

        private static ValueTuple<int[], int[], Func<Entity, bool>> Scope(EntityManager em, Entity grabber, Entity player)
        {
            if (!RRFeatures.IsMatch(em))
            {
                return default;
            }
            RrLot lot = RrLot.Host(em);
            int truck = TruckFor(em, lot, grabber, player);
            Entity truckEntity = truck >= 0 ? RrTrucks.Find(em, truck) : Entity.Null;
            int dish = truckEntity != Entity.Null ? em.GetComponentData<CRrTruck>(truckEntity).Dish : 0;
            if (dish == 0)
            {
                return default;
            }
            var items = new HashSet<Item>();
            DishVariants.AddNeeds(dish, items, new HashSet<int>());
            int[] extra = items.Where(i => i != null).Select(i => i.ID).ToArray();
            bool Provider(Entity e)
            {
                int owner = RrOwnership.TruckOf(em, lot, e);
                return owner < 0 || owner == truck;
            }
            Debug.Log($"[RR] Smart grabber picker scope: truck {truck} dish {dish}, {extra.Length} variant items");
            return (new[] { dish }, extra, Provider);
        }
    }
}
