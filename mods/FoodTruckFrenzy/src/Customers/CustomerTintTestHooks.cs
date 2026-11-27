using System.Collections.Generic;
using FoodTruckFrenzy.Match;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Customers
{
    // Test hooks for the customer tint (the harness's "call FoodTruckFrenzy.Customers.CustomerTintTestHooks.<Method>").
    // Host only: they read host ECS state and this machine's views, which the host draws with the same code a client runs.
    public static class CustomerTintTestHooks
    {
        private const float Tolerance = 0.01f;
        private static readonly int Color0 = Shader.PropertyToID("_Color0");

        public sealed class CustomerReport
        {
            public int truck;
            public int transfers;
            public int firstTruck;
            public int expectedHue;
            public bool view;
            public int viewTruck;
            public int viewHue;
            public int bodyRenderers;
            // Body renderers whose _Color0 block is the expected blend (computed here) of their material's colour and the
            // first truck's colour.
            public int bodyMatching;
            // The truck hue (among this match's trucks) nearest to the first body renderer's drawn colour, -1 if none.
            public int nearestTruckHue;
            public string drawn;
            public bool ok;
        }

        public sealed class Report
        {
            public int customers;
            public int withView;
            public int ok;
            // Views with a tint that is not the first truck's colour.
            public int wrong;
            // Views with no tint at all.
            public int untinted;
            // Customers that have moved to another truck, and how many of them still wear their first truck's colour.
            public int transferred;
            public int transferredOk;
            // Transferred customers whose first truck is still their current one (must be 0: CFtfFirstTruck lost).
            public int transferredSameTruck;
            // Transferred customers not wearing their first truck's colour (must be 0).
            public int transferredNotOk;
            // Different first trucks among the customers that are right.
            public int trucksSeen;
            // Customer views on this machine wearing a tint, whatever the scene (0 outside a match).
            public int tintedViews;
            public int customerViews;
            public string firstProblem;
            public List<CustomerReport> list = new List<CustomerReport>();
        }

        // percent: the customerTintPercent the scenario set. The expected colour is computed here from that, the material's
        // own _Color0 and the hue (HSVToRGB(0.05 hue, 0.75, 0.75), vanilla's palette), not with the tint's own helpers.
        public static Report Check(int percent)
        {
            var report = new Report();
            Dictionary<ViewIdentifier, IObjectView> views = Views();
            CountViews(views, report);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (!FtfMatchRecord.TryGet(em, out SFtfMatch match))
            {
                return report;
            }
            var truckHues = new List<int>();
            var hueOf = new Dictionary<int, int>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity t = FtfTrucks.Find(em, i);
                if (t != Entity.Null)
                {
                    hueOf[i] = FtfTrucks.Hue(em, t, i);
                    truckHues.Add(hueOf[i]);
                }
            }
            var block = new MaterialPropertyBlock();
            var seen = new HashSet<int>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfCustomer>(), ComponentType.ReadOnly<CGroupMember>());
            using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                CFtfCustomer c = em.GetComponentData<CFtfCustomer>(group);
                int first = em.HasComponent<CFtfFirstTruck>(group) ? em.GetComponentData<CFtfFirstTruck>(group).Truck : -2;
                DynamicBuffer<CGroupMember> members = em.GetBuffer<CGroupMember>(group);
                for (int m = 0; m < members.Length; m++)
                {
                    var r = new CustomerReport
                    {
                        truck = c.Truck, transfers = c.Transfers, firstTruck = first,
                        expectedHue = hueOf.TryGetValue(first, out int h) ? h : -1, viewTruck = -1, viewHue = -1, nearestTruckHue = -1,
                    };
                    report.customers++;
                    if (c.Transfers > 0)
                    {
                        report.transferred++;
                        if (first == c.Truck)
                        {
                            report.transferredSameTruck++;
                        }
                    }
                    CustomerView cv = ViewOf(em, members[m].Customer, views);
                    if (cv != null)
                    {
                        r.view = true;
                        report.withView++;
                        Inspect(cv, r, block, truckHues, percent / 100f);
                    }
                    r.ok = r.view && r.expectedHue >= 0 && r.viewTruck == first && r.viewHue == r.expectedHue && r.bodyRenderers > 0
                        && r.bodyMatching == r.bodyRenderers && r.nearestTruckHue == r.expectedHue;
                    if (r.ok)
                    {
                        report.ok++;
                        seen.Add(first);
                        if (c.Transfers > 0)
                        {
                            report.transferredOk++;
                        }
                    }
                    else if (r.view && r.viewTruck < 0)
                    {
                        report.untinted++;
                    }
                    else if (r.view)
                    {
                        report.wrong++;
                    }
                    if (!r.ok && r.view)
                    {
                        report.firstProblem ??= $"truck {c.Truck} transfers {c.Transfers} first {first} expected hue {r.expectedHue}: view truck {r.viewTruck} hue {r.viewHue}, "
                            + $"body {r.bodyMatching}/{r.bodyRenderers}, nearest {r.nearestTruckHue}, drawn {r.drawn}";
                    }
                    report.list.Add(r);
                }
            }
            report.trucksSeen = seen.Count;
            report.transferredNotOk = report.transferred - report.transferredOk;
            return report;
        }

        // Feeds one tinted customer view a second tint code for another truck and hue, through the path a code takes on
        // every machine (IUpdatableObject.UpdateData on its CustomerNameSubview, so the Harmony postfix runs). Returns
        // "kept truck T hue H" if the view still wears its first tint afterwards, else what it changed to.
        public static string SendSecondCode()
        {
            Dictionary<ViewIdentifier, IObjectView> views = Views();
            if (views == null)
            {
                return "no view registry";
            }
            foreach (IObjectView v in views.Values)
            {
                if (!(v is CustomerView cv) || cv == null || !(cv.GetComponent<CustomerTint>() is CustomerTint t) || !t.IsSet)
                {
                    continue;
                }
                CustomerNameSubview sub = cv.GetComponentInChildren<CustomerNameSubview>(true);
                if (sub == null)
                {
                    return "no name subview";
                }
                int truck = t.Truck, hue = t.Hue;
                int otherTruck = (truck + 1) % 4, otherHue = (hue + 10) % 20;
                ((IUpdatableObject)sub).UpdateData(new CustomerNameSubview.ViewData { Name = "", CustomOrder = -(2 + otherTruck * 20 + otherHue) });
                return t.Truck == truck && t.Hue == hue ? $"kept truck {truck} hue {hue}" : $"changed to truck {t.Truck} hue {t.Hue}";
            }
            return "no tinted customer view";
        }

        // Every renderer of one tinted customer view, for the docs.
        public static string Describe()
        {
            Dictionary<ViewIdentifier, IObjectView> views = Views();
            if (views == null)
            {
                return "no view registry";
            }
            foreach (IObjectView v in views.Values)
            {
                if (v is CustomerView cv && cv != null && cv.GetComponent<CustomerTint>() is CustomerTint t && t.IsSet)
                {
                    return CustomerTint.Describe(t);
                }
            }
            return "no tinted customer view";
        }

        private static CustomerView ViewOf(EntityManager em, Entity member, Dictionary<ViewIdentifier, IObjectView> views)
        {
            if (views == null || !em.HasComponent<CLinkedView>(member)
                || !views.TryGetValue(em.GetComponentData<CLinkedView>(member).Identifier, out IObjectView v))
            {
                return null;
            }
            return v is CustomerView cv && cv != null ? cv : null;
        }

        private static void Inspect(CustomerView cv, CustomerReport r, MaterialPropertyBlock block, List<int> truckHues, float strength)
        {
            CustomerTint tint = cv.GetComponent<CustomerTint>();
            if (tint == null || !tint.IsSet)
            {
                return;
            }
            r.viewTruck = tint.Truck;
            r.viewHue = tint.Hue;
            r.bodyRenderers = tint.Body.Count;
            Color target = Color.HSVToRGB(0.05f * Mathf.Max(0, r.expectedHue), 0.75f, 0.75f);
            foreach (Renderer body in tint.Body)
            {
                if (body == null)
                {
                    continue;
                }
                body.GetPropertyBlock(block);
                if (block.isEmpty)
                {
                    continue;
                }
                Color drawn = block.GetColor(Color0);
                Color own = body.sharedMaterial.GetColor(Color0);
                Color expected = own + (target - own) * strength;
                if (r.drawn == null)
                {
                    r.drawn = $"{drawn.r:0.00},{drawn.g:0.00},{drawn.b:0.00}";
                    r.nearestTruckHue = Nearest(drawn, truckHues);
                }
                if (Mathf.Abs(drawn.r - expected.r) < Tolerance && Mathf.Abs(drawn.g - expected.g) < Tolerance && Mathf.Abs(drawn.b - expected.b) < Tolerance)
                {
                    r.bodyMatching++;
                }
            }
        }

        private static int Nearest(Color c, List<int> hues)
        {
            Color.RGBToHSV(c, out float h, out _, out _);
            int best = -1;
            float bestD = float.MaxValue;
            foreach (int hue in hues)
            {
                float d = Mathf.Abs(h - 0.05f * hue);
                d = Mathf.Min(d, 1f - d);
                if (d < bestD)
                {
                    bestD = d;
                    best = hue;
                }
            }
            return best;
        }

        private static void CountViews(Dictionary<ViewIdentifier, IObjectView> views, Report report)
        {
            if (views == null)
            {
                return;
            }
            foreach (IObjectView v in views.Values)
            {
                if (v is CustomerView cv && cv != null)
                {
                    report.customerViews++;
                    if (cv.GetComponent<CustomerTint>() is CustomerTint t && t.IsSet)
                    {
                        report.tintedViews++;
                    }
                }
            }
        }

        private static Dictionary<ViewIdentifier, IObjectView> Views() =>
            World.DefaultGameObjectInjectionWorld?.GetExistingSystem<EntityViewManager>()?.EntityViews;
    }
}
