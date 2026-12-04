using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;

namespace AutomationPhase2.GrabberEditing
{
    public enum PickerTab
    {
        All,
        Raw,
        Ingredients,
        Meals,
        Toppings,
        Other,
    }

    // Sorts GameData items into the smart grabber picker's tabs, and works out which items a run can produce. See
    // docs/GAME_INTERNALS.md "Sorting items for the smart grabber picker".
    public static class PickerCatalog
    {
        public struct Entry
        {
            public int ID;
            public string Name;
            // One bit per PickerTab (1 << tab). An item can be in several tabs.
            public uint Tabs;

            public readonly bool IsIn(PickerTab tab) => tab == PickerTab.All || (Tabs & Bit(tab)) != 0;
        }

        public static uint Bit(PickerTab tab) => 1u << (int)tab;

        private static GameData _builtFor;
        private static List<Entry> _entries;

        // Every Generic item, sorted by name. An item is in every one of Meals, Toppings and Raw it qualifies for (cheese
        // comes from a provider and is a topping, so it shows under both Raw and Toppings). Ingredients is for the
        // in-between products, so it only takes items that are in none of those three. Other takes whatever is left.
        public static List<Entry> Entries(GameData data)
        {
            if (_entries != null && _builtFor == data)
            {
                return _entries;
            }
            HashSet<int> meals = new HashSet<int>();
            HashSet<int> toppings = new HashSet<int>();
            HashSet<int> raw = new HashSet<int>();
            HashSet<int> ingredients = new HashSet<int>();

            foreach (Dish dish in data.Get<Dish>())
            {
                if (dish.UnlocksMenuItems != null)
                {
                    foreach (Dish.MenuItem menuItem in dish.UnlocksMenuItems)
                    {
                        if (menuItem.Item != null)
                        {
                            (dish.Type == DishType.Extra ? toppings : meals).Add(menuItem.Item.ID);
                        }
                    }
                }
                AddIngredientUnlocks(toppings, dish.UnlocksIngredients);
                AddIngredientUnlocks(toppings, dish.ExtraOrderUnlocks);
                if (dish.MinimumIngredients != null)
                {
                    ingredients.UnionWith(dish.MinimumIngredients.Where(i => i != null).Select(i => i.ID));
                }
            }

            foreach (Appliance appliance in data.Get<Appliance>())
            {
                if (appliance.Properties == null)
                {
                    continue;
                }
                foreach (IApplianceProperty property in appliance.Properties)
                {
                    if (property is CItemProvider provider && provider.ProvidedItem != 0)
                    {
                        raw.Add(provider.ProvidedItem);
                    }
                }
            }

            foreach (Item item in data.Get<Item>())
            {
                if (item.DedicatedProvider != null)
                {
                    raw.Add(item.ID);
                }
                foreach (Item.ItemProcess process in item.DerivedProcesses ?? new List<Item.ItemProcess>())
                {
                    if (process.Result != null && !process.IsBad)
                    {
                        ingredients.Add(process.Result.ID);
                    }
                }
                if (item is ItemGroup group && group.DerivedSets != null)
                {
                    foreach (ItemGroup.ItemSet set in group.DerivedSets)
                    {
                        ingredients.UnionWith((set.Items ?? new List<Item>()).Where(i => i != null).Select(i => i.ID));
                    }
                }
            }

            _entries = new List<Entry>();
            foreach (Item item in data.Get<Item>())
            {
                if (item.ItemCategory != ItemCategory.Generic || item.Prefab == null)
                {
                    continue;
                }
                uint tabs = 0;
                if (meals.Contains(item.ID))
                {
                    tabs |= Bit(PickerTab.Meals);
                }
                if (toppings.Contains(item.ID))
                {
                    tabs |= Bit(PickerTab.Toppings);
                }
                if (raw.Contains(item.ID))
                {
                    tabs |= Bit(PickerTab.Raw);
                }
                if (tabs == 0)
                {
                    tabs = ingredients.Contains(item.ID) ? Bit(PickerTab.Ingredients) : Bit(PickerTab.Other);
                }
                _entries.Add(new Entry { ID = item.ID, Name = item.name, Tabs = tabs });
            }
            _entries.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            _builtFor = data;
            return _entries;
        }

        private static void AddIngredientUnlocks(HashSet<int> into, HashSet<Dish.IngredientUnlock> unlocks)
        {
            if (unlocks == null)
            {
                return;
            }
            foreach (Dish.IngredientUnlock unlock in unlocks)
            {
                if (unlock.Ingredient != null)
                {
                    into.Add(unlock.Ingredient.ID);
                }
            }
        }

        // Extension point for other mods (Rolling Rivals uses it, by reflection, so neither mod references the other).
        // A scope narrows what one picker counts as "in this run" for one grabber and the player editing it:
        //   Dishes:    only menu items whose CMenuItem.SourceDish is one of these, and these dishes' own minimum
        //              ingredients, ingredient unlocks and extras, seed the search (null: no restriction, every scope
        //              field is ignored);
        //   Items:     extra seeds (say, the ingredients of opt-in variants);
        //   Providers: which item providers count (null: all of them).
        // The first registered scope that returns non-null Dishes wins. Only BCL and Unity types appear in the
        // signature, so a mod can build the delegate and call RegisterScope without referencing this assembly.
        public static void RegisterScope(Func<EntityManager, Entity, Entity, ValueTuple<int[], int[], Func<Entity, bool>>> scope)
        {
            if (scope != null && !Scopes.Contains(scope))
            {
                Scopes.Add(scope);
            }
        }

