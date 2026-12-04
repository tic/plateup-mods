using System.Collections.Generic;
using RollingRivals.Lot;
using RollingRivals.Match;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Economy
{
    // Each truck's money (roadmap "Money and blueprints"), on its truck entity (CRrMoney). Vanilla's shared SMoney stays
    // at 0 for the whole match: every vanilla write to it is either booked to a truck and taken back
    // (SettleCustomerPayments), swapped for a truck's money around the system that reads it (PurchaseWithTruckMoney),
    // replaced by a per-truck version (ShopAffordability, RerollTruckShops, the shop views), applied to every truck
    // (EconomyPatches: FreeMoneyOnStart, Halloween treats, ClearMoneyAtStartOfDay) or switched off (money grants). So
    // an unaccounted write shows in the log and can't buy anything. Host only; clients see their own truck's money
    // through milestone E's HUD (CRrMoney -> HudWire's M record -> MoneyDisplayView).
    public static class TruckMoney
    {
        // What a truck's customer payment is multiplied by before the promo/tip roll: the uneven-teams reward factor x
        // RrConfig.PaymentMultiplier (v0.2: 5, the match is short and automation must be affordable) x
        // VariantPaymentMultiplier for a variant order (v0.2.1-C) x the cards' payment factor (v0.2.1-D: Slow Day,
        // Inflation, Tight Margins). Also read by the dev stats panel (Match/RrDevStats.cs).
        public static float PaymentFactor(EntityManager em, int truck, bool variant) =>
            RrHandicap.RewardFactor(em, truck) * RrConfig.PaymentMultiplier * (variant ? RrConfig.VariantPaymentMultiplier : 1f)
            * Cards.RrCardEffects.PaymentFactor;

        public static int Get(EntityManager em, int truck)
        {
            Entity e = RrTrucks.Find(em, truck);
            return e != Entity.Null && em.HasComponent<CRrMoney>(e) ? em.GetComponentData<CRrMoney>(e).Amount : 0;
        }

        public static void Set(EntityManager em, int truck, int amount)
        {
            Entity e = RrTrucks.Find(em, truck);
            if (e == Entity.Null)
            {
                return;
            }
            if (em.HasComponent<CRrMoney>(e))
            {
                em.SetComponentData(e, new CRrMoney { Amount = amount });
            }
            else
            {
                em.AddComponentData(e, new CRrMoney { Amount = amount });
            }
        }

        public static int RerollCost(EntityManager em, int truck)
        {
            Entity e = RrTrucks.Find(em, truck);
            return e != Entity.Null && em.HasComponent<CRrRerollCost>(e) ? em.GetComponentData<CRrRerollCost>(e).Cost : RrConfig.RerollStartCost;
        }

        public static void SetRerollCost(EntityManager em, int truck, int cost)
        {
            Entity e = RrTrucks.Find(em, truck);
            if (e == Entity.Null)
            {
                return;
            }
            if (em.HasComponent<CRrRerollCost>(e))
            {
                em.SetComponentData(e, new CRrRerollCost { Cost = cost });
            }
            else
            {
                em.AddComponentData(e, new CRrRerollCost { Cost = cost });
            }
        }

        // Adds to every truck still in the match (a vanilla grant meant for the one restaurant).
        public static void GrantEveryTruck(EntityManager em, int amount, string why)
        {
            if (!RrMatchRecord.TryGet(em, out SRrMatch match))
            {
                return;
            }
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity e = RrTrucks.Find(em, i);
                if (e != Entity.Null && !RrTrucks.IsEliminated(em, e))
                {
                    Set(em, i, Get(em, i) + amount);
                }
            }
            Debug.Log($"[RR] Every truck gets {amount} ({why})");
        }

        private static World _world;
        private static EntityQuery _shared;

        // Vanilla's shared money (0 when the singleton is missing).
        public static int Shared(EntityManager em)
        {
            Query(em);
            return _shared.CalculateEntityCount() == 1 ? _shared.GetSingleton<SMoney>().Amount : 0;
        }

        public static void SetShared(EntityManager em, int amount)
        {
            Query(em);
            if (_shared.CalculateEntityCount() == 1)
            {
                _shared.SetSingleton(new SMoney { Amount = amount });
            }
        }

        private static void Query(EntityManager em)
        {
            if (_world != em.World)
            {
                _world = em.World;
                _shared = em.CreateEntityQuery(ComponentType.ReadWrite<SMoney>());
            }
        }
    }

    // Customers pay the truck that served them, at vanilla prices. KM GroupHandleAwaitingOrder (UpdateCustomerStatesGroup)
    // pays the whole frame's rewards into SMoney (profit, a sum of each group's int reward) and, for every paying group,
    // queues a vanilla money popup (CMoneyPopup { Change = that group's reward }, the group's CPosition) on ECB.StateChanges,
    // played by CustomerStateChangesBarrier at the end of the same group. A seated group's position is its table set's
    // (UpdateCustomerGroupPosition), i.e. its truck's hatch. So right after that group, each new popup names exactly one
    // group's payment and where: it is booked to the truck whose hatch it is at (scaled by the uneven-teams reward factor,
    // RrHandicap) and taken back off SMoney. Several trucks paid in the same frame give several popups, each booked on its
    // own. The popup is then made the truck's own: its amount becomes what the truck got, it moves to the truck's window
    // tile (away from the reputation popup over the back door) and carries a marker with the truck index in TwitchBits
    // (negative, so vanilla shows no Twitch-bits icon), from which each client shows it only to that truck's team
    // (Hud/RepPopups.cs, PopupVisibility). All of this runs before ViewSystemsGroup (OrderLast in SimulationSystemGroup),
    // so the popup view's first data already has it.
    // Reputation popups (RepPopups, marked) are left alone. Any SMoney left over (a vanilla write no system here accounts
    // for) is logged and reset to 0 once it has stayed for two frames.
    [UpdateAfter(typeof(UpdateCustomerStatesGroup))]
    public class SettleCustomerPayments : GameSystemBase, IModSystem
    {
        private const int MarkerBase = 0x46545300;
        public const int PayBase = MarkerBase;
        private EntityQuery _popups;
        private int _leftoverFrames;

        // The truck's takings today (CRrLine.TakenToday, beside ServedToday and reset with it on the first count of a
        // new day), which the HUD sends for the night summary's "Earned". Only customer payments count, not purchases.
        private void AddTakings(int truck, int amount)
        {
            Entity e = Match.RrTrucks.Find(EntityManager, truck);
            if (e == Entity.Null)
            {
                return;
            }
            int day = GetOrDefault<SDay>().Day;
            CRrLine line = Require(e, out CRrLine found) ? found : new CRrLine { BarRemaining = 1f, CountedDay = -1 };
            if (line.CountedDay != day)
            {
                line.CountedDay = day;
                line.ServedToday = 0;
                line.LostToday = 0;
                line.TakenToday = 0;
            }
            line.TakenToday += amount;
            Set(e, line);
        }

        public static int Marker(int truck) => Hud.RepPopups.Encode(MarkerBase, truck);

        public static bool TryDecodeTruck(int twitchBits, out int truck) => Hud.RepPopups.Decode(MarkerBase, twitchBits, out truck, out _);

        protected override void Initialise()
        {
            base.Initialise();
            _popups = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CMoneyPopup), typeof(CPosition) },
                None = new ComponentType[] { typeof(CRrMoneyCounted) },
            });
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager) || !Has<SRrMatch>())
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            int shared = TruckMoney.Shared(EntityManager);
            if (!_popups.IsEmpty && lot != null)
            {
                using NativeArray<Entity> popups = _popups.ToEntityArray(Allocator.Temp);
                foreach (Entity p in popups)
                {
                    CMoneyPopup popup = EntityManager.GetComponentData<CMoneyPopup>(p);
                    EntityManager.AddComponent<CRrMoneyCounted>(p);
                    if (Hud.RepPopups.TryDecodeTruck(popup.TwitchBits, out _) || TryDecodeTruck(popup.TwitchBits, out _))
                    {
                        continue;
                    }
                    Vector3 at = EntityManager.GetComponentData<CPosition>(p).Position;
                    int truck = TruckAt(lot, at);
                    if (truck < 0)
                    {
                        Debug.LogWarning($"[RR] A payment of {popup.Change} at ({at.x:0.0},{at.z:0.0}) is at no truck; not booked");
                        continue;
                    }
                    // Cards set 2, Food Snobs: the customer leaves without paying; nothing booked, no coin popup.
                    if (Cards.RrCustomerCards.RollSnob(EntityManager, truck))
                    {
                        shared -= popup.Change;
                        EntityManager.DestroyEntity(p);
                        Debug.Log($"[RR] Truck {truck} earned 0 from a food snob (price {popup.Change} not paid); frame {UnityEngine.Time.frameCount}");
                        continue;
                    }
                    // v0.2: payments are multiplied (RrConfig.PaymentMultiplier, 5): the match is short and automation must
                    // be affordable.
                    // v0.2.1-C: a variant order pays more (PaymentFactor). The group being paid is still seated at the
                    // truck's window this frame (it starts leaving next frame).
                    bool variant = Recipes.TruckVariants.WindowCustomerOrderedVariant(EntityManager, truck);
                    if (variant)
                    {
                        Recipes.TruckVariants.VariantPaid[truck]++;
                    }
                    float factor = TruckMoney.PaymentFactor(EntityManager, truck, variant);
                    // v0.2.1-D cards: one roll for a promo code (half) or a big tipper (double). Catering Job: nothing at
                    // the window (paid at night).
                    string card = "";
                    double roll = Cards.RrCardDraws.Roll();
                    if (roll < Cards.RrCardEffects.PromoChance)
                    {
                        factor *= 0.5f;
                        card = ", promo code";
                        Cards.RrCardStats.Promos++;
                    }
                    else if (roll < Cards.RrCardEffects.PromoChance + Cards.RrCardEffects.TipChance)
                    {
                        factor *= 2f;
                        card = ", big tipper";
                        Cards.RrCardStats.Tips++;
                    }
                    // I'll Eat Anything: a dish the customer didn't order pays EatAnythingPayment (20%).
                    if (Cards.RrCardEffects.EatAnything && Cards.EatAnything.WrongDishPaid(EntityManager, truck))
                    {
                        factor *= RrConfig.EatAnythingPayment;
                        card += ", wrong dish";
                        Cards.EatAnythingStats.WrongPaid++;
                    }
                    if (Cards.RrCardEffects.Catering)
                    {
                        factor = 0f;
                        card = ", catering job";
                    }
                    int price = popup.Change;
                    int earned = RrHandicap.Scale(price, factor);
                    int money = TruckMoney.Get(EntityManager, truck) + earned;
                    TruckMoney.Set(EntityManager, truck, money);
                    AddTakings(truck, earned);
                    shared -= price;
                    popup.Change = earned;
                    popup.TwitchBits = Marker(truck);
                    EntityManager.SetComponentData(p, popup);
                    // Shown with the serve's reputation popup, side by side over the hatch (user decision 2026-11-26).
                    if (Cards.RrCardEffects.Catering)
                    {
                        // v0.2.1-D Catering Job: nothing paid at the window, so no coin popup.
                        EntityManager.DestroyEntity(p);
                    }
                    else
                    {
                        Hud.RepPopups.HoldPayment(EntityManager, p, truck);
                    }
                    Debug.Log($"[RR] Truck {truck} earned {earned} from a customer (price {price} x{factor:0.##}{(variant ? ", variant" : "")}{card}); money {money}; frame {UnityEngine.Time.frameCount}");
                }
                TruckMoney.SetShared(EntityManager, shared);
            }
            if (shared == 0)
            {
                _leftoverFrames = 0;
            }
            else if (++_leftoverFrames >= 2)
            {
                Debug.LogWarning($"[RR] Shared money changed by {shared} outside RR's ledger; reset to 0");
                TruckMoney.SetShared(EntityManager, 0);
                _leftoverFrames = 0;
            }
        }

        // The truck whose hatch the payment is at (a seated customer's group stands at its table set, the hatch), else
        // the truck whose area holds the position.
        private static int TruckAt(RrLot lot, Vector3 at)
        {
            int best = -1;
            float bestDistance = 1.5f * 1.5f;
            foreach (RrTruckSpace t in lot.Trucks)
            {
                Vector3 d = RrTruckSpace.World(t.HatchInside) - at;
                d.y = 0f;
                if (d.sqrMagnitude <= bestDistance)
                {
                    best = t.Index;
                    bestDistance = d.sqrMagnitude;
                }
            }
            return best >= 0 ? best : lot.Locate(at, out _);
        }
    }

    // Buying a blueprint with the buying truck's money. RM PurchaseAfterDuration.OnUpdate reads SMoney once, buys at most
    // one blueprint per frame (performed_purchase: the first one in its query whose hold has completed, held by a player
    // with empty hands and affordable: sale.Price <= money), takes the price off and writes SMoney back; the blueprint
    // itself becomes the carried appliance through ECB.End. Around it: the prefix finds this frame's completed purchases
    // (CTakesDuration active with no time left and someone acting on the blueprint), keeps those of the lowest-numbered
    // truck among them, stops the others' holds this frame (vanilla would only buy one anyway; their hold restarts,
    // exactly as vanilla's would), and puts that truck's money into SMoney; the finalizer (it runs even if vanilla throws)
    // puts SMoney back and books what was spent to the truck, logging only the amount: with two crew members of one truck
    // finishing together, which of their blueprints vanilla bought isn't known here. With nothing to buy SMoney stays 0,
    // so nothing priced can be bought. A blueprint belongs to the truck whose area it is in (players are confined).
    [HarmonyPatch(typeof(PurchaseAfterDuration), "OnUpdate")]
    public static class PurchaseWithTruckMoney
    {
        public sealed class State
        {
            public int Truck;
            public int SharedBefore;
            public int MoneyBefore;
        }

        private static World _world;
        private static EntityQuery _forSale;
        private static readonly List<(Entity Letter, int Truck)> Due = new List<(Entity Letter, int Truck)>();

        public static void Prefix(PurchaseAfterDuration __instance, out State __state)
        {
            __state = null;
            EntityManager em = __instance.EntityManager;
            if (!RRFeatures.IsMatch(em))
            {
                return;
            }
            if (_world != em.World)
            {
                _world = em.World;
                _forSale = em.CreateEntityQuery(typeof(CApplianceBlueprint), typeof(CForSale), typeof(CTakesDuration), typeof(CPurchaseAfterDuration),
                    typeof(CBeingActedOnBy), typeof(CPosition));
            }
            if (_forSale.IsEmpty)
            {
                return;
            }
            RrLot lot = RrLot.Host(em);
            Due.Clear();
            int truck = int.MaxValue;
            using (NativeArray<Entity> letters = _forSale.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in letters)
                {
                    CTakesDuration d = em.GetComponentData<CTakesDuration>(e);
                    if (!d.Active || d.Remaining > 0f || em.GetBuffer<CBeingActedOnBy>(e).Length == 0)
                    {
                        continue;
                    }
                    int t = RrOwnership.TruckOf(em, lot, e);
                    if (!LetterOwnerLock.OnlyCrewActing(em, e, t))
                    {
                        // v0.2: someone outside the truck's crew is at it: no purchase (LetterOwnerLock).
                        d.Active = false;
                        em.SetComponentData(e, d);
                        Debug.Log($"[RR] Truck {t}'s blueprint purchase refused: someone outside its crew is buying it");
                        continue;
                    }
                    Due.Add((e, t));
                    if (t >= 0)
                    {
                        truck = Mathf.Min(truck, t);
                    }
                }
            }
            foreach ((Entity e, int t) in Due)
            {
                if (t != truck)
                {
                    CTakesDuration d = em.GetComponentData<CTakesDuration>(e);
                    d.Active = false;
                    em.SetComponentData(e, d);
                    Debug.Log($"[RR] Truck {t}'s blueprint purchase waits: truck {truck} bought in the same frame");
                }
            }
            if (truck == int.MaxValue)
            {
                return;
            }
            __state = new State { Truck = truck, SharedBefore = TruckMoney.Shared(em), MoneyBefore = TruckMoney.Get(em, truck) };
            TruckMoney.SetShared(em, __state.MoneyBefore);
        }

        public static System.Exception Finalizer(PurchaseAfterDuration __instance, System.Exception __exception, State __state)
        {
            if (__state == null)
            {
                return __exception;
            }
            EntityManager em = __instance.EntityManager;
            int after = TruckMoney.Shared(em);
            TruckMoney.SetShared(em, __state.SharedBefore);
            if (__exception != null)
            {
                Debug.LogWarning($"[RR] Vanilla blueprint purchase threw; truck {__state.Truck}'s money left at {__state.MoneyBefore}");
                return __exception;
            }
            int spent = __state.MoneyBefore - after;
            if (spent != 0)
            {
                TruckMoney.Set(em, __state.Truck, after);
                Debug.Log($"[RR] Truck {__state.Truck} bought a blueprint for {spent}; money {after}");
            }
            return null;
        }
    }


    // Holds on letters and reroll triggers only progress when their truck can pay (replaces RM PreventDurationByCost,
    // which compares every price with the shared SMoney): CIsInactive is added to a blueprint for sale whose price is above
    // its truck's money, and to a reroll trigger whose truck can't pay its next reroll or has no opened, uncarried
    // blueprint of its own, and removed otherwise. KM UpdateTakesDuration doesn't run a duration on an entity with
    // CIsInactive. Something no truck owns is inactive. Locking and hiding a truck's trigger while it has no opened
    // blueprint is PerTruckRerollLock (vanilla LockRerollsWithoutBlueprints' slot).
    // Every CIsInactive this system adds is tagged CRrShopInactive, and taken off again (with the tag) once the entity is
    // no longer a letter for sale or a reroll trigger: RM PurchaseAfterDuration turns the bought letter itself into the
    // carried appliance, removing CForSale through an ECB that plays back after this system ran. The money just spent
    // makes the letter "unaffordable" in that frame, so the appliance used to keep CIsInactive for good, and KM
    // ApplyItemProcesses skips any appliance with CIsInactive: a bought hob never cooked.
    public class ShopAffordability : RestaurantSystem, IModSystem
    {
        private EntityQuery _forSale;
        private EntityQuery _rerolls;
        private EntityQuery _stale;
        private readonly int[] _opened = new int[RrLot.MaxTrucks];

        protected override void Initialise()
        {
            base.Initialise();
            _forSale = GetEntityQuery(typeof(CPurchaseAfterDuration), typeof(CForSale), typeof(CPosition));
            _rerolls = GetEntityQuery(typeof(CRerollShopAfterDuration), typeof(CPosition));
            _stale = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrShopInactive) },
                None = new ComponentType[] { typeof(CForSale), typeof(CRerollShopAfterDuration) },
            });
        }

        protected override void OnUpdate()
        {
            if (!_stale.IsEmpty)
            {
                int n = _stale.CalculateEntityCount();
                EntityManager.RemoveComponent<CIsInactive>(_stale);
                EntityManager.RemoveComponent<CRrShopInactive>(_stale);
                Debug.Log($"[RR] Shop: {n} bought blueprint(s) active again");
            }
            if ((_forSale.IsEmpty && _rerolls.IsEmpty) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            System.Array.Clear(_opened, 0, _opened.Length);
            using (NativeArray<Entity> letters = _forSale.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in letters)
                {
                    int truck = RrOwnership.TruckOf(EntityManager, lot, e);
                    // v0.2: only the truck's own crew may buy its letters (LetterOwnerLock).
                    Apply(e, truck >= 0 && EntityManager.GetComponentData<CForSale>(e).Price <= TruckMoney.Get(EntityManager, truck)
                        && LetterOwnerLock.OnlyCrewActing(EntityManager, e, truck));
                    if (truck >= 0 && truck < _opened.Length && Has<CApplianceBlueprint>(e) && !Has<CHeldBy>(e))
                    {
                        _opened[truck]++;
                    }
                }
            }
            using (NativeArray<Entity> triggers = _rerolls.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in triggers)
                {
                    int truck = RrOwnership.TruckOf(EntityManager, lot, e);
                    bool unlocked = truck >= 0 && truck < _opened.Length && _opened[truck] > 0;
                    Apply(e, unlocked && TruckMoney.RerollCost(EntityManager, truck) <= TruckMoney.Get(EntityManager, truck)
                        && LetterOwnerLock.OnlyCrewActing(EntityManager, e, truck));
                }
            }
        }

        private void Apply(Entity e, bool affordable)
        {
            // A letter whose purchase completes this frame is no longer for sale once vanilla's ECB plays back: never
            // mark it (the money just spent would make it look unaffordable).
            if (!affordable && Require(e, out CTakesDuration d) && d.Active && d.Remaining <= 0f)
            {
                return;
            }
            bool inactive = Has<CIsInactive>(e);
            if (affordable && inactive)
            {
                EntityManager.RemoveComponent<CIsInactive>(e);
                EntityManager.RemoveComponent<CRrShopInactive>(e);
            }
            else if (!affordable && !inactive)
            {
                EntityManager.AddComponent<CIsInactive>(e);
                EntityManager.AddComponent<CRrShopInactive>(e);
            }
        }
    }

    // On a letter or reroll trigger ShopAffordability made CIsInactive.
    public struct CRrShopInactive : IComponentData, IModComponent
    {
    }
}
