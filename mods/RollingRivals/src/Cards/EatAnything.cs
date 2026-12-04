using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using RollingRivals.Hatch;
using RollingRivals.Lot;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Cards
{
    // I'll Eat Anything: on a finished dish at a truck's window that its window customer didn't order. Vanilla
    // CSatisfyAnyOrder is added with it (and removed with it).
    public struct CRrAnyDish : IComponentData, IModComponent
    {
        public int Truck;
        public Entity Group;
    }

    // On the window customer group a wrong dish was offered to: the offered item. When the group pays and that item is
    // gone (accepted and destroyed by AcceptIntoOrderSatisfaction), it ate the wrong dish.
    public struct CRrAnyDishOffer : IComponentData, IModComponent
    {
        public Entity Item;
    }

    public static class EatAnythingStats
    {
        public static int Offered;
        public static int WrongPaid;

        public static void Reset()
        {
            Offered = 0;
            WrongPaid = 0;
        }
    }

    // Host, I'll Eat Anything in play: a window customer waiting for its main takes any finished dish put at its window
    // (hatch or shelf). Vanilla AcceptIntoOrderSatisfaction already lets an item with CSatisfyAnyOrder satisfy any request
    // (it skips OrderingHelpers.IsRequestSatisfied), so this system adds that to one finished dish at the window that
    // doesn't match the order, and only while no matching dish is there (the right dish always wins). A finished dish: the
    // item of a main menu item in the run (any truck's dish), not partial, and holding at least each item set's minimum.
    // The tag comes off as soon as the dish leaves the window or the customer changes. Payment: SettleCustomerPayments
    // multiplies by RrConfig.EatAnythingPayment (20%) when WrongDishPaid; the serve counts as served but gives no reputation
    // (CRrServedEvent.NoReputation, user decision 2026-12-03).
    public class EatAnything : GameSystemBase, IModSystem
    {
        private EntityQuery _mains;
        private EntityQuery _tagged;
        private readonly HashSet<int> _mainIds = new HashSet<int>();

        protected override void Initialise()
        {
            base.Initialise();
            _mains = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CMenuItem), typeof(CMenuItemMain) },
                None = new ComponentType[] { typeof(CDisabledMenuItem) },
            });
            _tagged = GetEntityQuery(typeof(CRrAnyDish));
        }

        protected override void OnUpdate()
        {
            bool on = RRFeatures.IsMatch(EntityManager) && Has<Match.SRrMatch>() && RrCardEffects.EatAnything;
            Untag(on);
            if (!on)
            {
                return;
            }
            _mainIds.Clear();
            using (NativeArray<CMenuItem> mains = _mains.ToComponentDataArray<CMenuItem>(Allocator.Temp))
            {
                foreach (CMenuItem m in mains)
                {
                    _mainIds.Add(m.Item);
                }
            }
            for (int truck = 0; truck < RrLot.MaxTrucks; truck++)
            {
                Offer(truck);
            }
        }

        private void Offer(int truck)
        {
            Entity group = RrWindow.Customer(EntityManager, truck);
            if (group == Entity.Null || !Has<CGroupAwaitingOrder>(group) || Has<CRrAnyDishOffer>(group)
                || !EntityManager.HasComponent<CWaitingForItem>(group))
            {
                return;
            }
            var wanted = new List<CItem>();
            foreach (CWaitingForItem w in EntityManager.GetBuffer<CWaitingForItem>(group))
            {
                if (!w.Satisfied && !w.IsSide && Require(w.Item, out CItem requested))
                {
                    wanted.Add(requested);
                }
            }
            if (wanted.Count == 0)
            {
                return;
            }
            Entity wrong = Entity.Null;
            foreach (Entity holder in Thieves.WindowHolders(EntityManager, truck))
            {
                Entity item = EntityManager.GetComponentData<CItemHolder>(holder).HeldItem;
                if (item == Entity.Null || !EntityManager.Exists(item) || !Require(item, out CItem candidate))
                {
                    continue;
                }
                if (Matches(wanted, candidate))
                {
                    return;
                }
                if (wrong == Entity.Null && IsFinishedDish(candidate))
                {
                    wrong = item;
                }
            }
            if (wrong == Entity.Null)
            {
                return;
            }
            if (!Has<CSatisfyAnyOrder>(wrong))
            {
                EntityManager.AddComponent<CSatisfyAnyOrder>(wrong);
            }
            EntityManager.AddComponentData(wrong, new CRrAnyDish { Truck = truck, Group = group });
            EntityManager.AddComponentData(group, new CRrAnyDishOffer { Item = wrong });
            EatAnythingStats.Offered++;
            int id = EntityManager.GetComponentData<CItem>(wrong).ID;
            Debug.Log($"[RR] I'll Eat Anything: truck {truck}'s window customer will take {(GameData.Main.TryGet(id, out Item it) ? it.name : id.ToString())}");
        }

        private static bool Matches(List<CItem> wanted, CItem candidate)
        {
            foreach (CItem w in wanted)
            {
                if (OrderingHelpers.IsRequestSatisfied(w, candidate, out _))
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsFinishedDish(CItem item)
        {
            if (item.IsPartial || !_mainIds.Contains(item.ID) || !GameData.Main.TryGet(item.ID, out Item data))
            {
                return false;
            }
            if (!(data is ItemGroup group) || group.DerivedSets == null)
            {
                return true;
            }
            foreach (ItemGroup.ItemSet set in group.DerivedSets)
            {
                if (set.OrderingOnly || set.Min <= 0 || set.Items == null)
                {
                    continue;
                }
                int have = 0;
                foreach (Item part in set.Items)
                {
                    if (part != null && item.Items.Contains(part.ID))
                    {
                        have++;
                    }
                }
                if (have < set.Min)
                {
                    return false;
                }
            }
            return true;
        }

        // Takes the tag off every tagged dish that left its window or whose customer is no longer there (all of them when
        // the card is not in play), and the offer off that customer.
        private void Untag(bool on)
        {
            if (_tagged.IsEmpty)
            {
                return;
            }
            using NativeArray<Entity> items = _tagged.ToEntityArray(Allocator.Temp);
            foreach (Entity item in items)
            {
                CRrAnyDish tag = EntityManager.GetComponentData<CRrAnyDish>(item);
                bool keep = on && RrWindow.Customer(EntityManager, tag.Truck) == tag.Group && Require(item, out CHeldBy held)
                    && Thieves.WindowHolders(EntityManager, tag.Truck).Contains(held.Holder);
                if (keep)
                {
                    continue;
                }
                EntityManager.RemoveComponent<CRrAnyDish>(item);
                EntityManager.RemoveComponent<CSatisfyAnyOrder>(item);
                if (EntityManager.Exists(tag.Group) && Require(tag.Group, out CRrAnyDishOffer offer) && offer.Item == item)
                {
                    EntityManager.RemoveComponent<CRrAnyDishOffer>(tag.Group);
                }
            }
        }

        // SettleCustomerPayments, the frame the truck's window customer pays: true if it was offered a wrong dish and that
        // dish is gone (it was accepted). The group is still seated at the window that frame.
        public static bool WrongDishPaid(EntityManager em, int truck) => AteWrongDish(em, RrWindow.Customer(em, truck));

        // True if this window customer group was offered a wrong dish and accepted it (the offered item is gone).
        public static bool AteWrongDish(EntityManager em, Entity group)
        {
            if (group == Entity.Null || !em.Exists(group) || !em.HasComponent<CRrAnyDishOffer>(group))
            {
                return false;
            }
            Entity item = em.GetComponentData<CRrAnyDishOffer>(group).Item;
            return !em.Exists(item) || !em.HasComponent<CRrAnyDish>(item);
        }
    }
}
