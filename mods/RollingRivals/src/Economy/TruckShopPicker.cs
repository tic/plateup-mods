using System.Linq;
using System.Collections.Generic;
using Kitchen;
using RollingRivals.Match;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Economy
{
    // v0.2 (playtest 1: "we were getting the same low level blueprints basically every time"): RR picks each truck's
    // blueprint letters itself instead of asking vanilla HandleNewShop. Vanilla gates its shop by day and progress: the
    // chance of an upgraded appliance (CShopBuilderOption.SellAsUpgrade) is DifficultyHelpers.BaseUpgradedShopChance(day),
    // 0 before day 5, so a 6-day match almost never saw one, and its filters (FilterByRequiredAppliances and others) hide
    // what the restaurant doesn't own yet. RR keeps day and card gating off.
    // v0.2.1-A: a truck's pool is generic kit plus its own dish's appliances and providers (v0.2's pool let a hot dog
    // truck be offered a brownie tray). Rules:
    //  - purchasable (IsPurchasable, or IsPurchasableAsUpgrade for the upgraded list), not PreventSale, not seasonal;
    //  - not decor (Decoration or SpecialEvent tag, a theme requirement);
    //  - RR keeps it (ShopRules.Judge is not Remove; the to-go box stack, a Reskin, is in);
    //  - the dish's item set: MinimumIngredients, the ingredients and menu items of its IngredientsUnlocks and
    //    ExtraOrderUnlocks, its UnlocksMenuItems, and what its opt-in variants need (v0.2.1-C, Recipes/DishVariants: the
    //    card dishes' MinimumIngredients and ingredient, at normal weight), closed over DerivedProcesses results
    //    and ItemGroup components. The dish's processes are its RequiredProcesses plus those items' DerivedProcesses;
    //  - dish-specific appliances are found structurally, with no hand list: one with RequiresProcessForShop /
    //    RequiresIngredientForShop / RequiresPhaseForShop is offered only if the dish has one of those processes,
    //    ingredients or a main course; an ingredient provider (CItemProvider, or some Item's DedicatedProvider) whose
    //    item is in any dish's item set is offered only if that item is in this dish's set. The rest (counters, hobs,
    //    bins, mixers, conveyors, providers of non-ingredients such as the mop) is generic kit;
    //  - one sold only when plates are needed (SellOnlyIfPlatesNeeded) only if it is the to-go stack.
    // Each letter is from the upgraded list with RrConfig.UpgradeChance (50%), else from the base list, uniformly.
    // Duplicates are allowed (user decision). Vanilla's price (Appliance.PurchaseCost).
    public static class TruckShopPicker
    {
        private static readonly Dictionary<int, (List<Appliance> Base, List<Appliance> Upgraded)> Pools =
            new Dictionary<int, (List<Appliance> Base, List<Appliance> Upgraded)>();

        // The appliance for one letter of a truck with this dish (0 if the pool is empty).
        public static int Pick(int dishId, out bool upgraded)
        {
            (List<Appliance> b, List<Appliance> u) = Pool(dishId);
            upgraded = u.Count > 0 && (b.Count == 0 || Random.value < RrConfig.UpgradeChance);
            List<Appliance> from = upgraded ? u : b;
            return from.Count == 0 ? 0 : from[Random.Range(0, from.Count)].ID;
        }

        public static int Price(int applianceId) => GameData.Main.TryGet(applianceId, out Appliance a) ? a.PurchaseCost : 0;

        // A closed blueprint letter for the truck (vanilla PostHelpers.CreateBlueprintLetter), tagged with its owner.
        public static Entity CreateLetter(EntityManager em, Vector3 position, int truck, int applianceId)
        {
            // v0.2.1-D: x the cards' letter price factor (Inflation, Price Gouging).
            Entity e = PostHelpers.CreateBlueprintLetter(em, position, applianceId, Cards.RrCardEffects.LetterPriceFactor);
            em.AddComponentData(e, new CRrOwned { Truck = truck });
            return e;
        }

        // An opened letter (a reroll's replacement, vanilla PostHelpers.CreateOpenedLetter), tagged with its owner.
        public static Entity CreateOpenedLetter(EntityManager em, Vector3 position, int truck, int applianceId)
        {
            Entity e = PostHelpers.CreateOpenedLetter(new EntityContext(em), position, applianceId, Cards.RrCardEffects.LetterPriceFactor);
            em.AddComponentData(e, new CRrOwned { Truck = truck });
            return e;
        }

        public static (List<Appliance> Base, List<Appliance> Upgraded) Pool(int dishId)
        {
            if (Pools.TryGetValue(dishId, out (List<Appliance> Base, List<Appliance> Upgraded) found))
            {
                return found;
            }
            GameData.Main.TryGet(dishId, out Dish dish);
            var processes = new HashSet<int>();
            HashSet<int> ingredients = DishItems(dish, processes);
            if (_anyDishItems == null)
            {
                _anyDishItems = new HashSet<int>();
                foreach (Dish d in GameData.Main.Get<Dish>())
                {
                    _anyDishItems.UnionWith(DishItems(d, new HashSet<int>()));
                }
            }
            var b = new List<Appliance>();
            var u = new List<Appliance>();
            foreach (Appliance a in GameData.Main.Get<Appliance>())
            {
                if (!Offerable(a, processes, ingredients))
                {
                    continue;
                }
                (a.IsPurchasableAsUpgrade ? u : b).Add(a);
            }
            found = (b, u);
            Pools[dishId] = found;
            string dishName = dish != null ? dish.name : dishId.ToString();
            Debug.Log($"[RR] Blueprint pool for dish {dishName}: {b.Count} base, {u.Count} upgraded; base: {string.Join(", ", b.ConvertAll(a => a.name))}; upgraded: {string.Join(", ", u.ConvertAll(a => a.name))}");
            return found;
        }

        // The dish's item set (see the header); the processes it uses are added to processes.
        private static HashSet<int> DishItems(Dish dish, HashSet<int> processes)
        {
            var items = new HashSet<int>();
            if (dish == null)
            {
                return items;
            }
            var todo = new Stack<Item>();
            foreach (Item i in dish.MinimumIngredients ?? new HashSet<Item>())
            {
                todo.Push(i);
            }
            foreach (Dish.IngredientUnlock unlock in (dish.UnlocksIngredients ?? new HashSet<Dish.IngredientUnlock>())
                .Concat(dish.ExtraOrderUnlocks ?? new HashSet<Dish.IngredientUnlock>()))
            {
                todo.Push(unlock.Ingredient);
                todo.Push(unlock.MenuItem);
            }
            foreach (Dish.MenuItem m in dish.UnlocksMenuItems ?? new List<Dish.MenuItem>())
            {
                todo.Push(m.Item);
            }
            foreach (Process p in dish.RequiredProcesses ?? new HashSet<Process>())
            {
                if (p != null)
                {
                    processes.Add(p.ID);
                }
            }
            // v0.2.1-C: the opt-in variants' items and processes. They live on the card dishes that unlock them, not on
            // the base dish (Burgers' own unlock lists hold no cheese, tomato or onion), see Recipes/DishVariants.
            var variantItems = new HashSet<Item>();
            Recipes.DishVariants.AddNeeds(dish.ID, variantItems, processes);
            foreach (Item i in variantItems)
            {
                todo.Push(i);
            }
            while (todo.Count > 0)
            {
                Item i = todo.Pop();
                if (i == null || !items.Add(i.ID))
                {
                    continue;
                }
                foreach (Item.ItemProcess p in i.DerivedProcesses ?? new List<Item.ItemProcess>())
                {
                    if (p.Process != null)
                    {
                        processes.Add(p.Process.ID);
                    }
                    if (p.Result != null && !p.IsBad)
                    {
                        todo.Push(p.Result);
                    }
                }
                if (i is ItemGroup g)
                {
                    foreach (ItemGroup.ItemSet set in g.DerivedSets ?? new List<ItemGroup.ItemSet>())
                    {
                        foreach (Item c in set.Items ?? new List<Item>())
                        {
                            todo.Push(c);
                        }
                    }
                }
            }
            return items;
        }

        // Items some dish uses (built once per match): a provider of one of them is dish-specific.
        private static HashSet<int> _anyDishItems;

        // Appliance ID -> the Items it is the DedicatedProvider of (built once per match).
        private static Dictionary<int, HashSet<int>> _dedicated;

        // Items an appliance provides: its CItemProvider's item and every Item it is the DedicatedProvider of.
        internal static HashSet<int> ProvidedItems(Appliance a)
        {
            if (_dedicated == null)
            {
                _dedicated = new Dictionary<int, HashSet<int>>();
                foreach (Item i in GameData.Main.Get<Item>())
                {
                    if (i == null || i.DedicatedProvider == null)
                    {
                        continue;
                    }
                    if (!_dedicated.TryGetValue(i.DedicatedProvider.ID, out HashSet<int> set))
                    {
                        set = new HashSet<int>();
                        _dedicated[i.DedicatedProvider.ID] = set;
                    }
                    set.Add(i.ID);
                }
            }
            var items = _dedicated.TryGetValue(a.ID, out HashSet<int> d) ? new HashSet<int>(d) : new HashSet<int>();
            if (a.GetProperty(out CItemProvider ip) && ip.DefaultProvidedItem != 0)
            {
                items.Add(ip.DefaultProvidedItem);
            }
            if (a.GetProperty(out CVariableProvider vp))
            {
                foreach (int i in new[] { vp.Provide1, vp.Provide2, vp.Provide3 })
                {
                    if (i != 0)
                    {
                        items.Add(i);
                    }
                }
            }
            return items;
        }

        private static bool Offerable(Appliance a, HashSet<int> processes, HashSet<int> ingredients)
        {
            if (a == null || !(a.IsPurchasable || a.IsPurchasableAsUpgrade) || a.PreventSale || a.RestrictedToSeason != Season.Normal)
            {
                return false;
            }
            if ((a.ShoppingTags & (ShoppingTags.Decoration | ShoppingTags.SpecialEvent)) != 0 || a.ThemeRequired != DecorationType.Null)
            {
                return false;
            }
            if (Mod.ServingHatch != null && a.ID == Mod.ServingHatch.ID)
            {
                return false;
            }
            ShopVerdict verdict = ShopRules.Judge(a, out _);
            if (verdict == ShopVerdict.Remove || (a.SellOnlyIfPlatesNeeded && verdict != ShopVerdict.Reskin))
            {
                return false;
            }
            if (a.RequiresProcessForShop != null && a.RequiresProcessForShop.Count > 0 && !a.RequiresProcessForShop.Exists(p => p != null && processes.Contains(p.ID)))
            {
                return false;
            }
            if (a.RequiresIngredientForShop != null && a.RequiresIngredientForShop.Count > 0 && !a.RequiresIngredientForShop.Exists(i => i != null && ingredients.Contains(i.ID)))
            {
                return false;
            }
            if (a.RequiresPhaseForShop != null && a.RequiresPhaseForShop.Count > 0 && !a.RequiresPhaseForShop.Contains(MenuPhase.Main))
            {
                return false;
            }
            // An ingredient provider is dish-specific: offered only to a dish that uses one of its items. The to-go
            // stack (a Reskin) provides the Plate, no dish's ingredient, and is kept regardless.
            if (verdict != ShopVerdict.Reskin)
            {
                HashSet<int> provided = ProvidedItems(a);
                if (provided.Overlaps(_anyDishItems) && !provided.Overlaps(ingredients))
                {
                    return false;
                }
            }
            return true;
        }

        // Pools depend on GameData and ShopRules (which knows the servingware only during a match): rebuilt per match.
        public static void Forget()
        {
            Recipes.DishVariants.Forget();
            Pools.Clear();
            _anyDishItems = null;
            _dedicated = null;
        }
    }
}
