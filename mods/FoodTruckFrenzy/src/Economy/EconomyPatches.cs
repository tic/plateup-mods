using FoodTruckFrenzy.Match;
using HarmonyLib;
using Kitchen;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Economy
{
    // Vanilla systems that read or write the shared money (SMoney), or deliver the shared shop, switched off or made
    // per truck in an FTF match (host; each prefix early-outs outside a match). Every SMoney site in the decompile and
    // where it went (docs/GAME_INTERNALS.md "Economy"):
    //  - RM PreventDurationByCost, RerollShopAfterDuration: replaced by ShopAffordability and RerollTruckShops;
    //  - RM CreateShopRequests, CreateRerollTrigger: replaced by CreateTruckShopRequests and CreateRerollTriggers (per
    //    truck, on its apron);
    //  - RM ApplyMoneyGrants (night grants of CMoneyGrant appliances and plants), GrantMinimumMoney (CMinimumMoney),
    //    GrantMoneyAfterDuration (appliances that pay after a hold): off; FTF money comes from customers only, and every
    //    such appliance is out of the shop (ShopRules) and HQ plants are stripped;
    //  - RM ProvideStartingMoney (+50 once with the FreeMoneyOnStart status), ProvideTreatMoney (+250 once with
    //    HalloweenTreatFreeMoney), ClearMoneyAtStartOfDay (with that status): given to / applied to every truck instead,
    //    once per match like vanilla (SFtfEconomy);
    //  - RM GrantNecessaryAppliances: off. Its table grant (milestone D's MaxTableSize patch), plate grant (TruckKits
    //    gives each truck its dispenser and replaces a lost one) and sink grant (no washing up) all belong to the shared
    //    restaurant; its CRequest grants come from cards, which FTF has none of.
    //  - KM GroupHandleAwaitingOrder (payment): booked per truck by SettleCustomerPayments; RM PurchaseAfterDuration:
    //    swapped per truck by PurchaseWithTruckMoney; the three shop views: ShopViews.
    //  - Left alone: RM UpdateMoneyTracker (copies SMoney, 0, for the end-of-day summary, which milestone E skips),
    //    CreateEndOfDayPopup (skipped by milestone E), EffectExtensions (card effects), BringNextCustomerAfterDuration
    //    (booking desks are disabled, DisableBookingDesks), MoneyDisplayView (milestone E's client override).
    [HarmonyPatch(typeof(PreventDurationByCost), "OnUpdate")]
    public static class SkipSharedAffordability
    {
        public static bool Prefix(PreventDurationByCost __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(RerollShopAfterDuration), "OnUpdate")]
    public static class SkipSharedReroll
    {
        public static bool Prefix(RerollShopAfterDuration __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    // RM LockRerollsWithoutBlueprints (DurationLocks) sets every reroll trigger's IsLocked = "no CApplianceBlueprint
    // anywhere" and hides (CHideView) the triggers while locked. It is an assignment, not an OR: at night RM
    // LockDesksAtNight (same group) locks every reroll trigger, and this system, sorted after it, is what unlocks them
    // (skipping it outright left every trigger locked all night). In a match the same assignment is made per truck, at
    // the same place in the frame: a truck's trigger is unlocked and shown only while that truck has an opened, uncarried
    // blueprint on its own area, so a truck with nothing to reroll can't start a reroll because another truck has one.
    [HarmonyPatch(typeof(LockRerollsWithoutBlueprints), "OnUpdate")]
    public static class PerTruckRerollLock
    {
        private static World _world;
        private static EntityQuery _blueprints;
        private static EntityQuery _triggers;
        private static readonly int[] Opened = new int[Lot.FtfLot.MaxTrucks];

        public static bool Prefix(LockRerollsWithoutBlueprints __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!FTFFeatures.IsMatch(em))
            {
                return true;
            }
            if (_world != em.World)
            {
                _world = em.World;
                _blueprints = em.CreateEntityQuery(new EntityQueryDesc
                {
                    All = new ComponentType[] { typeof(CApplianceBlueprint), typeof(CPosition) },
                    None = new ComponentType[] { typeof(CHeldBy) },
                });
                _triggers = em.CreateEntityQuery(typeof(CRerollShopAfterDuration), typeof(CTakesDuration), typeof(CPosition));
            }
            if (_triggers.IsEmpty)
            {
                return false;
            }
            Lot.FtfLot lot = Lot.FtfLot.Host(em);
            System.Array.Clear(Opened, 0, Opened.Length);
            using (Unity.Collections.NativeArray<Entity> blueprints = _blueprints.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                foreach (Entity e in blueprints)
                {
                    int t = Lot.FtfOwnership.TruckOf(em, lot, e);
                    if (t >= 0 && t < Opened.Length)
                    {
                        Opened[t]++;
                    }
                }
            }
            using (Unity.Collections.NativeArray<Entity> triggers = _triggers.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                foreach (Entity e in triggers)
                {
                    int t = Lot.FtfOwnership.TruckOf(em, lot, e);
                    bool unlocked = t >= 0 && t < Opened.Length && Opened[t] > 0;
                    CTakesDuration d = em.GetComponentData<CTakesDuration>(e);
                    d.IsLocked = !unlocked;
                    em.SetComponentData(e, d);
                    bool hidden = em.HasComponent<CHideView>(e);
                    if (unlocked && hidden)
                    {
                        em.RemoveComponent<CHideView>(e);
                    }
                    else if (!unlocked && !hidden)
                    {
                        em.AddComponent<CHideView>(e);
                    }
                }
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(CreateShopRequests), "OnUpdate")]
    public static class SkipSharedShop
    {
        public static bool Prefix(CreateShopRequests __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(CreateRerollTrigger), "OnUpdate")]
    public static class SkipSharedRerollTrigger
    {
        public static bool Prefix(CreateRerollTrigger __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(ApplyMoneyGrants), "OnUpdate")]
    public static class SkipMoneyGrants
    {
        public static bool Prefix(ApplyMoneyGrants __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(GrantMinimumMoney), "OnUpdate")]
    public static class SkipMinimumMoney
    {
        public static bool Prefix(GrantMinimumMoney __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(GrantMoneyAfterDuration), "OnUpdate")]
    public static class SkipMoneyAfterDuration
    {
        public static bool Prefix(GrantMoneyAfterDuration __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(ProvideStartingMoney), "OnUpdate")]
    public static class StartingMoneyPerTruck
    {
        public static bool Prefix(ProvideStartingMoney __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!FTFFeatures.IsMatch(em))
            {
                return true;
            }
            EconomyState.GrantOnce(em, RestaurantStatus.FreeMoneyOnStart, 50, treat: false);
            return false;
        }
    }

    [HarmonyPatch(typeof(ProvideTreatMoney), "OnUpdate")]
    public static class TreatMoneyPerTruck
    {
        public static bool Prefix(ProvideTreatMoney __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!FTFFeatures.IsMatch(em))
            {
                return true;
            }
            EconomyState.GrantOnce(em, RestaurantStatus.HalloweenTreatFreeMoney, 250, treat: true);
            return false;
        }
    }

    [HarmonyPatch(typeof(ClearMoneyAtStartOfDay), "OnUpdate")]
    public static class ClearMoneyPerTruck
    {
        public static bool Prefix(ClearMoneyAtStartOfDay __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!FTFFeatures.IsMatch(em))
            {
                return true;
            }
            if (EconomyState.HasStatus(em, RestaurantStatus.ClearMoneyAtStartOfDay) && FtfMatchRecord.TryGet(em, out SFtfMatch match))
            {
                for (int i = 0; i < match.TruckCount; i++)
                {
                    TruckMoney.Set(em, i, 0);
                }
                Debug.Log("[FTF] Every truck's money cleared at the start of the day (ClearMoneyAtStartOfDay status)");
            }
            return false;
        }
    }

    // GrantNecessaryAppliances' table grant was milestone D's NoTableGrantInMatch (a MaxTableSize patch); the whole system
    // is off now (see above). The log line keeps milestone D's wording, which its scenario checks.
    [HarmonyPatch(typeof(GrantNecessaryAppliances), "OnUpdate")]
    public static class SkipVanillaGrants
    {
        private static int _loggedMatch;

        public static bool Prefix(GrantNecessaryAppliances __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!FTFFeatures.IsMatch(em))
            {
                return true;
            }
            int matchId = FtfMatchRecord.TryGet(em, out SFtfMatch match) ? match.MatchId : 0;
            if (matchId != 0 && matchId != _loggedMatch)
            {
                _loggedMatch = matchId;
                Debug.Log("[FTF] Vanilla table grant off in the match (GrantNecessaryAppliances skipped: no table, plate or sink grants; each truck has its own kit)");
            }
            return false;
        }
    }

    // The once-per-match economy flags (SFtfEconomy) and status checks used by the patches above.
    public static class EconomyState
    {
        private static World _world;
        private static EntityQuery _economy;
        private static EntityQuery _statuses;

        public static bool HasStatus(EntityManager em, RestaurantStatus status)
        {
            Queries(em);
            return _statuses.CalculateEntityCount() == 1 && _statuses.GetSingleton<SGlobalStatusList>().Has(status);
        }

        public static void GrantOnce(EntityManager em, RestaurantStatus status, int amount, bool treat)
        {
            if (!HasStatus(em, status) || !FtfMatchRecord.TryGet(em, out SFtfMatch match))
            {
                return;
            }
            // Vanilla may run this before the trucks exist (the first frames of the run): the flag is only set once every
            // truck has been found and granted.
            for (int i = 0; i < match.TruckCount; i++)
            {
                if (FtfTrucks.Find(em, i) == Entity.Null || !em.HasComponent<CFtfMoney>(FtfTrucks.Find(em, i)))
                {
                    return;
                }
            }
            Queries(em);
            SFtfEconomy economy = _economy.CalculateEntityCount() == 1 ? _economy.GetSingleton<SFtfEconomy>() : default;
            if (treat ? economy.TreatMoneyGranted : economy.FreeMoneyGranted)
            {
                return;
            }
            if (treat)
            {
                economy.TreatMoneyGranted = true;
            }
            else
            {
                economy.FreeMoneyGranted = true;
            }
            if (_economy.CalculateEntityCount() == 1)
            {
                _economy.SetSingleton(economy);
            }
            else
            {
                em.SetComponentData(em.CreateEntity(typeof(SFtfEconomy)), economy);
            }
            TruckMoney.GrantEveryTruck(em, amount, $"vanilla {status} status");
        }

        private static void Queries(EntityManager em)
        {
            if (_world != em.World)
            {
                _world = em.World;
                _economy = em.CreateEntityQuery(ComponentType.ReadWrite<SFtfEconomy>());
                _statuses = em.CreateEntityQuery(ComponentType.ReadOnly<SGlobalStatusList>());
            }
        }
    }
}
