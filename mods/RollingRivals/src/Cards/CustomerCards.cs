using Kitchen;
using KitchenMods;
using RollingRivals.Hatch;
using RollingRivals.Lines;
using RollingRivals.Match;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Cards
{
    // Food Snobs: on a customer that was rolled a snob when it paid (SettleCustomerPayments); its payment was not booked.
    public struct CRrFoodSnob : IComponentData, IModComponent
    {
    }

    // Double Dipper: on a customer that already moved to another truck after being served (once per customer).
    public struct CRrDoubleDipped : IComponentData, IModComponent
    {
    }

    // The cards that act on single customers (host):
    //  - Food Snobs: when vanilla pays a window customer (SettleCustomerPayments books the popup), foodSnobsPercent (5%)
    //    makes it a snob: nothing is booked and the coin popup goes. ServeWindowCustomers then raises no serve (no
    //    reputation gain or loss, not counted served): the snob tries another truck with the lost-customer transfer rule
    //    (ReputationRules.TriesTransfer: chance and the once-only limit, Fickle Crowd and Hot Potato included) and
    //    otherwise walks off.
    //  - Double Dipper: a served and paid customer (serve counted) moves to the back of another running truck's line with
    //    doubleDipperPercent (25%), once per customer (CRrDoubleDipped). Its transfer count is untouched, so a later loss
    //    is a first loss.
    //  - Reputation Matters: an arrival chosen for a truck comes only with chance CustomerShare(its reputation); otherwise
    //    it doesn't come at all (not given to another truck). Not in sudden death (reputation is frozen there).
    public static class RrCustomerCards
    {
        // SettleCustomerPayments, for a payment at `truck`: whether that window customer is a snob (and tag it).
        public static bool RollSnob(EntityManager em, int truck)
        {
            if (!RrCardEffects.FoodSnobs)
            {
                return false;
            }
            Entity group = RrWindow.Customer(em, truck);
            if (group == Entity.Null || em.HasComponent<CRrFoodSnob>(group) || RrLines.Roll() >= RrConfig.FoodSnobsChance)
            {
                return false;
            }
            em.AddComponent<CRrFoodSnob>(group);
            return true;
        }

        // ServeWindowCustomers, after it turned eating into leaving: true if the group was a snob (then it raised no serve
        // and is either in another truck's line or walking off).
        public static bool HandleSnob(EntityManager em, Entity group, int truck, float now)
        {
            if (!em.HasComponent<CRrFoodSnob>(group))
            {
                return false;
            }
            em.RemoveComponent<CRrFoodSnob>(group);
            CRrCustomer customer = em.GetComponentData<CRrCustomer>(group);
            int to = ReputationRules.TriesTransfer(customer.Transfers, RrLines.Roll()) ? RrLines.ChooseTruck(em, truck, RrLines.Lengths(em)) : -1;
            if (to >= 0)
            {
                RrWindow.Unseat(em, group);
                customer.Transfers++;
                em.SetComponentData(group, customer);
                RrLines.Join(em, group, to, now);
            }
            else
            {
                em.AddComponent<CRrLeaving>(group);
            }
            RrCardStats.Snobs++;
            Debug.Log($"[RR] Food snob at truck {truck}: left without eating or paying, no reputation change -> {(to >= 0 ? $"joins truck {to}'s line" : "leaves the lot")}; customer {group}");
            return true;
        }

        // ServeWindowCustomers, after a serve was raised for the group.
        public static void AfterServe(EntityManager em, Entity group, int truck, float now)
        {
            if (!RrCardEffects.DoubleDipper || em.HasComponent<CRrDoubleDipped>(group) || RrLines.Roll() >= RrConfig.DoubleDipperChance)
            {
                return;
            }
            int to = RrLines.ChooseTruck(em, truck, RrLines.Lengths(em));
            if (to < 0)
            {
                return;
            }
            RrWindow.Unseat(em, group);
            em.RemoveComponent<CRrServed>(group);
            em.AddComponent<CRrDoubleDipped>(group);
            RrLines.Join(em, group, to, now);
            RrCardStats.Dips++;
            Debug.Log($"[RR] Double Dipper: customer {group} served at truck {truck} joins truck {to}'s line");
        }

        // CustomerArrivals, for an arrival chosen for `truck`: false if Reputation Matters turns it away.
        public static bool KeepsArrival(EntityManager em, SRrMatch match, int truck)
        {
            if (!RrCardEffects.ReputationMatters || match.SuddenDeath)
            {
                return true;
            }
            Entity e = RrTrucks.Find(em, truck);
            if (e == Entity.Null || !em.HasComponent<CRrReputation>(e))
            {
                return true;
            }
            int reputation = em.GetComponentData<CRrReputation>(e).Value;
            float share = RrCardEffects.CustomerShare(reputation);
            if (RrLines.Roll() < share)
            {
                return true;
            }
            RrCardStats.TurnedAway++;
            Debug.Log($"[RR] Reputation Matters: a customer for truck {truck} (reputation {reputation}, share {share:0.00}) doesn't come");
            return false;
        }
    }
}
