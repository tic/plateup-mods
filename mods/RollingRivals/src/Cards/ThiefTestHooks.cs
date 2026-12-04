using System.Collections.Generic;
using Kitchen;
using RollingRivals.Customers;
using RollingRivals.Hatch;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace RollingRivals.Cards
{
    // Test hooks for 5 Finger Discount and I'll Eat Anything (MechChef's `call`). Host side; each does nothing unless called.
    public static class ThiefTestHooks
    {
        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // Sends a thief to the truck's window now (as a successful roll would). Returns the group, or why not.
        public static string Spawn(int truck)
        {
            EntityManager em = Em;
            float now = ThiefSystem.Now;
            Entity group = Thieves.Spawn(em, truck, now);
            return group == Entity.Null ? "no thief" : $"thief {group.Index} for truck {truck}";
        }

        public static string Reset()
        {
            ThiefStats.Reset();
            EatAnythingStats.Reset();
            return "reset";
        }

        // Thieves on the lot, their speeds and tints, the trucks' hues, what happened, every truck's money and what sits
        // at each window. Speeds: CCustomer.Speed (ECS) and, from the views on this machine, each customer view's
        // NavMeshAgent speed grouped by its tint hue (the thief's hue vs the trucks').
        public static Dictionary<string, object> Report()
        {
            EntityManager em = Em;
            var r = new Dictionary<string, object>
            {
                { "thievesCard", RrCardEffects.Thieves },
                { "eatAnythingCard", RrCardEffects.EatAnything },
                { "chance", RrConfig.ThiefChance },
                { "rolls", ThiefStats.Rolls },
                { "spawned", ThiefStats.Spawned },
                { "stole", ThiefStats.Stole },
                { "emptyHanded", ThiefStats.EmptyHanded },
                { "gaveUp", ThiefStats.GaveUp },
                { "violations", ThiefStats.Violations },
                { "lastViolation", ThiefStats.LastViolation },
                { "lastSteal", ThiefStats.LastSteal },
                { "offered", EatAnythingStats.Offered },
                { "wrongPaid", EatAnythingStats.WrongPaid },
                { "unusedHue", Thieves.UnusedHue(em) },
            };
            var truckHues = new List<int>();
            var money = new List<int>();
            var windowItems = new List<int>();
            for (int i = 0; i < RrLot.MaxTrucks; i++)
            {
                Entity truck = RrTrucks.Find(em, i);
                if (truck == Entity.Null)
                {
                    continue;
                }
                truckHues.Add(RrTrucks.Hue(em, truck, i));
                money.Add(Economy.TruckMoney.Get(em, i));
                int items = 0;
                foreach (Entity h in Thieves.WindowHolders(em, i))
                {
                    items += em.GetComponentData<CItemHolder>(h).HeldItem != Entity.Null ? 1 : 0;
                }
                windowItems.Add(items);
            }
            r["truckHues"] = truckHues;
            r["money"] = money;
            r["windowItems"] = windowItems;

            int thieves = 0;
            int walking = 0;
            int leaving = 0;
            int thiefHue = -1;
            float thiefSpeed = 0f;
            int customerLike = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrThief>(), ComponentType.ReadOnly<CGroupMember>()))
            using (NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity g in groups)
                {
                    thieves++;
                    CRrThief t = em.GetComponentData<CRrThief>(g);
                    thiefHue = t.Hue;
                    walking += t.Phase == 0 ? 1 : 0;
                    leaving += t.Phase == 1 ? 1 : 0;
                    DynamicBuffer<CGroupMember> members = em.GetBuffer<CGroupMember>(g);
                    if (members.Length > 0 && em.HasComponent<CCustomer>(members[0].Customer))
                    {
                        thiefSpeed = em.GetComponentData<CCustomer>(members[0].Customer).Speed;
                    }
                    customerLike += em.HasComponent<CRrCustomer>(g) || em.HasComponent<CRrInLine>(g) || em.HasComponent<CAssignedTable>(g)
                        || em.HasComponent<CRrServed>(g) || em.HasComponent<Lines.CRrPersuaded>(g) ? 1 : 0;
                }
            }
            r["thieves"] = thieves;
            r["walking"] = walking;
            r["leaving"] = leaving;
            r["thiefHue"] = thiefHue;
            r["thiefHueIsTruckHue"] = thiefHue >= 0 && truckHues.Contains(thiefHue);
            r["thiefSpeed"] = thiefSpeed;
            r["thiefCustomerLike"] = customerLike;

            // Views: agent speeds by tint (thief = CustomerTintCode.ThiefTruck).
            float thiefAgent = 0f;
            float customerAgent = 0f;
            int thiefViews = 0;
            int customerViews = 0;
            int thiefViewHue = -1;
            foreach (CustomerView v in Object.FindObjectsOfType<CustomerView>())
            {
                CustomerTint tint = v.GetComponent<CustomerTint>();
                NavMeshAgent agent = v.GetComponent<NavMeshAgent>() ?? v.GetComponentInChildren<NavMeshAgent>();
                if (tint == null || !tint.IsSet || agent == null)
                {
                    continue;
                }
                if (tint.Truck == CustomerTintCode.ThiefTruck)
                {
                    thiefViews++;
                    thiefAgent = agent.speed;
                    thiefViewHue = tint.Hue;
                }
                else
                {
                    customerViews++;
                    customerAgent = agent.speed;
                }
            }
            r["thiefViews"] = thiefViews;
            r["thiefViewHue"] = thiefViewHue;
            r["customerViews"] = customerViews;
            r["thiefAgentSpeed"] = thiefAgent;
            r["customerAgentSpeed"] = customerAgent;
            r["agentSpeedRatio"] = customerAgent > 0f && thiefAgent > 0f ? thiefAgent / customerAgent : 0f;
            return r;
        }

        // The window customer of the truck: whether it is waiting and what it was offered (I'll Eat Anything).
        public static string Window(int truck)
        {
            EntityManager em = Em;
            Entity g = RrWindow.Customer(em, truck);
            return g == Entity.Null ? "free"
                : $"{RrWindow.Describe(em, truck)}{(em.HasComponent<CRrAnyDishOffer>(g) ? ", offered a wrong dish" : "")}";
        }
    }
}
