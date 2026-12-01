using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using XLRestaurants.XL;

namespace XLRestaurants.Testing
{
    // Test hooks for MechChef's `call` command. Inert unless called.
    public static class XLRTest
    {
        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // While on, every generated map (HQ map table, seeded-run pedestal) is built XL.
        public static string ForceXL(bool on)
        {
            XLLayouts.TestForceXL = on;
            return $"force XL {on}";
        }

        public static Dictionary<string, object> Report()
        {
            EntityManager em = Em;
            var r = new Dictionary<string, object> { ["IsXL"] = XLLayouts.IsXLRun(em) };
            using (EntityQuery layout = em.CreateEntityQuery(ComponentType.ReadOnly<SLayout>(), ComponentType.ReadOnly<CBounds>()))
            {
                if (layout.CalculateEntityCount() == 1)
                {
                    Bounds b = layout.GetSingleton<CBounds>().Bounds;
                    r["MinX"] = b.min.x;
                    r["MaxX"] = b.max.x;
                    r["MinZ"] = b.min.z;
                    r["MaxZ"] = b.max.z;
                }
            }
            List<Vector3> tables = StartingTables.Positions(em);
            r["Tables"] = tables.Count;
            r["TablePositions"] = string.Join(" ", tables.Select(p => $"({p.x:F0},{p.z:F0})"));
            r["FurthestTable"] = tables.Count == 0 ? 0f : tables.Max(p => Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)));
            return r;
        }
    }

    // Logs the restaurant's tables whenever their number changes, so a run that starts with the wrong number of tables
    // (seen once in an XL play test) can be traced in Player.log.
    public class StartingTables : RestaurantSystem, IModSystem
    {
        private EntityQuery _tables;
        private int _last = -1;

        protected override void Initialise()
        {
            base.Initialise();
            _tables = GetEntityQuery(ComponentType.ReadOnly<CApplianceTable>(), ComponentType.ReadOnly<CPosition>());
        }

        protected override void OnUpdate()
        {
            int count = _tables.CalculateEntityCount();
            if (count == _last)
            {
                return;
            }
            _last = count;
            List<Vector3> positions = Positions(EntityManager);
            Debug.Log($"[XLR] Tables: {count} (XL={XLLayouts.IsXLRun(EntityManager)}) at {string.Join(" ", positions.Select(p => $"({p.x:F0},{p.z:F0})"))}");
        }

        public static List<Vector3> Positions(EntityManager em)
        {
            var list = new List<Vector3>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CApplianceTable>(), ComponentType.ReadOnly<CPosition>());
            using NativeArray<CPosition> positions = q.ToComponentDataArray<CPosition>(Allocator.Temp);
            foreach (CPosition p in positions)
            {
                list.Add(p.Position);
            }
            return list;
        }
    }
}
