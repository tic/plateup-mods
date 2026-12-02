using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using UnityEngine;

namespace RollingRivals.Recipes
{
    // v0.2.1-C opt-in variants: the vanilla modifications of a dish's main course a truck can earn more with.
    //
    // Where vanilla keeps them (decompile: HandleNewDish, AssignMenuRequests, ItemSetView.GetRandomConfiguration): a main
    // that is an ItemGroup (Burger, Pizza, Taco...) has DerivedSets; a set with RequiresUnlock only offers the items some
    // CAvailableIngredient (MenuItem = the main, Ingredient) unlocks. Those entities come from the UnlocksIngredients of a
    // Dish card of another type (Main/Extra: "Cheeseburgers", "Onion Rings"...) that names the base dish's main item, and
    // the card's MinimumIngredients and RequiredProcesses are what vanilla adds to the kitchen for it. The base dish's own
    // UnlocksIngredients are its plain options (always on). ExtraOrderUnlocks / MayRequestExtraItems (CPossibleExtra) are a
    // second course ("extra") vanilla asks for after eating, which RR's window customer never does: out of scope.
    //
    // So a variant is one (card, IngredientUnlock) whose MenuItem is a Main-phase menu item of the dish (or the item it always orders with it) and whose
    // ingredient sits in a RequiresUnlock set of that item; it needs a provider of each of the card's MinimumIngredients
    // and an appliance doing each of its RequiredProcesses (VariantNeeds). Found structurally, no hand list.
    public static class DishVariants
    {
        public sealed class Variant
        {
            public int Index;
            public int Dish;
            public Dish Card;
            public int MenuItem;
            public int Ingredient;
            public List<Item> NeededItems = new List<Item>();
            public List<Process> NeededProcesses = new List<Process>();

            public string Name => $"{(Card != null ? Card.name : "?")}:{ItemName(Ingredient)}";
        }

        private static readonly Dictionary<int, List<Variant>> Cache = new Dictionary<int, List<Variant>>();

        public static string ItemName(int id) => GameData.Main.TryGet(id, out Item i) ? i.name : id.ToString();

        // The dish's variants (cached per GameData; Forget() clears).
        public static List<Variant> For(int dishId)
        {
            if (Cache.TryGetValue(dishId, out List<Variant> found))
            {
                return found;
            }
            found = new List<Variant>();
            Cache[dishId] = found;
            if (!GameData.Main.TryGet(dishId, out Dish dish) || dish.Type != DishType.Base)
            {
                return found;
            }
            // The mains and the item each always orders with it (Fajitas: the tortilla, which takes the cheese and tomato).
            var mains = new HashSet<int>();
            foreach (Dish.MenuItem m in (dish.UnlocksMenuItems ?? new List<Dish.MenuItem>()).Where(m => m.Item != null && m.Phase == MenuPhase.Main))
            {
                mains.Add(m.Item.ID);
                if (m.Item.AlwaysOrderAdditionalItem != 0)
                {
                    mains.Add(m.Item.AlwaysOrderAdditionalItem);
                }
            }
            var plain = new HashSet<(int, int)>((dish.UnlocksIngredients ?? new HashSet<Dish.IngredientUnlock>())
                .Where(u => u.MenuItem != null && u.Ingredient != null).Select(u => (u.MenuItem.ID, u.Ingredient.ID)));
            foreach (Dish card in GameData.Main.Get<Dish>().OrderBy(d => d.ID))
            {
                if (card == null || card.Type == DishType.Base || card.UnlocksIngredients == null)
                {
                    continue;
                }
                foreach (Dish.IngredientUnlock u in card.UnlocksIngredients.OrderBy(x => x.Ingredient != null ? x.Ingredient.ID : 0))
                {
                    if (u.MenuItem == null || u.Ingredient == null || !mains.Contains(u.MenuItem.ID) || plain.Contains((u.MenuItem.ID, u.Ingredient.ID))
                        || !InUnlockSet(u.MenuItem, u.Ingredient.ID))
                    {
                        continue;
                    }
                    if (found.Any(v => v.MenuItem == u.MenuItem.ID && v.Ingredient == u.Ingredient.ID))
                    {
                        continue;
                    }
                    var v = new Variant { Index = found.Count, Dish = dishId, Card = card, MenuItem = u.MenuItem.ID, Ingredient = u.Ingredient.ID };
                    v.NeededItems.AddRange((card.MinimumIngredients ?? new HashSet<Item>()).Where(i => i != null).OrderBy(i => i.ID));
                    v.NeededProcesses.AddRange((card.RequiredProcesses ?? new HashSet<Process>()).Where(p => p != null).OrderBy(p => p.ID));
                    found.Add(v);
                }
            }
            return found;
        }

        // The ingredient is in a RequiresUnlock set of the menu item (an ItemGroup).
        public static bool InUnlockSet(Item menuItem, int ingredient) =>
            menuItem is ItemGroup g && (g.DerivedSets ?? new List<ItemGroup.ItemSet>())
                .Any(s => s.RequiresUnlock && s.Items != null && s.Items.Any(i => i != null && i.ID == ingredient));

        // Every item and process the dish's variants need (TruckShopPicker adds them to the truck's letter pool).
        public static void AddNeeds(int dishId, HashSet<Item> items, HashSet<int> processes)
        {
            foreach (Variant v in For(dishId))
            {
                foreach (Item i in v.NeededItems)
                {
                    items.Add(i);
                }
                if (GameData.Main.TryGet(v.Ingredient, out Item ing))
                {
                    items.Add(ing);
                }
                foreach (Process p in v.NeededProcesses)
                {
                    processes.Add(p.ID);
                }
            }
        }

        // The variant's order: what vanilla ItemSetView.GetRandomConfiguration picks for the main (Random.Range(Min, Max + 1)
        // items per set; a RequiresUnlock set only from the available ingredients), except that the set holding the
        // variant's ingredient always gets it first. Other variants' ingredients are never available in a match (no cards).
        public static ItemList Configuration(Variant v, HashSet<int> available)
        {
            ItemList result = default;
            if (!GameData.Main.TryGet(v.MenuItem, out ItemGroup group))
            {
                return result;
            }
            foreach (ItemGroup.ItemSet set in group.DerivedSets)
            {
                int n = Random.Range(set.Min, set.Max + 1);
                bool holdsVariant = set.RequiresUnlock && set.Items.Any(i => i != null && i.ID == v.Ingredient);
                if (holdsVariant)
                {
                    result.Add(v.Ingredient);
                    n = Mathf.Max(n, 1) - 1;
                }
                foreach (Item item in set.Items
                    .Where(i => i != null && (!holdsVariant || i.ID != v.Ingredient) && (!set.RequiresUnlock || (available != null && available.Contains(i.ID))))
                    .OrderBy(_ => Random.value))
                {
                    if (n <= 0)
                    {
                        break;
                    }
                    result.Add(item.ID);
                    n--;
                }
            }
            return result;
        }

        public static void Forget() => Cache.Clear();
    }
}