        private static readonly List<Func<EntityManager, Entity, Entity, ValueTuple<int[], int[], Func<Entity, bool>>>> Scopes =
            new List<Func<EntityManager, Entity, Entity, ValueTuple<int[], int[], Func<Entity, bool>>>>();

        // Host only: the items this run can produce, as seen from one grabber by one player. Computed fresh for every
        // picker that opens (nothing is kept between pickers, restaurants or runs). Seeds are the run's menu items
        // (CMenuItem), their unlocked toppings and extras (CAvailableIngredient, CPossibleExtra), the minimum ingredients
        // of the run's dishes, and whatever providers placed in the restaurant hand out, narrowed by a registered scope.
        // From those it follows item processes both ways (what an item becomes and what it is made from) and group
        // components, until nothing new turns up.
        public static int[] AvailableFor(EntityManager em, GameData data, Entity grabber, Entity player)
        {
            int[] scopeDishes = null;
            int[] scopeItems = null;
            Func<Entity, bool> scopeProviders = null;
            foreach (Func<EntityManager, Entity, Entity, ValueTuple<int[], int[], Func<Entity, bool>>> scope in Scopes)
            {
                ValueTuple<int[], int[], Func<Entity, bool>> r;
                try
                {
                    r = scope(em, grabber, player);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogError($"[AP2] Smart grabber picker scope failed: {ex}");
                    continue;
                }
                if (r.Item1 != null)
                {
                    (scopeDishes, scopeItems, scopeProviders) = r;
                    break;
                }
            }

            HashSet<int> seeds = new HashSet<int>();
            HashSet<int> dishes = new HashSet<int>();
            if (scopeDishes == null)
            {
                foreach (CMenuItem m in ReadAll<CMenuItem>(em))
                {
                    seeds.Add(m.Item);
                    dishes.Add(m.SourceDish);
                }
                foreach (CAvailableIngredient a in ReadAll<CAvailableIngredient>(em))
                {
                    seeds.Add(a.Ingredient);
                }
                foreach (CPossibleExtra x in ReadAll<CPossibleExtra>(em))
                {
                    seeds.Add(x.Ingredient);
                }
            }
            else
            {
                dishes.UnionWith(scopeDishes);
                foreach (CMenuItem m in ReadAll<CMenuItem>(em))
                {
                    if (dishes.Contains(m.SourceDish))
                    {
                        seeds.Add(m.Item);
                    }
                }
                foreach (int dishId in dishes)
                {
                    if (data.TryGet(dishId, out Dish dish))
                    {
                        AddIngredientUnlocks(seeds, dish.UnlocksIngredients);
                        AddIngredientUnlocks(seeds, dish.ExtraOrderUnlocks);
                    }
                }
                seeds.UnionWith(scopeItems ?? Array.Empty<int>());
            }
            using (EntityQuery providers = em.CreateEntityQuery(ComponentType.ReadOnly<CItemProvider>()))
            using (NativeArray<Entity> entities = providers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (scopeProviders == null || scopeProviders(e))
                    {
                        seeds.Add(em.GetComponentData<CItemProvider>(e).ProvidedItem);
                    }
                }
            }
            foreach (int dishId in dishes)
            {
                if (data.TryGet(dishId, out Dish dish) && dish.MinimumIngredients != null)
                {
                    seeds.UnionWith(dish.MinimumIngredients.Where(i => i != null).Select(i => i.ID));
                }
            }
            seeds.Remove(0);

            Dictionary<int, List<int>> edges = BuildEdges(data);
            HashSet<int> seen = new HashSet<int>(seeds);
            Queue<int> queue = new Queue<int>(seeds);
            while (queue.Count > 0)
            {
                if (!edges.TryGetValue(queue.Dequeue(), out List<int> next))
                {
                    continue;
                }
                foreach (int n in next)
                {
                    if (seen.Add(n))
                    {
                        queue.Enqueue(n);
                    }
                }
            }
            return seen.ToArray();
        }

        private static Dictionary<int, List<int>> _edges;
        private static GameData _edgesFor;

        private static Dictionary<int, List<int>> BuildEdges(GameData data)
        {
            if (_edges != null && _edgesFor == data)
            {
                return _edges;
            }
            _edges = new Dictionary<int, List<int>>();
            foreach (Item item in data.Get<Item>())
            {
                foreach (Item.ItemProcess process in item.DerivedProcesses ?? new List<Item.ItemProcess>())
                {
                    // Bad processes (burning, overchopping) would only add waste items.
                    if (process.Result != null && !process.IsBad)
                    {
                        Link(item.ID, process.Result.ID);
                        Link(process.Result.ID, item.ID);
                    }
                }
                if (item is ItemGroup group && group.DerivedSets != null)
                {
                    foreach (ItemGroup.ItemSet set in group.DerivedSets)
                    {
                        foreach (Item component in set.Items ?? new List<Item>())
                        {
                            if (component != null)
                            {
                                Link(item.ID, component.ID);
                            }
                        }
                    }
                }
                if (item.SplitSubItem != null)
                {
                    Link(item.ID, item.SplitSubItem.ID);
                }
            }
            _edgesFor = data;
            return _edges;
        }

        private static void Link(int from, int to)
        {
            if (!_edges.TryGetValue(from, out List<int> list))
            {
                _edges[from] = list = new List<int>();
            }
            list.Add(to);
        }

        private static List<T> ReadAll<T>(EntityManager em) where T : struct, IComponentData
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            using NativeArray<T> values = query.ToComponentDataArray<T>(Allocator.Temp);
            return values.ToList();
        }
    }
}
