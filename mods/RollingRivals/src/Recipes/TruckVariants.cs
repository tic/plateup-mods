using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kitchen;
using KitchenData;
using Kitchen.Layouts;
using KitchenMods;
using RollingRivals.Lines;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Recipes
{
    // v0.2.1-C: on a truck entity, the variants (DishVariants.For(dish) indices) its customers may order today. Written
    // by CheckTruckVariants on the first frame of each day's service; Day is the SDay it was checked for.
    public struct CRrVariants : IComponentData, IModComponent
    {
        public int Day;
        public int Mask;
        public int Count;
    }

    // On an RR customer group that ordered a variant: which one (index into DishVariants.For(dish)) and its ingredient.
    // SettleCustomerPayments pays it RrConfig.VariantPaymentMultiplier times the base payment.
    public struct CRrVariantOrder : IComponentData, IModComponent
    {
        public int Variant;
        public int Ingredient;
    }

    // Host: the capability check at the start of each day (roadmap v0.2.1-C). A variant is enabled for a truck when, among
    // the appliances standing inside its truck or on its own apron (carried ones were put down by RrMatchFlow.StartDay),
    // every item the variant's card needs has a provider (the appliance's CItemProvider / CVariableProvider items, or
    // an Item whose DedicatedProvider it is) and every process it needs has an appliance doing it (Processes with a
    // Validity other than DoesNotRegister, as vanilla HandleNewDish counts them). Players opt out by removing the
    // appliance; the next day's check sees it.
    public class CheckTruckVariants : GameSystemBase, IModSystem
    {
        private EntityQuery _trucks;
        private EntityQuery _appliances;

        protected override void Initialise()
        {
            base.Initialise();
            _trucks = GetEntityQuery(typeof(CRrTruck));
            _appliances = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CAppliance), typeof(CPosition) },
                None = new ComponentType[] { typeof(CHeldBy), typeof(CHeldAppliance) },
            });
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager) || !RrPhases.TryGet(EntityManager, out SRrPhase phase) || phase.Phase != RrPhase.Service)
            {
                return;
            }
            int day = GetOrDefault<SDay>().Day;
            using NativeArray<Entity> trucks = _trucks.ToEntityArray(Allocator.Temp);
            List<int>[] present = null;
            foreach (Entity t in trucks)
            {
                if (Require(t, out CRrVariants checkedDay) && checkedDay.Day == day)
                {
                    continue;
                }
                if (present == null && day <= 1)
                {
                    TruckVariants.ResetCounters();
                }
                present ??= Present();
                CRrTruck truck = EntityManager.GetComponentData<CRrTruck>(t);
                List<int> here = truck.Index >= 0 && truck.Index < present.Length ? present[truck.Index] : new List<int>();
                CRrVariants result = TruckVariants.Check(truck.Dish, here, out string describe);
                result.Day = day;
                Set(t, result);
                Debug.Log($"[RR] Variants truck {truck.Index} day {day}: {result.Count} enabled; {describe}");
            }
        }

        // Appliance IDs standing in each truck's kitchen or apron.
        private List<int>[] Present()
        {
            var present = new List<int>[RrLot.MaxTrucks];
            for (int i = 0; i < present.Length; i++)
            {
                present[i] = new List<int>();
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return present;
            }
            using NativeArray<CAppliance> apps = _appliances.ToComponentDataArray<CAppliance>(Allocator.Temp);
            using NativeArray<CPosition> pos = _appliances.ToComponentDataArray<CPosition>(Allocator.Temp);
            for (int i = 0; i < apps.Length; i++)
            {
                int truck = lot.Locate(pos[i].Position, out RrArea area);
                if (truck >= 0 && truck < present.Length && (area == RrArea.Truck || area == RrArea.Apron))
                {
                    present[truck].Add(apps[i].ID);
                }
            }
            return present;
        }
    }

    public static class TruckVariants
    {
        // Counters for the test hook and the log, per truck, for the whole process (reset by a new match's first check).
        public static readonly int[] VariantOrders = new int[RrLot.MaxTrucks];
        public static readonly int[] PlainOrders = new int[RrLot.MaxTrucks];
        public static readonly int[] VariantPaid = new int[RrLot.MaxTrucks];

        // Which of the dish's variants the appliances (IDs) allow, and a description for the log.
        public static CRrVariants Check(int dish, List<int> applianceIds, out string describe)
        {
            var result = new CRrVariants();
            var items = new HashSet<int>();
            var processes = new HashSet<int>();
            foreach (int id in applianceIds)
            {
                if (!GameData.Main.TryGet(id, out Appliance a))
                {
                    continue;
                }
                items.UnionWith(Economy.TruckShopPicker.ProvidedItems(a));
                foreach (Appliance.ApplianceProcesses p in a.Processes ?? new List<Appliance.ApplianceProcesses>())
                {
                    if (p.Process != null && p.Validity != ProcessValidity.DoesNotRegister)
                    {
                        processes.Add(p.Process.ID);
                    }
                }
            }
            var parts = new List<string>();
            foreach (DishVariants.Variant v in DishVariants.For(dish))
            {
                var missing = v.NeededItems.Where(i => !items.Contains(i.ID)).Select(i => i.name)
                    .Concat(v.NeededProcesses.Where(p => !processes.Contains(p.ID)).Select(p => p.name)).ToList();
                if (missing.Count == 0 && v.Index < 31)
                {
                    result.Mask |= 1 << v.Index;
                    result.Count++;
                    parts.Add($"{v.Name} on");
                }
                else
                {
                    parts.Add($"{v.Name} off (missing {string.Join(", ", missing)})");
                }
            }
            describe = parts.Count == 0 ? "the dish has no variants" : string.Join("; ", parts);
            return result;
        }

        // The variants the truck may serve today (empty before the day's check).
        public static List<DishVariants.Variant> Enabled(EntityManager em, int truckIndex, out int dish)
        {
            var list = new List<DishVariants.Variant>();
            dish = 0;
            Entity truck = RrTrucks.Find(em, truckIndex);
            if (truck == Entity.Null || !em.HasComponent<CRrVariants>(truck))
            {
                return list;
            }
            dish = em.GetComponentData<CRrTruck>(truck).Dish;
            CRrVariants v = em.GetComponentData<CRrVariants>(truck);
            if (v.Day != RrMatchRecord.Day(em))
            {
                return list;
            }
            foreach (DishVariants.Variant x in DishVariants.For(dish))
            {
                if (x.Index < 31 && (v.Mask & (1 << x.Index)) != 0)
                {
                    list.Add(x);
                }
            }
            return list;
        }

        // The order being assigned (AssignMenuRequests.AddItemToGroupMember, main thread): the rolled variant, if any.
        internal static DishVariants.Variant Pending;
        internal static bool Applied;

        internal static void BeginOrder(EntityManager em, Entity group, MenuPhase phase)
        {
            Pending = null;
            Applied = false;
            if (phase != MenuPhase.Main || !RRFeatures.IsMatch(em) || !em.Exists(group) || !em.HasComponent<CRrCustomer>(group))
            {
                return;
            }
            int truck = em.GetComponentData<CRrCustomer>(group).Truck;
            List<DishVariants.Variant> enabled = Enabled(em, truck, out _);
            if (enabled.Count == 0 || RrLines.Roll() >= Cards.RrCardEffects.VariantChance(RrConfig.VariantOrderChance))
            {
                if (truck >= 0 && truck < PlainOrders.Length)
                {
                    PlainOrders[truck]++;
                }
                return;
            }
            Pending = enabled[Mathf.Min(enabled.Count - 1, (int)(RrLines.Roll() * enabled.Count))];
        }

        internal static void EndOrder(EntityContext ctx, EntityManager em, Entity group)
        {
            DishVariants.Variant v = Pending;
            bool applied = Applied;
            Pending = null;
            Applied = false;
            if (v == null)
            {
                return;
            }
            int truck = em.Exists(group) && em.HasComponent<CRrCustomer>(group) ? em.GetComponentData<CRrCustomer>(group).Truck : -1;
            if (!applied)
            {
                Debug.LogWarning($"[RR] Variant {v.Name} rolled for truck {truck} but its main was not ordered; the order stays plain");
                return;
            }
            ctx.Set(group, new CRrVariantOrder { Variant = v.Index, Ingredient = v.Ingredient });
            if (truck >= 0 && truck < VariantOrders.Length)
            {
                VariantOrders[truck]++;
            }
            Debug.Log($"[RR] Variant order at truck {truck}: {v.Name}");
        }

        // The variant the truck's window customer ordered (the group being paid this frame), or null.
        public static bool WindowCustomerOrderedVariant(EntityManager em, int truck)
        {
            Entity group = Hatch.RrWindow.Customer(em, truck);
            return group != Entity.Null && em.HasComponent<CRrVariantOrder>(group);
        }

        public static void ResetCounters()
        {
            for (int i = 0; i < VariantOrders.Length; i++)
            {
                VariantOrders[i] = 0;
                PlainOrders[i] = 0;
                VariantPaid[i] = 0;
            }
        }
    }

    [HarmonyPatch(typeof(AssignMenuRequests), nameof(AssignMenuRequests.AddItemToGroupMember))]
    internal static class VariantAddItemToGroupMember
    {
        private static void Prefix(AssignMenuRequests __instance, Entity group, MenuPhase phase) =>
            TruckVariants.BeginOrder(__instance.EntityManager, group, phase);

        private static void Postfix(AssignMenuRequests __instance, EntityContext ctx, Entity group) =>
            TruckVariants.EndOrder(ctx, __instance.EntityManager, group);
    }

    // The rolled variant's configuration replaces vanilla's random one for its menu item (the main, or the item the main
    // always orders with it, e.g. Fajitas' tortilla).
    [HarmonyPatch(typeof(ItemSetView), nameof(ItemSetView.GetRandomConfiguration))]
    internal static class VariantConfiguration
    {
        private static bool Prefix(int group, HashSet<int> available_ingredients, ref ItemList __result)
        {
            DishVariants.Variant v = TruckVariants.Pending;
            if (v == null || TruckVariants.Applied || group != v.MenuItem)
            {
                return true;
            }
            __result = DishVariants.Configuration(v, available_ingredients);
            TruckVariants.Applied = true;
            return false;
        }
    }

    // Test hooks (the harness's "call RollingRivals.Recipes.VariantTestHooks.<Method>"). Host only.
    public static class VariantTestHooks
    {
        public sealed class TruckReport
        {
            public int index;
            public int dish;
            public int variants;
            public string names;
            public int checkedDay;
            public int enabled;
            public string enabledNames;
            public int variantOrders;
            public int plainOrders;
            public int variantPaid;
        }

        public sealed class Report
        {
            public int day;
            public float orderChance;
            public float paymentMultiplier;
            public List<TruckReport> trucks = new List<TruckReport>();
        }

        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        public static Report Trucks()
        {
            EntityManager em = Em;
            var r = new Report { day = RrMatchRecord.Day(em), orderChance = RrConfig.VariantOrderChance, paymentMultiplier = RrConfig.VariantPaymentMultiplier };
            if (!RrMatchRecord.TryGet(em, out SRrMatch match))
            {
                return r;
            }
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity t = RrTrucks.Find(em, i);
                if (t == Entity.Null)
                {
                    continue;
                }
                int dish = em.GetComponentData<CRrTruck>(t).Dish;
                List<DishVariants.Variant> all = DishVariants.For(dish);
                CRrVariants v = em.HasComponent<CRrVariants>(t) ? em.GetComponentData<CRrVariants>(t) : new CRrVariants { Day = -1 };
                List<DishVariants.Variant> on = TruckVariants.Enabled(em, i, out _);
                r.trucks.Add(new TruckReport
                {
                    index = i,
                    dish = dish,
                    variants = all.Count,
                    names = string.Join(", ", all.Select(x => x.Name)),
                    checkedDay = v.Day,
                    enabled = on.Count,
                    enabledNames = string.Join(", ", on.Select(x => x.Name)),
                    variantOrders = TruckVariants.VariantOrders[i],
                    plainOrders = TruckVariants.PlainOrders[i],
                    variantPaid = TruckVariants.VariantPaid[i],
                });
            }
            return r;
        }

        public static string ResetCounters()
        {
            TruckVariants.ResetCounters();
            return "reset";
        }

        // Places the appliance (display name or GDO name) on a free tile of the truck's apron (or kitchen) as a parcel
        // opening does. Returns the tile, or an error.
        public static Dictionary<string, object> Place(int truck, string appliance)
        {
            EntityManager em = Em;
            Appliance a = Find(appliance);
            RrLot lot = RrLot.Host(em);
            TileManager tiles = World.DefaultGameObjectInjectionWorld.GetExistingSystem<TileManager>();
            RrTruckSpace t = lot?.Truck(truck);
            if (a == null || t == null || tiles == null)
            {
                return new Dictionary<string, object> { ["ok"] = false, ["error"] = $"appliance {(a != null ? "found" : "missing")}, truck {(t != null ? "found" : "missing")}" };
            }
            LayoutPosition? tile = TruckTiles.FreeTile(tiles, t, TruckTiles.Occupancy(em));
            if (tile == null)
            {
                return new Dictionary<string, object> { ["ok"] = false, ["error"] = "no free tile" };
            }
            Vector3 p = RrTruckSpace.World(tile.Value);
            Entity e = em.CreateEntity();
            em.AddComponentData(e, new CCreateAppliance { ID = a.ID });
            em.AddComponentData(e, new CPosition(p));
            tiles.SetOccupant(p, e);
            Debug.Log($"[RR] Test hook: {a.name} placed for truck {truck} at ({p.x:0},{p.z:0})");
            return new Dictionary<string, object> { ["ok"] = true, ["x"] = p.x, ["z"] = p.z };
        }

        // Destroys every such appliance standing in the truck's kitchen or apron. Returns how many.
        public static Dictionary<string, object> Remove(int truck, string appliance)
        {
            EntityManager em = Em;
            Appliance a = Find(appliance);
            RrLot lot = RrLot.Host(em);
            TileManager tiles = World.DefaultGameObjectInjectionWorld.GetExistingSystem<TileManager>();
            if (a == null || lot == null)
            {
                return new Dictionary<string, object> { ["removed"] = -1 };
            }
            int n = 0;
            using EntityQuery q = em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition));
            using NativeArray<Entity> es = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in es)
            {
                if (em.GetComponentData<CAppliance>(e).ID != a.ID)
                {
                    continue;
                }
                Vector3 p = em.GetComponentData<CPosition>(e).Position;
                if (lot.Locate(p, out RrArea area) != truck || (area != RrArea.Truck && area != RrArea.Apron))
                {
                    continue;
                }
                if (tiles != null && tiles.GetOccupant(p) == e)
                {
                    tiles.SetOccupant(p, Entity.Null);
                }
                em.DestroyEntity(e);
                n++;
            }
            Debug.Log($"[RR] Test hook: removed {n} {a.name} from truck {truck}");
            return new Dictionary<string, object> { ["removed"] = n };
        }

        private static Appliance Find(string name) =>
            GameData.Main.Get<Appliance>().FirstOrDefault(x => x.name == name) ?? GameData.Main.Get<Appliance>().FirstOrDefault(x => SafeName(x) == name);

        private static string SafeName(Appliance a)
        {
            try
            {
                return a.Name;
            }
            catch (System.Exception)
            {
                return "";
            }
        }
    }
}
