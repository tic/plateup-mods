using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AutomationPhase2.GarbageDisposal;
using AutomationPhase2.PlateReturn;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.Testing
{
    // Test hooks for MechChef's `call` command. Inert unless called.
    public static class AP2Test
    {
        private static World World => World.DefaultGameObjectInjectionWorld;
        private static EntityManager Em => World.EntityManager;

        // Runs the disposal shop filter on a throwaway shop option for the Garbage Disposal, without and then with the
        // picky eaters status (RestaurantStatus.LeaveExtendedDirt). The status is left on afterwards.
        public static Dictionary<string, object> DisposalFilter()
        {
            var r = new Dictionary<string, object>();
            FilterDisposalWithoutLeftovers filter = World.GetExistingSystem<FilterDisposalWithoutLeftovers>();
            if (filter == null || Mod.GarbageDisposalAppliance == null)
            {
                r["Error"] = "filter or appliance missing";
                return r;
            }
            MethodInfo run = typeof(FilterDisposalWithoutLeftovers).GetMethod("Filter", BindingFlags.Instance | BindingFlags.NonPublic);
            r["PickyBefore"] = HasStatus(RestaurantStatus.LeaveExtendedDirt);
            r["RemovedWithoutPicky"] = RunOnce(filter, run);
            AddStatus(RestaurantStatus.LeaveExtendedDirt);
            r["PickyAfter"] = HasStatus(RestaurantStatus.LeaveExtendedDirt);
            r["RemovedWithPicky"] = RunOnce(filter, run);
            return r;
        }

        private static bool RunOnce(FilterDisposalWithoutLeftovers filter, MethodInfo run)
        {
            EntityManager em = Em;
            Entity e = em.CreateEntity();
            em.AddComponentData(e, new CShopBuilderOption(GameData.Main.Get<Appliance>(Mod.GarbageDisposalAppliance.ID)));
            run.Invoke(filter, null);
            bool removed = em.GetComponentData<CShopBuilderOption>(e).IsRemoved;
            em.DestroyEntity(e);
            return removed;
        }

        private static bool HasStatus(RestaurantStatus status)
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<SGlobalStatusList>());
            return q.CalculateEntityCount() == 1 && q.GetSingleton<SGlobalStatusList>().Has(status);
        }

        private static void AddStatus(RestaurantStatus status)
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadWrite<SGlobalStatusList>());
            if (q.CalculateEntityCount() != 1)
            {
                return;
            }
            SGlobalStatusList list = q.GetSingleton<SGlobalStatusList>();
            list.Add(status);
            q.SetSingleton(list);
        }

        // Couriers walking to a Plate Return, and the plate models the carried-plates view attached to their customer
        // views (the same path a client takes): how many carry plates (and how many plates), are attached, are visible,
        // carry a two-plate stack, have a model whose plate count differs from the courier's, how far each model is from
        // its customer, and how often a model was rebuilt with the same plates (a visible flicker; should be 0).
        public static Dictionary<string, object> Couriers()
        {
            EntityManager em = Em;
            var r = new Dictionary<string, object>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlateReturnCourier>(), ComponentType.ReadOnly<CPosition>());
            using NativeArray<Entity> couriers = q.ToEntityArray(Allocator.Temp);
            int carrying = 0, attached = 0, rendered = 0, plates = 0, stacked = 0, stackMismatch = 0;
            float worstGap = 0f;
            var lines = new List<string>();
            foreach (Entity c in couriers)
            {
                CPlateReturnCourier courier = em.GetComponentData<CPlateReturnCourier>(c);
                Vector3 pos = em.GetComponentData<CPosition>(c).Position;
                string line = $"c{c.Index} items={courier.ItemID}+{courier.ItemID2} count={courier.Count}";
                if (courier.ItemID != 0)
                {
                    carrying++;
                    plates += courier.Count;
                    if (em.HasComponent<CLinkedView>(c)
                        && CarriedPlatesView.Attached.TryGetValue(em.GetComponentData<CLinkedView>(c).Identifier.Identifier, out GameObject plate) && plate != null)
                    {
                        attached++;
                        Vector3 vp = plate.transform.position;
                        float gap = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(vp.x, vp.z));
                        worstGap = Mathf.Max(worstGap, gap);
                        bool visible = plate.activeInHierarchy && plate.GetComponentsInChildren<Renderer>().Any(x => x.enabled);
                        if (visible)
                        {
                            rendered++;
                        }
                        // Each carried plate is its own prefab instance named "<ChildName> ..."; the upper ones are children.
                        int models = plate.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith(CarriedPlatesView.ChildName));
                        if (models != courier.Count)
                        {
                            stackMismatch++;
                        }
                        if (models > 1)
                        {
                            stacked++;
                        }
                        line += $" plate=({vp.x:F1},{vp.y:F2},{vp.z:F1}) gap={gap:F2} visible={visible} models={models}";
                    }
                }
                lines.Add(line);
            }
            r["Couriers"] = couriers.Length;
            r["Carrying"] = carrying;
            r["Attached"] = attached;
            r["Rendered"] = rendered;
            r["WorstGap"] = worstGap;
            r["AttachedTotal"] = CarriedPlatesView.Attached.Count;
            r["Plates"] = plates;
            r["Stacked"] = stacked;
            r["StackMismatch"] = stackMismatch;
            r["Rebuilds"] = CarriedPlatesView.Rebuilds;
            r["Detail"] = string.Join("; ", lines);
            return r;
        }

        // Takes the order of every group ringing the bell, and serves every group that is waiting for food without cooking: marks each unsatisfied request satisfied and
        // queues the dish's dirty plate on the group's table set, which is what accepting the delivered dish does
        // (AcceptIntoOrderSatisfaction + AddDirtItems). No dish appears on the table; the group eats and leaves as usual.
        public static Dictionary<string, object> ServeAll() => Serve(1);

        // ServeAll, but every served dish leaves two dirty plates, as when a customer has had a second meal: each
        // member then has two plates to return.
        public static Dictionary<string, object> ServeAllDouble() => Serve(2);

        // Member shares of a table's plates (RunPlateReturnTrips.Share) for a few group sizes, as "plates/members=a,b,..".
        public static Dictionary<string, object> Shares()
        {
            var r = new Dictionary<string, object>();
            foreach ((int plates, int members) in new[] { (1, 1), (2, 1), (3, 2), (4, 2), (5, 4), (8, 4) })
            {
                int shared = Mathf.Min(plates, members * PlateReturnRules.MaxCarry);
                var s = new List<string>();
                for (int i = 0; i < members; i++)
                {
                    s.Add(RunPlateReturnTrips.Share(shared, members, i).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                r[$"p{plates}m{members}"] = string.Join(",", s);
            }
            return r;
        }

        private static Dictionary<string, object> Serve(int platesPerDish)
        {
            EntityManager em = Em;
            int groups = 0, requests = 0, prompted = 0;
            // Take the orders of groups ringing the bell (what a player's Act on the table does).
            using (EntityQuery ready = em.CreateEntityQuery(ComponentType.ReadOnly<CGroupReadyToOrder>(), ComponentType.Exclude<CGroupPromptedForOrder>()))
            {
                using NativeArray<Entity> readyGroups = ready.ToEntityArray(Allocator.Temp);
                foreach (Entity g in readyGroups)
                {
                    em.AddComponent<CGroupPromptedForOrder>(g);
                    prompted++;
                }
            }
            using EntityQuery tables = em.CreateEntityQuery(ComponentType.ReadOnly<COccupiedByGroup>());
            using NativeArray<Entity> sets = tables.ToEntityArray(Allocator.Temp);
            foreach (Entity set in sets)
            {
                Entity group = em.GetComponentData<COccupiedByGroup>(set).Group;
                if (group == Entity.Null || !em.Exists(group) || !em.HasComponent<CWaitingForItem>(group) || !em.HasComponent<CDirtItem>(set))
                {
                    continue;
                }
                DynamicBuffer<CWaitingForItem> waiting = em.GetBuffer<CWaitingForItem>(group);
                bool any = false;
                for (int i = 0; i < waiting.Length; i++)
                {
                    CWaitingForItem w = waiting[i];
                    if (w.Satisfied)
                    {
                        continue;
                    }
                    w.Satisfied = true;
                    waiting[i] = w;
                    any = true;
                    requests++;
                    if (GameData.Main.TryGet(w.ItemID, out Item item, warn_if_fail: false) && item.DirtiesTo != null)
                    {
                        for (int n = 0; n < platesPerDish; n++)
                        {
                            em.GetBuffer<CDirtItem>(set).Add(new CDirtItem { ID = item.DirtiesTo.ID });
                        }
                    }
                }
                if (any)
                {
                    groups++;
                }
            }
            return new Dictionary<string, object> { ["Prompted"] = prompted, ["Groups"] = groups, ["Requests"] = requests };
        }

        // Plates held by every placed Plate Return, and where the returns are.
        public static Dictionary<string, object> Returns()
        {
            EntityManager em = Em;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlateReturn>(), ComponentType.ReadOnly<CPosition>());
            using NativeArray<Entity> returns = q.ToEntityArray(Allocator.Temp);
            int total = 0;
            var lines = new List<string>();
            foreach (Entity e in returns)
            {
                if (!PlateReturnRules.IsPlacedReturn(em, e))
                {
                    continue;
                }
                int n = PlateReturnRules.Items(em, e).Count;
                total += n;
                Vector3 p = em.GetComponentData<CPosition>(e).Position;
                lines.Add($"r{e.Index}@({p.x:F0},{p.z:F0})={n}");
            }
            return new Dictionary<string, object> { ["Returns"] = lines.Count, ["Plates"] = total, ["Detail"] = string.Join(" ", lines) };
        }

    }
}
