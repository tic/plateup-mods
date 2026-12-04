using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kitchen;
using KitchenData;
using KitchenMods;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Cards
{
    // Host: draws and records the cards (roadmap "How cards are drawn"). RrMatchFlow calls OnSetup at the start of every
    // setup (day 1 included) and OnDayOver when a served day ends.
    public static class RrCardDraws
    {
        private static readonly System.Random Rng = new System.Random();

        public static double Roll() => Rng.NextDouble();

        // The cards in play, in the order they were added.
        public static List<CRrCard> InPlay(EntityManager em)
        {
            var list = new List<CRrCard>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrCard>()))
            using (NativeArray<CRrCard> cards = q.ToComponentDataArray<CRrCard>(Allocator.Temp))
            {
                foreach (CRrCard c in cards)
                {
                    list.Add(c);
                }
            }
            // Entities don't keep creation order: sort by day (forced cards first on their day), then id.
            return list.OrderBy(c => c.Day).ThenBy(c => c.Forced ? 0 : 1).ThenBy(c => c.Card).ToList();
        }

        public static List<RrCard> Cards(EntityManager em) => InPlay(em).Select(c => (RrCard)c.Card).ToList();

        // The start of setup for `day`: day 1 adds the devCards cards (tests); a day after the final day is sudden death
        // and gets the fixed Sudden Death card; any other day draws per the schedule (dailyCards 1).
        public static void OnSetup(EntityManager em, SRrMatch match, int day)
        {
            List<RrCard> inPlay = Cards(em);
            if (day == 1)
            {
                List<RrCard> forced = RrCards.ParseList(RrConfig.DevCards);
                foreach (RrCard c in forced)
                {
                    Add(em, c, day, forced: true);
                    inPlay.Add(c);
                }
                if (forced.Count > 0)
                {
                    Debug.Log($"[RR] Cards forced by devCards: {string.Join(", ", forced.Select(RrCards.Name))}");
                }
            }
            if (match.SuddenDeath || match.SuddenDeathNext)
            {
                if (!inPlay.Contains(RrCard.SuddenDeath))
                {
                    Add(em, RrCard.SuddenDeath, day, forced: false);
                    inPlay.Add(RrCard.SuddenDeath);
                }
                Debug.Log($"[RR] Card for day {day}: none drawn (sudden death); Sudden Death card added. In play: {Describe(inPlay)}");
                return;
            }
            RrCards.Slot slot = RrCards.SlotFor(day, match.FinalDay);
            if (slot == RrCards.Slot.None || !RrConfig.DailyCards)
            {
                Debug.Log($"[RR] Card for day {day}: none ({(slot == RrCards.Slot.None ? "day 1 never draws" : "dailyCards is off")}). In play: {Describe(inPlay)}");
                return;
            }
            RrCardDifficulty wanted = RrCards.Roll(slot, Roll());
            RrCard card = RrCards.Draw(wanted, inPlay, Roll, out RrCardDifficulty from);
            if (card == RrCard.None)
            {
                Debug.LogWarning($"[RR] Card for day {day}: no {wanted} card left to draw");
                return;
            }
            Add(em, card, day, forced: false);
            inPlay.Add(card);
            RrCardDef def = RrCards.Def(card);
            Debug.Log($"[RR] Card for day {day} of {match.FinalDay}: {def.Name} ({def.Difficulty}{(def.Tag != null ? ", tag " + def.Tag : "")};"
                + $" slot {slot}, rolled {wanted}{(from != wanted ? $", none left so {from}" : "")}): {def.Effect}. In play: {Describe(inPlay)}");
        }

        // Adds one card now and applies what it does at once (test hooks use it too).
        public static void Add(EntityManager em, RrCard card, int day, bool forced)
        {
            if (RrCards.Def(card) == null)
            {
                return;
            }
            float priceBefore = RrCardEffects.LetterPriceFactor;
            Entity e = em.CreateEntity();
            em.AddComponentData(e, new CRrCard { Card = (int)card, Day = day, Forced = forced });
            RrCardEffects.SetCounts(Cards(em));
            if (card == RrCard.TightMargins)
            {
                DiscountRerolls(em);
            }
            if (!Mathf.Approximately(priceBefore, RrCardEffects.LetterPriceFactor))
            {
                Reprice(em);
            }
            Debug.Log($"[RR] Card added: {RrCards.Name(card)} (day {day}{(forced ? ", forced" : "")}); effects: {RrCardEffects.Describe()}");
        }

        public static void RemoveAll(EntityManager em)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrCard>()))
            {
                em.DestroyEntity(q);
            }
            RrCardEffects.Clear();
        }

        public static string Describe(IEnumerable<RrCard> cards)
        {
            var parts = new List<string>();
            foreach (IGrouping<RrCard, RrCard> g in cards.GroupBy(c => c))
            {
                parts.Add(g.Count() > 1 ? $"{RrCards.Name(g.Key)} x{g.Count()}" : RrCards.Name(g.Key));
            }
            return parts.Count == 0 ? "none" : string.Join(", ", parts);
        }

        // Tight Margins: every truck's next reroll costs 1 coin less, for good (the price never resets), never below 0.
        private static void DiscountRerolls(EntityManager em)
        {
            var parts = new List<string>();
            for (int i = 0; i < RrLot.MaxTrucks; i++)
            {
                if (RrTrucks.Find(em, i) == Entity.Null)
                {
                    continue;
                }
                int before = Economy.TruckMoney.RerollCost(em, i);
                int after = Mathf.Max(0, before - RrCardEffects.RerollDiscountPerCopy);
                Economy.TruckMoney.SetRerollCost(em, i, after);
                parts.Add($"truck {i} {before}->{after}");
            }
            Debug.Log($"[RR] Tight Margins: reroll prices {string.Join(", ", parts)}");
        }

        // A letter price card: every unbought letter and blueprint of a truck (closed or opened) is priced again at vanilla's
        // price x the new factor, so the card shows on the letters already out this night.
        internal static void Reprice(EntityManager em)
        {
            float factor = RrCardEffects.LetterPriceFactor;
            int letters = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrOwned>(), ComponentType.ReadWrite<CLetterBlueprint>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    CLetterBlueprint letter = em.GetComponentData<CLetterBlueprint>(e);
                    letter.Price = Price(letter.ApplianceID, factor);
                    em.SetComponentData(e, letter);
                    letters++;
                }
            }
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrOwned>(), ComponentType.ReadOnly<CApplianceBlueprint>(), ComponentType.ReadWrite<CForSale>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    CApplianceBlueprint bp = em.GetComponentData<CApplianceBlueprint>(e);
                    if (bp.IsCopy)
                    {
                        continue;
                    }
                    em.SetComponentData(e, new CForSale { Price = Price(bp.Appliance, factor) });
                    letters++;
                }
            }
            Debug.Log($"[RR] Letter prices now x{factor:0.##}: {letters} unbought letters repriced");
        }

        public static int Price(int appliance, float factor) =>
            Mathf.CeilToInt((GameData.Main.TryGet(appliance, out Appliance a) ? a.PurchaseCost : 0) * factor);

        // Catering Job: when a served day ends, every truck still in gets cateringPay (500) minus cateringPenalty (100) per
        // customer it lost that day, never below 0; it counts as the day's takings.
        public static void OnDayOver(EntityManager em, SRrMatch match, int day)
        {
            if (!RrCardEffects.Catering || match.Ended)
            {
                return;
            }
            var parts = new List<string>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = RrTrucks.Find(em, i);
                if (truck == Entity.Null || !RrTrucks.IsContestant(em, truck) || RrTrucks.IsEliminated(em, truck))
                {
                    continue;
                }
                CRrLine line = em.HasComponent<CRrLine>(truck) ? em.GetComponentData<CRrLine>(truck) : default;
                int lost = line.CountedDay == day ? line.LostToday : 0;
                int pay = Mathf.Max(0, RrConfig.CateringPay - (RrConfig.CateringPenalty * lost));
                Economy.TruckMoney.Set(em, i, Economy.TruckMoney.Get(em, i) + pay);
                if (em.HasComponent<CRrLine>(truck))
                {
                    if (line.CountedDay != day)
                    {
                        line.CountedDay = day;
                        line.ServedToday = 0;
                        line.LostToday = 0;
                        line.TakenToday = 0;
                    }
                    line.TakenToday += pay;
                    em.SetComponentData(truck, line);
                }
                parts.Add($"truck {i} +{pay} (lost {lost})");
            }
            Debug.Log($"[RR] Catering Job pays for day {day}: {string.Join(", ", parts)}");
        }
    }

    // Keeps RrCardEffects equal to the CRrCard entities on this machine (the host's; clients have none), and empty outside
    // a match, so no card can leak into a normal run or the next match.
    public class TrackRrCards : GenericSystemBase, IModSystem
    {
        private EntityQuery _cards;

        protected override void Initialise()
        {
            base.Initialise();
            _cards = GetEntityQuery(ComponentType.ReadOnly<CRrCard>());
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager))
            {
                if (!_cards.IsEmpty)
                {
                    EntityManager.DestroyEntity(_cards);
                }
                RrCardEffects.Clear();
                return;
            }
            // Cards are only ever added (one entity each), so the count says whether anything changed.
            if (_cards.CalculateEntityCount() != RrCardEffects.Total)
            {
                RrCardEffects.SetCounts(RrCardDraws.Cards(EntityManager));
            }
        }
    }

    // Nothing Under the Sun: during service every appliance standing on a truck's apron gets vanilla CDisableAppliance,
    // which KM DetermineApplianceUsability turns into CPreventUse (the appliance is drawn broken; processes, providers and
    // durations stop: ApplyItemProcesses, TakeFromProvider, UpdateTakesDuration). Vanilla adds CDisableAppliance nowhere
    // else, so RR's tag CRrCardDisabled marks the ones to give back at night or when the card is gone. The rival gate
    // (RivalRules.Refusal) also refuses every interaction with such an appliance during service.
    public class ApronBlackout : GameSystemBase, IModSystem
    {
        private EntityQuery _appliances;
        private EntityQuery _disabled;

        protected override void Initialise()
        {
            base.Initialise();
            _appliances = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CAppliance), typeof(CPosition) },
                None = new ComponentType[] { typeof(CRrCardDisabled), typeof(CRrHatch) },
            });
            _disabled = GetEntityQuery(typeof(CRrCardDisabled));
        }

        protected override void OnUpdate()
        {
            bool on = RRFeatures.IsMatch(EntityManager) && RrCardEffects.ApronOff && Has<SIsDayTime>();
            if (!on)
            {
                if (!_disabled.IsEmpty)
                {
                    int n = _disabled.CalculateEntityCount();
                    EntityManager.RemoveComponent<CDisableAppliance>(_disabled);
                    EntityManager.RemoveComponent<CRrCardDisabled>(_disabled);
                    Debug.Log($"[RR] Nothing Under the Sun: {n} apron appliances work again");
                }
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null || _appliances.IsEmpty)
            {
                return;
            }
            int added = 0;
            using (NativeArray<Entity> found = _appliances.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    if (Has<CHeldBy>(e))
                    {
                        continue;
                    }
                    lot.Locate(EntityManager.GetComponentData<CPosition>(e).Position, out RrArea area);
                    if (area != RrArea.Apron)
                    {
                        continue;
                    }
                    EntityManager.AddComponent<CRrCardDisabled>(e);
                    if (!Has<CDisableAppliance>(e))
                    {
                        EntityManager.AddComponent<CDisableAppliance>(e);
                    }
                    added++;
                }
            }
            if (added > 0)
            {
                Debug.Log($"[RR] Nothing Under the Sun: {added} apron appliances switched off for the service");
            }
        }
    }

    // On an appliance ApronBlackout switched off.
    public struct CRrCardDisabled : IComponentData, IModComponent
    {
    }

    // Faulty Wiring / Faulty Equipment: vanilla's process speed for an item on an appliance (KD ProcessesView
    // .GetRelevantProcess, whose only caller is KM ApplyItemProcesses, host) is multiplied by RrCardEffects.SpeedFactor
    // for good processes; burning and other bad processes keep their speed, so the card only makes the game harder.
    [HarmonyPatch(typeof(ProcessesView), nameof(ProcessesView.GetRelevantProcess))]
    public static class ProcessSpeedCard
    {
        // Test hooks only: read vanilla's own speed.
        public static bool Bypass;

        public static void Postfix(bool __result, ref ApplianceProcessPair process)
        {
            float f = RrCardEffects.SpeedFactor;
            if (__result && f != 1f && !process.IsBad && !Bypass)
            {
                process = new ApplianceProcessPair(process.Process, process.IsAutomatic, process.Speed * f, process.IsBad);
            }
        }
    }
}
