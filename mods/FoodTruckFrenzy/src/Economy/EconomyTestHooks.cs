using System.Collections.Generic;
using System.Linq;
using FoodTruckFrenzy.Lot;
using FoodTruckFrenzy.Match;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.ShopBuilder;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Economy
{
    // Test hooks for milestone F (the harness's "call FoodTruckFrenzy.Economy.EconomyTestHooks.<Method>"). Host only;
    // every result is plain fields. Null outside a match.
    public static class EconomyTestHooks
    {
        public sealed class TruckReport
        {
            public int index;
            public int money;
            public int rerollCost;
            public float rewardFactor;
            public int crew;
            public int dish;
            public int kitSize;
            // Appliances standing on the truck's kit tiles, and how many of them have no free orthogonal neighbour.
            public int kitPlaced;
            public int kitBlocked;
            public int dispensers;
            // Standing (not carried) in the truck's kitchen or apron, where nothing clears it (user decision 2026-11-26).
            public int dispensersKept;
            public int lettersClosed;
            public int lettersOpen;
            public int rerollTriggers;
            public List<int> letterPrices = new List<int>();
            public List<int> letterAppliances = new List<int>();
            public List<Vector3> letterPositions = new List<Vector3>();
            // Appliances on tiles that must stay free (the kitchen aisle with hatch stand and spawn, door tiles, ready pad, shop stand).
            public int onReservedFreeTiles;
        }

        public sealed class EconomyReport
        {
            public int sharedMoney;
            public List<TruckReport> trucks = new List<TruckReport>();
        }

        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        public static string SetMoney(int truck, int amount)
        {
            TruckMoney.Set(Em, truck, amount);
            Debug.Log($"[FTF] Test hook: truck {truck} money set to {amount}");
            return $"truck {truck} money {amount}";
        }

        public static EconomyReport Report()
        {
            EntityManager em = Em;
            FtfLot lot = FtfLot.Host(em);
            if (lot == null || !FtfMatchRecord.TryGet(em, out SFtfMatch _))
            {
                return null;
            }
            var r = new EconomyReport { sharedMoney = TruckMoney.Shared(em) };
            Dictionary<LayoutPosition, int> occupied = TruckTiles.Occupancy(em);
            TileManager tiles = em.World.GetExistingSystem<TileManager>();
            foreach (FtfTruckSpace t in lot.Trucks)
            {
                Entity truck = FtfTrucks.Find(em, t.Index);
                int dish = truck != Entity.Null ? em.GetComponentData<CFtfTruck>(truck).Dish : 0;
                GameData.Main.TryGet(dish, out Dish d);
                var tr = new TruckReport
                {
                    index = t.Index,
                    money = TruckMoney.Get(em, t.Index),
                    rerollCost = TruckMoney.RerollCost(em, t.Index),
                    rewardFactor = FtfHandicap.RewardFactor(em, t.Index),
                    crew = truck != Entity.Null && em.HasComponent<CFtfCrewSize>(truck) ? em.GetComponentData<CFtfCrewSize>(truck).Count : 0,
                    dish = dish,
                    kitSize = StartingKits.For(d).Count,
                };
                foreach (LayoutPosition p in t.KitTiles)
                {
                    if (TruckTiles.IsOccupied(occupied, p))
                    {
                        tr.kitPlaced++;
                        if (tiles != null && !TruckTiles.HasFreeSide(tiles, t, p, occupied))
                        {
                            tr.kitBlocked++;
                        }
                    }
                }
                foreach (LayoutPosition p in t.AisleTiles.Concat(new[] { t.DoorInside, t.DoorOutside, t.ReadyPad[0], t.ReadyPad[1], t.ShopStand }))
                {
                    if (TruckTiles.IsOccupied(occupied, p))
                    {
                        tr.onReservedFreeTiles++;
                    }
                }
                r.trucks.Add(tr);
            }
            using (EntityQuery letters = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPosition) },
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
            }))
            using (NativeArray<Entity> found = letters.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    int t = FtfOwnership.TruckOf(em, lot, e);
                    if (t < 0 || t >= r.trucks.Count)
                    {
                        continue;
                    }
                    TruckReport tr = r.trucks[t];
                    if (em.HasComponent<CLetterBlueprint>(e))
                    {
                        CLetterBlueprint b = em.GetComponentData<CLetterBlueprint>(e);
                        tr.lettersClosed++;
                        tr.letterPrices.Add(b.Price);
                        tr.letterAppliances.Add(b.ApplianceID);
                    }
                    else if (em.HasComponent<CForSale>(e))
                    {
                        tr.lettersOpen++;
                        tr.letterPrices.Add(em.GetComponentData<CForSale>(e).Price);
                        tr.letterAppliances.Add(em.GetComponentData<CApplianceBlueprint>(e).Appliance);
                    }
                    tr.letterPositions.Add(em.GetComponentData<CPosition>(e).Position);
                }
            }
            foreach (TruckReport tr in r.trucks)
            {
                // Sorted, so two reports can be compared whatever the entity order.
                tr.letterAppliances.Sort();
                tr.letterPrices.Sort();
            }
            using (EntityQuery providers = em.CreateEntityQuery(typeof(CItemProvider), typeof(CPosition), typeof(CAppliance)))
            using (NativeArray<Entity> found = providers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    int t = lot.Locate(em.GetComponentData<CPosition>(e).Position, out FtfArea area);
                    if (t >= 0 && t < r.trucks.Count && ShopRules.IsServingware(em.GetComponentData<CItemProvider>(e).ProvidedItem))
                    {
                        r.trucks[t].dispensers++;
                        if (area != FtfArea.Ring && !em.HasComponent<CHeldBy>(e))
                        {
                            r.trucks[t].dispensersKept++;
                        }
                    }
                }
            }
            using (EntityQuery triggers = em.CreateEntityQuery(typeof(CRerollShopAfterDuration), typeof(CPosition)))
            using (NativeArray<Entity> found = triggers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    int t = lot.Locate(em.GetComponentData<CPosition>(e).Position, out _);
                    if (t >= 0 && t < r.trucks.Count)
                    {
                        r.trucks[t].rerollTriggers++;
                    }
                }
            }
            return r;
        }

        public sealed class HatchReport
        {
            public int truck;
            public float waitForFoodModifier;
            public float foodDeliverBonus;
            public bool bonusPatienceWhenNearby;
            public bool noTableConsumables;
            // Appliances whose effect reaches this hatch (vanilla CAffectedBy on the hatch), by owner truck.
            public int affectedByOwnTruck;
            public int affectedByOtherTrucks;
        }

        public sealed class ShopAuditReport
        {
            public int options;
            public int removed;
            // Options still offered that ShopRules says to remove: must be 0.
            public int offeredButRemovedByRules;
            public List<int> offeredButRemovedIds = new List<int>();
            // Shop letters (closed or open) for an appliance ShopRules removes: must be 0.
            public int lettersForRemoved;
            public string ap2PlateReturn;
            public string ap2GarbageDisposal;
            public List<HatchReport> hatches = new List<HatchReport>();
        }

        public static ShopAuditReport ShopAudit()
        {
            EntityManager em = Em;
            FtfLot lot = FtfLot.Host(em);
            if (lot == null)
            {
                return null;
            }
            var r = new ShopAuditReport();
            using (EntityQuery options = em.CreateEntityQuery(typeof(CShopBuilderOption)))
            using (NativeArray<CShopBuilderOption> found = options.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp))
            {
                foreach (CShopBuilderOption o in found)
                {
                    r.options++;
                    if (o.IsRemoved)
                    {
                        r.removed++;
                    }
                    else if (ShopRules.Judge(o.Appliance, out string _) == ShopVerdict.Remove)
                    {
                        r.offeredButRemovedByRules++;
                        r.offeredButRemovedIds.Add(o.Appliance);
                    }
                }
            }
            using (EntityQuery letters = em.CreateEntityQuery(new EntityQueryDesc { Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) } }))
            using (NativeArray<Entity> found = letters.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    int id = em.HasComponent<CLetterBlueprint>(e) ? em.GetComponentData<CLetterBlueprint>(e).ApplianceID : em.GetComponentData<CApplianceBlueprint>(e).Appliance;
                    if (ShopRules.Judge(id, out string _) == ShopVerdict.Remove)
                    {
                        r.lettersForRemoved++;
                    }
                }
            }
            r.ap2PlateReturn = Ap2("PlateReturn");
            r.ap2GarbageDisposal = Ap2("GarbageDisposal");
            using (EntityQuery hatches = em.CreateEntityQuery(typeof(CFtfHatch), typeof(CPartOfTableSet)))
            using (NativeArray<Entity> found = hatches.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity h in found)
                {
                    int truck = em.GetComponentData<CFtfHatch>(h).Truck;
                    var hr = new HatchReport { truck = truck, noTableConsumables = em.HasComponent<CNoTableConsumables>(h) };
                    Entity set = em.GetComponentData<CPartOfTableSet>(h).TableSet;
                    if (em.Exists(set) && em.HasComponent<CTableSetModifier>(set))
                    {
                        CTableSetModifier m = em.GetComponentData<CTableSetModifier>(set);
                        hr.waitForFoodModifier = m.PatienceModifiers.WaitForFood;
                        hr.foodDeliverBonus = m.PatienceModifiers.FoodDeliverBonus;
                        hr.bonusPatienceWhenNearby = m.PatienceModifiers.BonusPatienceWhenNearby;
                    }
                    if (em.HasComponent<CAffectedBy>(h))
                    {
                        foreach (CAffectedBy a in em.GetBuffer<CAffectedBy>(h))
                        {
                            int owner = em.Exists(a.Entity) && em.HasComponent<CPosition>(a.Entity) ? lot.Locate(em.GetComponentData<CPosition>(a.Entity).Position, out _) : -1;
                            if (owner == truck)
                            {
                                hr.affectedByOwnTruck++;
                            }
                            else
                            {
                                hr.affectedByOtherTrucks++;
                            }
                        }
                    }
                    r.hatches.Add(hr);
                }
            }
            return r;
        }

        private static string Ap2(string name)
        {
            KitchenLib.Customs.CustomGameDataObject gdo = ShopRules.FindModGdo("gmf.automationphase2", name);
            if (gdo == null)
            {
                return "absent";
            }
            using EntityQuery options = Em.CreateEntityQuery(typeof(CShopBuilderOption));
            using NativeArray<CShopBuilderOption> found = options.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
            foreach (CShopBuilderOption o in found)
            {
                if (o.Appliance == gdo.ID)
                {
                    return o.IsRemoved ? "removed" : "offered";
                }
            }
            return "not an option";
        }

        // Destroys every blueprint letter in the truck's area (a stand-in for a truck that bought or lost all its letters).
        public static string RemoveLetters(int truck)
        {
            EntityManager em = Em;
            FtfLot lot = FtfLot.Host(em);
            TileManager tiles = em.World.GetExistingSystem<TileManager>();
            int removed = 0;
            using (EntityQuery letters = em.CreateEntityQuery(new EntityQueryDesc { Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) } }))
            using (NativeArray<Entity> found = letters.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    if (FtfOwnership.TruckOf(em, lot, e) == truck)
                    {
                        ShopLetters.Destroy(em, tiles, e);
                        removed++;
                    }
                }
            }
            Debug.Log($"[FTF] Test hook: removed {removed} letters of truck {truck}");
            return $"removed {removed}";
        }

        // Adds a vanilla restaurant status (RestaurantStatus name) to the run, as GameSystemBase.AddStatus does.
        public static string AddStatus(string name)
        {
            if (!System.Enum.TryParse(name, out RestaurantStatus status))
            {
                return "no such status";
            }
            EntityManager em = Em;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<SGlobalStatusList>());
            if (query.CalculateEntityCount() != 1)
            {
                return "no status list";
            }
            SGlobalStatusList list = query.GetSingleton<SGlobalStatusList>();
            list.Add(status);
            query.SetSingleton(list);
            Debug.Log($"[FTF] Test hook: status {status} added");
            return $"status {status} added";
        }

        // How a dish is cooked, for scripting a cook in a test: its menu items with their parts (an ItemGroup's sets), and for
        // each part and each kit ingredient, the processes that turn it into something else.
        public static List<string> DishReport(int dish)
        {
            var lines = new List<string>();
            if (!GameData.Main.TryGet(dish, out Dish d))
            {
                return lines;
            }
            var seen = new HashSet<int>();
            void Describe(Item item, int depth)
            {
                if (item == null || depth > 4 || !seen.Add(item.ID))
                {
                    return;
                }
                var parts = new List<string>();
                if (item is ItemGroup group)
                {
                    foreach (ItemGroup.ItemSet set in group.DerivedSets)
                    {
                        parts.Add($"set(min {set.Min}, max {set.Max}{(set.IsMandatory ? ", mandatory" : "")}{(set.RequiresUnlock ? ", needs unlock" : "")}{(set.OrderingOnly ? ", ordering only" : "")}): {string.Join("/", set.Items.ConvertAll(i => $"{i.name}={i.ID}"))}");
                    }
                }
                var processes = new List<string>();
                foreach (Item.ItemProcess p in item.DerivedProcesses ?? new List<Item.ItemProcess>())
                {
                    processes.Add($"{p.Process?.name} {p.Duration:0.0}s -> {p.Result?.name}={p.Result?.ID}{(p.IsBad ? " (bad)" : "")}");
                }
                lines.Add($"{new string(' ', depth * 2)}{item.name}={item.ID}{(parts.Count > 0 ? " parts " + string.Join("; ", parts) : "")}{(processes.Count > 0 ? " processes " + string.Join("; ", processes) : "")}");
                if (item is ItemGroup g)
                {
                    foreach (ItemGroup.ItemSet set in g.DerivedSets)
                    {
                        foreach (Item i in set.Items)
                        {
                            Describe(i, depth + 1);
                        }
                    }
                }
                foreach (Item.ItemProcess p in item.DerivedProcesses ?? new List<Item.ItemProcess>())
                {
                    if (!p.IsBad)
                    {
                        Describe(p.Result, depth + 1);
                    }
                }
            }
            foreach (Dish.MenuItem m in d.UnlocksMenuItems ?? new List<Dish.MenuItem>())
            {
                lines.Add($"menu {m.Phase}: {m.Item?.name}={m.Item?.ID}");
                Describe(m.Item, 1);
            }
            foreach (KitItem k in StartingKits.For(d))
            {
                if (k.Ingredient != 0 && GameData.Main.TryGet(k.Ingredient, out Item i))
                {
                    Describe(i, 0);
                }
            }
            return lines;
        }

        // A parcel FTF owns (CFtfOwned) for the truck, delivered onto its back door's apron tile (a reserved tile), so
        // MoveLettersIntoTrucks has to move it: the test of letter placement now that vanilla posts no parcel in a match.
        public static string PostParcel(int truck, int appliance)
        {
            EntityManager em = Em;
            FtfTruckSpace t = FtfLot.Host(em)?.Truck(truck);
            if (t == null)
            {
                return "no such truck";
            }
            Entity e = PostHelpers.CreateApplianceParcel(em, FtfTruckSpace.World(t.DoorOutside), appliance);
            em.AddComponentData(e, new CFtfOwned { Truck = truck });
            Debug.Log($"[FTF] Test hook: parcel of {StartingKits.Name(appliance)} posted for truck {truck} at ({t.DoorOutside.x},{t.DoorOutside.y})");
            return $"parcel {appliance} for truck {truck}";
        }
    }
}
