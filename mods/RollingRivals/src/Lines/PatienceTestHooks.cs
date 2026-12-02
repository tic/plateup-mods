using System.Collections.Generic;
using RollingRivals.Hatch;
using RollingRivals.Match;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lines
{
    // MechChef hooks for the v0.2.1 patience changes (rr-v021-patience): per-customer line patience, the step-up window
    // bar and the lone-truck ramp. Host only; they do nothing unless called.
    public static class PatienceTestHooks
    {
        private static readonly Dictionary<Entity, float> Snapshot = new Dictionary<Entity, float>();

        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // The truck's line front to back: count, arrived count, each customer's line patience, the window customer's bar.
        public static Dictionary<string, object> Line(int truck)
        {
            List<(Entity Group, CRrInLine Place)> line = Customers(truck);
            var left = new List<float>();
            int arrived = 0;
            foreach ((Entity _, CRrInLine place) in line)
            {
                left.Add(place.LineRemaining);
                arrived += place.Arrived ? 1 : 0;
            }
            return new Dictionary<string, object>
            {
                ["Count"] = line.Count,
                ["Arrived"] = arrived,
                ["Front"] = line.Count > 0 ? line[0].Place.LineRemaining : -1f,
                ["LineRemaining"] = left,
                ["Window"] = WindowFraction(truck),
                ["StepUps"] = ApplyStepUpPatience.Count,
            };
        }

        // Remembers every line customer's patience of the truck, for CompareLine.
        public static int SnapshotLine(int truck)
        {
            Snapshot.Clear();
            foreach ((Entity group, CRrInLine place) in Customers(truck))
            {
                Snapshot[group] = place.LineRemaining;
            }
            return Snapshot.Count;
        }

        // For the customers in both the snapshot and the line now: MaxIncrease (> 0 would mean a reset), MinDrop (0 for one
        // still walking) and MaxDrop.
        public static Dictionary<string, object> CompareLine(int truck)
        {
            float maxIncrease = float.MinValue;
            float minDrop = float.MaxValue;
            float maxDrop = float.MinValue;
            int common = 0;
            foreach ((Entity group, CRrInLine place) in Customers(truck))
            {
                if (!Snapshot.TryGetValue(group, out float before))
                {
                    continue;
                }
                common++;
                maxIncrease = Mathf.Max(maxIncrease, place.LineRemaining - before);
                minDrop = Mathf.Min(minDrop, before - place.LineRemaining);
                maxDrop = Mathf.Max(maxDrop, before - place.LineRemaining);
            }
            return new Dictionary<string, object>
            {
                ["Common"] = common,
                ["MaxIncrease"] = common > 0 ? maxIncrease : 0f,
                ["MinDrop"] = common > 0 ? minDrop : 0f,
                ["MaxDrop"] = common > 0 ? maxDrop : 0f,
            };
        }

        // In one call (one frame): sets the line front's patience to frontLeft, then empties the window by setting the
        // window customer's bar to 0 (it is lost; vanilla gives up on it next frame), so the front steps up with that
        // line patience. Returns what was done.
        public static string StepUp(int truck, float frontLeft)
        {
            EntityManager em = Em;
            List<(Entity Group, CRrInLine Place)> line = Customers(truck);
            Entity window = RrWindow.Customer(em, truck);
            if (line.Count == 0 || window == Entity.Null || !em.HasComponent<CGroupAwaitingOrder>(window))
            {
                return $"truck {truck}: needs a line customer ({line.Count}) and a window customer waiting for food";
            }
            CRrInLine front = line[0].Place;
            front.LineRemaining = frontLeft;
            em.SetComponentData(line[0].Group, front);
            CPatience patience = em.GetComponentData<CPatience>(window);
            patience.RemainingTime = 0f;
            em.SetComponentData(window, patience);
            string done = $"truck {truck}: front {line[0].Group} line patience set to {frontLeft:0.000}, window {window} bar set to 0";
            Debug.Log("[RR] Test hook: " + done);
            return done;
        }

        // The window customer's bar (RemainingTime / StartTime) once its WaitForFood bar runs, else -1.
        public static float WindowFraction(int truck)
        {
            EntityManager em = Em;
            Entity group = RrWindow.Customer(em, truck);
            if (group == Entity.Null || !em.HasComponent<CPatience>(group) || !em.HasComponent<CGroupAwaitingOrder>(group))
            {
                return -1f;
            }
            CPatience p = em.GetComponentData<CPatience>(group);
            return p.Active && p.Reason == PatienceReason.WaitForFood ? p.RemainingTime / (p.StartTime > 0f ? p.StartTime : 1f) : -1f;
        }

        // The last step-up the systems applied.
        public static Dictionary<string, object> LastStepUp() => new Dictionary<string, object>
        {
            ["Truck"] = ApplyStepUpPatience.LastTruck,
            ["LineRemaining"] = ApplyStepUpPatience.LastLineRemaining,
            ["Fraction"] = ApplyStepUpPatience.LastFraction,
            ["Count"] = ApplyStepUpPatience.Count,
        };

        // Closing time now: STime.TimeOfDayUnbounded to 1, so no more customers arrive (the day ends once all are gone).
        public static string CloseDay()
        {
            EntityManager em = Em;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<STime>());
            if (q.CalculateEntityCount() != 1)
            {
                return "no STime";
            }
            STime time = q.GetSingleton<STime>();
            time.TimeOfDayUnbounded = Mathf.Max(1f, time.TimeOfDayUnbounded);
            q.SetSingleton(time);
            Debug.Log("[RR] Test hook: closing time");
            return "closed";
        }

        // Sends every customer of the truck (line and window) away at no cost.
        public static int ClearTruck(int truck)
        {
            EntityManager em = Em;
            int n = 0;
            foreach ((Entity group, CRrInLine _) in Customers(truck))
            {
                RrWindow.SendAway(em, group, "test hook");
                n++;
            }
            Entity window = RrWindow.Customer(em, truck);
            if (window != Entity.Null)
            {
                RrWindow.SendAway(em, window, "test hook");
                n++;
            }
            return n;
        }

        // The lone-truck ramp: Closed, TrucksWaiting, LoneTruck, Elapsed and each truck's Factor.
        public static Dictionary<string, object> Lone()
        {
            var factors = new List<float>();
            for (int i = 0; i < Lot.RrLot.MaxTrucks; i++)
            {
                factors.Add(LoneTruckDrain.Factor(i));
            }
            return new Dictionary<string, object>
            {
                ["Closed"] = LoneTruckDrain.Closed,
                ["TrucksWaiting"] = LoneTruckDrain.TrucksWaiting,
                ["LoneTruck"] = LoneTruckDrain.LoneTruck,
                ["Elapsed"] = LoneTruckDrain.Elapsed,
                ["Factor0"] = LoneTruckDrain.Factor(0),
                ["Factor1"] = LoneTruckDrain.Factor(1),
                ["Factors"] = factors,
            };
        }

        private static List<(Entity Group, CRrInLine Place)> Customers(int truck)
        {
            EntityManager em = Em;
            var list = new List<(Entity, CRrInLine)>();
            using EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CRrCustomer>(), ComponentType.ReadOnly<CRrInLine>() },
                None = new[] { ComponentType.ReadOnly<CGroupStartLeaving>(), ComponentType.ReadOnly<CGroupLeaving>(), ComponentType.ReadOnly<CRrLeaving>() },
            });
            using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                if (em.GetComponentData<CRrCustomer>(g).Truck == truck)
                {
                    list.Add((g, em.GetComponentData<CRrInLine>(g)));
                }
            }
            list.Sort((a, b) => a.Item2.Seq.CompareTo(b.Item2.Seq));
            return list;
        }
    }
}
