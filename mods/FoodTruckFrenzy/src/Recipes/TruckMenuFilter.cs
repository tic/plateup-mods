using System.Collections.Generic;
using FoodTruckFrenzy.Match;
using HarmonyLib;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Recipes
{
    // Each truck's customers order only that truck's recipe (roadmap "Serving": a truck's menu is its one recipe). Every
    // truck's dish is unlocked for the whole run (FtfMatchStart adds each as a starting dish), so the run's menu holds all
    // of them, and vanilla AssignMenuRequests (one call per requested item, from GroupHandleReadyToOrder's
    // CRequestWaitingForItem) picks from all of them. Both of its pickers get the run's menu as a NativeArray<CMenuItem>
    // (every CMenuItem without CDisabledMenuItem) and only ever choose entries whose Phase equals the request's phase:
    //  - AddItemToGroupMember (the normal order): PickRandomMenuItem, a weighted pick among entries of the phase;
    //  - AttemptOrderSpecific (private; Twitch orders and COrderEncourager appliances): the first entry of the phase that
    //    matches or is satisfied by a given item.
    // A prefix on each swaps the array for a copy in which every entry whose SourceDish is not the customer's truck's dish
    // has Phase = MenuPhase.Complete, which no request ever asks for. The copy keeps the indices aligned with
    // menu_entities (only its length is read). Zeroing weights would not do: Random.Range(0, total) can return 0 and pick
    // a zero-weight entry. Everything that hangs off the picked entry follows its item, not its dish, and so stays the
    // truck's: CAvailableIngredient (ingredient choices of an ItemGroup) and CPossibleExtra (extras) are keyed by the menu
    // item's Item ID, and AlwaysOrderAdditionalItem comes from the item's GameData. Sides are requested as phase Side and
    // filtered the same way (CMenuItem.SourceDish is set by HandleNewDish for every menu item a dish unlocks). The one
    // leak would be two dishes sharing a menu item ID, whose ingredient options merge (logged once).
    //
    // Only customers with CFtfCustomer during a match; a truck without a dish (0) keeps the whole menu. A postfix
    // disposes the copy (Allocator.Temp; on an exception it is freed at the end of the frame anyway).
    internal static class TruckMenuFilter
    {
        // Logged once per (truck, dish) pairing for the whole process: a new match with other dishes logs again.
        private static readonly HashSet<(int, int)> NoItemLogged = new HashSet<(int, int)>();
        private static readonly HashSet<(int, int)> FilterLogged = new HashSet<(int, int)>();
        private static bool _sharedLogged;

        // menu_items, or a filtered copy for an FTF customer (returned in filtered, to be disposed).
        internal static void Filter(EntityManager em, Entity group, MenuPhase phase, ref NativeArray<CMenuItem> menuItems, out NativeArray<CMenuItem> filtered)
        {
            filtered = default;
            if (!menuItems.IsCreated || !FTFFeatures.IsMatch(em) || !em.Exists(group) || !em.HasComponent<CFtfCustomer>(group))
            {
                return;
            }
            int truckIndex = em.GetComponentData<CFtfCustomer>(group).Truck;
            Entity truck = FtfTrucks.Find(em, truckIndex);
            int dish = truck != Entity.Null ? em.GetComponentData<CFtfTruck>(truck).Dish : 0;
            if (dish == 0)
            {
                return;
            }
            filtered = new NativeArray<CMenuItem>(menuItems, Allocator.Temp);
            bool any = false;
            var itemDish = new Dictionary<int, int>();
            for (int i = 0; i < filtered.Length; i++)
            {
                CMenuItem item = filtered[i];
                if (itemDish.TryGetValue(item.Item, out int other) && other != item.SourceDish && !_sharedLogged)
                {
                    _sharedLogged = true;
                    Debug.LogWarning($"[FTF] Menu item {item.Item} comes from dishes {other} and {item.SourceDish}; its ingredient options are shared between trucks");
                }
                itemDish[item.Item] = item.SourceDish;
                if (item.SourceDish != dish)
                {
                    item.Phase = MenuPhase.Complete;
                    filtered[i] = item;
                }
                else if (item.Phase == phase)
                {
                    any = true;
                }
            }
            if (!any && phase == MenuPhase.Main && NoItemLogged.Add((truckIndex, dish)))
            {
                Debug.LogWarning($"[FTF] Truck {truckIndex}'s dish {dish} has no main menu item; its customer orders nothing");
            }
            if (FilterLogged.Add((truckIndex, dish)))
            {
                Debug.Log($"[FTF] Menu filter: truck {truckIndex}'s customers order from dish {dish} only ({phase} request, {filtered.Length} menu items in the run)");
            }
            menuItems = filtered;
        }

        internal static void Dispose(NativeArray<CMenuItem> filtered)
        {
            if (filtered.IsCreated)
            {
                filtered.Dispose();
            }
        }
    }

    [HarmonyPatch(typeof(AssignMenuRequests), nameof(AssignMenuRequests.AddItemToGroupMember))]
    internal static class FilterAddItemToGroupMember
    {
        private static void Prefix(AssignMenuRequests __instance, Entity group, MenuPhase phase, ref NativeArray<CMenuItem> menu_items, out NativeArray<CMenuItem> __state) =>
            TruckMenuFilter.Filter(__instance.EntityManager, group, phase, ref menu_items, out __state);

        private static void Postfix(NativeArray<CMenuItem> __state) => TruckMenuFilter.Dispose(__state);
    }

    [HarmonyPatch(typeof(AssignMenuRequests), "AttemptOrderSpecific")]
    internal static class FilterAttemptOrderSpecific
    {
        private static void Prefix(AssignMenuRequests __instance, Entity group, MenuPhase phase, ref NativeArray<CMenuItem> menu_items, out NativeArray<CMenuItem> __state) =>
            TruckMenuFilter.Filter(__instance.EntityManager, group, phase, ref menu_items, out __state);

        private static void Postfix(NativeArray<CMenuItem> __state) => TruckMenuFilter.Dispose(__state);
    }
}
