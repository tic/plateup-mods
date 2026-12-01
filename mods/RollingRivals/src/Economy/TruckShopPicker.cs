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
    // what the restaurant doesn't own yet. Here the pool is every appliance the shop could ever sell, with only these
    // rules:
    //  - purchasable (IsPurchasable, or IsPurchasableAsUpgrade for the upgraded list), not PreventSale, not seasonal;
    //  - not decor (Decoration or SpecialEvent tag, a theme requirement);
    //  - RR keeps it (ShopRules.Judge is not Remove; the to-go box stack, a Reskin, is in);
    //  - relevant to the truck's own dish: an appliance with RequiresProcessForShop / RequiresIngredientForShop /
    //    RequiresPhaseForShop is offered only if the dish has one of those processes, ingredients or a main course; one
    //    sold only when plates are needed (SellOnlyIfPlatesNeeded) only if it is the to-go stack.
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
            Entity e = PostHelpers.CreateBlueprintLetter(em, position, applianceId);
            em.AddComponentData(e, new CRrOwned { Truck = truck });
            return e;
        }

        // An opened letter (a reroll's replacement, vanilla PostHelpers.CreateOpenedLetter), tagged with its owner.
        public static Entity CreateOpenedLetter(EntityManager em, Vector3 position, int truck, int applianceId)
        {
            Entity e = PostHelpers.CreateOpenedLetter(new EntityContext(em), position, applianceId);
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
            var ingredients = new HashSet<int>();
            if (dish != null)
            {
                foreach (Process p in dish.RequiredProcesses ?? new HashSet<Process>())
                {
                    if (p != null)
                    {
                        processes.Add(p.ID);
                    }
                }
                foreach (Item i in dish.MinimumIngredients ?? new HashSet<Item>())
                {
                    if (i == null)
                    {
                        continue;
                    }
                    ingredients.Add(i.ID);
                    foreach (Item.ItemProcess p in i.DerivedProcesses ?? new List<Item.ItemProcess>())
                    {
                        if (p.Process != null)
                        {
                            processes.Add(p.Process.ID);
                        }
                    }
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
            Debug.Log($"[RR] Blueprint pool for dish {(dish != null ? dish.name : dishId.ToString())}: {b.Count} base, {u.Count} upgraded");
            return found;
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
            return true;
        }

        // Pools depend on GameData and ShopRules (which knows the servingware only during a match): rebuilt per match.
        public static void Forget() => Pools.Clear();
    }
}
