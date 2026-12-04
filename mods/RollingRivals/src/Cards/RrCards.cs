using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Cards
{
    // v0.2.1-D: RR's own daily modifier cards (roadmap "v0.2.1-D: Cards"). Vanilla's cards stay stripped
    // (RemoveCardOptions); these are RR rules, drawn by the host and kept as one CRrCard entity per card in play.
    // The ids are on the wire (HudWire's K record), so they must never change.
    public enum RrCard
    {
        None = 0,
        // Easy
        RushHour = 1,
        SlowDay = 2,
        PromoCodes = 3,
        BigTippers = 4,
        ShortFuse = 5,
        EasygoingCrowd = 6,
        Inflation = 7,
        TightMargins = 8,
        FickleCrowd = 9,
        WordOfMouth = 10,
        BadReviews = 11,
        AdventurousEaters = 12,
        // v0.2.1 feedback: an easy card added after the sets (ids 26..29 are reserved, so 35).
        Indecisive = 35,
        // Medium
        FaultyWiring = 13,
        HotPotato = 14,
        FoodCritics = 15,
        PriceGouging = 16,
        LunchRush = 17,
        PickyEaters = 18,
        // Hard
        FaultyEquipment = 19,
        FoodSnobs = 20,
        CateringJob = 21,
        SkeletonCrew = 22,
        // Extreme
        HighStakes = 23,
        NothingUnderTheSun = 24,
        // Fixed: added when sudden death starts, never drawn.
        SuddenDeath = 25,

        // ---- Cards set 2 (ids 30..34; 26..29 left for cards added alongside) ----
        // Medium
        DoubleDipper = 30,
        BadNeighbors = 31,
        // Hard
        StickySituation = 32,
        ReputationMatters = 33,
        RoughStart = 34,
        // ---- end cards set 2
        // ---- 5 Finger Discount / I'll Eat Anything (Cards/FiveFingerDiscount.cs, Cards/EatAnything.cs). Ids 26..29 are
        // reserved for this block (other new cards use 30+); Def looks ids up by value.
        FiveFingerDiscount = 26,
        IllEatAnything = 27,
        // ---- end 5 Finger Discount / I'll Eat Anything
    }

    public enum RrCardDifficulty
    {
        None = 0,
        Easy = 1,
        Medium = 2,
        Hard = 3,
        Extreme = 4,
        Fixed = 5,
    }

    // A card in play (one entity per card, so an easy card drawn twice is two entities). Day: the day it was drawn for
    // (the sudden-death day for the Sudden Death card). Forced: added by the devCards setting, not drawn.
    public struct CRrCard : IComponentData, IModComponent
    {
        public int Card;
        public int Day;
        public bool Forced;
    }

    public sealed class RrCardDef
    {
        public RrCard Card;
        public string Name;
        public RrCardDifficulty Difficulty;
        // Non-easy cards only: a non-easy card can't be drawn while another non-easy card with the same tag is in play.
        public string Tag;
        // What it does, for the reveal, the pause menu and the logs.
        public string Effect;
    }

    public static class RrCards
    {
        public static readonly RrCardDef[] All =
        {
            D(RrCard.RushHour, "Rush Hour", RrCardDifficulty.Easy, null, "+15% customers"),
            D(RrCard.SlowDay, "Slow Day", RrCardDifficulty.Easy, null, "-10% customers, +10% dish payment"),
            D(RrCard.PromoCodes, "Promo Codes", RrCardDifficulty.Easy, null, "10% of customers pay half"),
            D(RrCard.BigTippers, "Big Tippers", RrCardDifficulty.Easy, null, "10% of customers pay double"),
            D(RrCard.ShortFuse, "Short Fuse", RrCardDifficulty.Easy, null, "-10% patience"),
            D(RrCard.EasygoingCrowd, "Easygoing Crowd", RrCardDifficulty.Easy, null, "+10% patience"),
            D(RrCard.Inflation, "Inflation", RrCardDifficulty.Easy, null, "letters +15%, dish payment +10%"),
            D(RrCard.TightMargins, "Tight Margins", RrCardDifficulty.Easy, null, "-10% dish payment, rerolls -1 coin"),
            D(RrCard.FickleCrowd, "Fickle Crowd", RrCardDifficulty.Easy, null, "+15% chance a lost customer moves to another truck"),
            D(RrCard.WordOfMouth, "Word of Mouth", RrCardDifficulty.Easy, null, "+1 reputation per serve"),
            D(RrCard.BadReviews, "Bad Reviews", RrCardDifficulty.Easy, null, "+1 reputation lost per walk-away"),
            D(RrCard.AdventurousEaters, "Adventurous Eaters", RrCardDifficulty.Easy, null, "+10% variant orders"),
            D(RrCard.Indecisive, "Indecisive", RrCardDifficulty.Easy, null, "customers take 10% longer to order"),
            D(RrCard.FaultyWiring, "Faulty Wiring", RrCardDifficulty.Medium, "speed", "appliances run at 0.9x speed"),
            D(RrCard.HotPotato, "Hot Potato", RrCardDifficulty.Medium, "customers", "angry customers always move to another truck"),
            D(RrCard.FoodCritics, "Food Critics", RrCardDifficulty.Medium, "reputation", "walk-away reputation loss x2"),
            D(RrCard.PriceGouging, "Price Gouging", RrCardDifficulty.Medium, "economy", "letters +50%"),
            D(RrCard.LunchRush, "Lunch Rush", RrCardDifficulty.Medium, "customers", "customers arrive in bursts"),
            D(RrCard.PickyEaters, "Picky Eaters", RrCardDifficulty.Medium, "variants", "a variant order that walks away costs 2 more reputation"),
            D(RrCard.FaultyEquipment, "Faulty Equipment", RrCardDifficulty.Hard, "speed", "appliances run at 0.8x speed"),
            D(RrCard.FoodSnobs, "Food Snobs", RrCardDifficulty.Hard, "customers",
                "customers have a 5% chance to leave without eating or paying after being served. They incur no reputation penalty and can move on to other trucks."),
            D(RrCard.CateringJob, "Catering Job", RrCardDifficulty.Hard, "economy", "no payment at the window; 500 coins at the end of the day, -100 per lost customer"),
            D(RrCard.SkeletonCrew, "Skeleton Crew", RrCardDifficulty.Hard, "patience", "patience -30%"),
            D(RrCard.HighStakes, "High Stakes", RrCardDifficulty.Extreme, "reputation", "reputation loss x3, reputation gain x10"),
            D(RrCard.NothingUnderTheSun, "Nothing Under the Sun", RrCardDifficulty.Extreme, "speed", "appliances outside the truck don't work during service"),
            D(RrCard.SuddenDeath, "Sudden Death", RrCardDifficulty.Fixed, null, "Endless. Losing reputation eliminates you instantly."),

            // ---- Cards set 2 ----
            D(RrCard.DoubleDipper, "Double Dipper", RrCardDifficulty.Medium, "customers",
                "customers have a 25% chance to move to another truck after being served. Each customer can only trigger this effect once."),
            D(RrCard.BadNeighbors, "Bad Neighbors", RrCardDifficulty.Medium, "reputation",
                "when a truck loses rep, all other trucks lose 2 rep. (This effect does not trigger itself.)"),
            D(RrCard.StickySituation, "Sticky Situation", RrCardDifficulty.Hard, "mess", "start the day with a medium mess on every free tile."),
            D(RrCard.ReputationMatters, "Reputation Matters", RrCardDifficulty.Hard, "customers",
                "trucks with lower reputation get fewer customers. (100% customers at 100% reputation, 50% customers at 0% reputation."
                + " Stacks multiplicatively with other reputation modifiers.)"),
            D(RrCard.RoughStart, "Rough Start", RrCardDifficulty.Hard, "reputation",
                "trucks start each day with reduced reputation. (-10*D where D is the current day number. No effect in sudden death.)"),
            // ---- end cards set 2

            // ---- 5 Finger Discount / I'll Eat Anything
            D(RrCard.FiveFingerDiscount, "5 Finger Discount", RrCardDifficulty.Medium, "thief",
                "now and then a thief runs to a window and steals the food left in it"),
            D(RrCard.IllEatAnything, "I'll Eat Anything", RrCardDifficulty.Medium, "orders",
                "customers take any dish in the window; a dish they didn't order pays 20%"),
            // ---- end 5 Finger Discount / I'll Eat Anything
        };

        // By id, not by place in All: ids need not be contiguous (cards set 2 starts at 30).
        private static readonly Dictionary<RrCard, RrCardDef> ById = All.ToDictionary(d => d.Card);

        public static readonly int MaxId = All.Max(d => (int)d.Card);

        public static RrCardDef Def(RrCard card) => ById.TryGetValue(card, out RrCardDef def) ? def : null;

        public static string Name(RrCard card) => Def(card)?.Name ?? card.ToString();

        // Card name or enum name, any case, spaces ignored ("Rush Hour", "rushhour", "RushHour").
        public static RrCard Parse(string text)
        {
            string key = new string((text ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            if (key.Length == 0)
            {
                return RrCard.None;
            }
            if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && Def((RrCard)id) != null)
            {
                return (RrCard)id;
            }
            foreach (RrCardDef d in All)
            {
                if (d.Card.ToString().ToLowerInvariant() == key)
                {
                    return d.Card;
                }
            }
            return RrCard.None;
        }

        public static List<RrCard> ParseList(string text)
        {
            var cards = new List<RrCard>();
            foreach (string part in (text ?? "").Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                RrCard c = Parse(part);
                if (c != RrCard.None)
                {
                    cards.Add(c);
                }
            }
            return cards;
        }

        // ---- The schedule (pure) ----

        // The difficulty a day draws, before the random 50/50 and 90/10 rolls. Day 1 and sudden death (any day after the
        // final day) never draw. The final day draws hard or extreme. The days in between follow the default 6-day
        // schedule's middle (days 2..5: easy, easy, easy-or-medium, medium), stretched or shrunk over however many middle
        // days the match has, so the first middle day is always easy and the last one medium (one middle day: easy).
        public enum Slot
        {
            None,
            Easy,
            EasyOrMedium,
            Medium,
            HardOrExtreme,
        }

        private static readonly Slot[] Middle = { Slot.Easy, Slot.Easy, Slot.EasyOrMedium, Slot.Medium };

        public static Slot SlotFor(int day, int finalDay)
        {
            if (day <= 1 || day > finalDay)
            {
                return Slot.None;
            }
            if (day == finalDay)
            {
                return Slot.HardOrExtreme;
            }
            int middleDays = finalDay - 2;
            if (middleDays <= 1)
            {
                return Slot.Easy;
            }
            int index = Mathf.RoundToInt((float)(day - 2) * (Middle.Length - 1) / (middleDays - 1));
            return Middle[Mathf.Clamp(index, 0, Middle.Length - 1)];
        }

        // The difficulty to draw: 50/50 for easy-or-medium, 90/10 for hard-or-extreme (roll in 0..1).
        public static RrCardDifficulty Roll(Slot slot, double roll)
        {
            switch (slot)
            {
                case Slot.Easy: return RrCardDifficulty.Easy;
                case Slot.EasyOrMedium: return roll < 0.5 ? RrCardDifficulty.Easy : RrCardDifficulty.Medium;
                case Slot.Medium: return RrCardDifficulty.Medium;
                case Slot.HardOrExtreme: return roll < 0.9 ? RrCardDifficulty.Hard : RrCardDifficulty.Extreme;
                default: return RrCardDifficulty.None;
            }
        }

        // Whether a card may be drawn with these cards in play: easy cards always (any number of copies); a non-easy card
        // once, and not while another non-easy card with its tag is in play. Tags never block easy cards. The fixed Sudden
        // Death card is never drawn.
        public static bool Allowed(RrCard card, IEnumerable<RrCard> inPlay)
        {
            RrCardDef def = Def(card);
            if (def == null || def.Difficulty == RrCardDifficulty.Fixed || def.Difficulty == RrCardDifficulty.None)
            {
                return false;
            }
            if (def.Difficulty == RrCardDifficulty.Easy)
            {
                return true;
            }
            foreach (RrCard c in inPlay)
            {
                RrCardDef other = Def(c);
                if (c == card || (other != null && other.Difficulty != RrCardDifficulty.Easy && other.Tag != null && other.Tag == def.Tag))
                {
                    return false;
                }
            }
            return true;
        }

        // Draws one card of the difficulty, evenly among the allowed ones. When none is allowed (every card of that
        // difficulty drawn or tag-blocked) it falls back to the next easier difficulty (extreme -> hard -> medium -> easy),
        // and logs it; easy always has a card.
        public static RrCard Draw(RrCardDifficulty difficulty, IList<RrCard> inPlay, Func<double> roll, out RrCardDifficulty drawnFrom)
        {
            for (RrCardDifficulty d = difficulty; d >= RrCardDifficulty.Easy; d--)
            {
                List<RrCard> options = All.Where(c => c.Difficulty == d && Allowed(c.Card, inPlay)).Select(c => c.Card).ToList();
                if (options.Count > 0)
                {
                    drawnFrom = d;
                    return options[Mathf.Min(options.Count - 1, (int)(roll() * options.Count))];
                }
            }
            drawnFrom = RrCardDifficulty.None;
            return RrCard.None;
        }

        private static RrCardDef D(RrCard card, string name, RrCardDifficulty difficulty, string tag, string effect) =>
            new RrCardDef { Card = card, Name = name, Difficulty = difficulty, Tag = tag, Effect = effect };
    }

    // The cards in play on the host, and what they add up to. Kept current by TrackRrCards (every frame of a match,
    // cleared outside one) and by RrCardDraws when it adds a card, so every rule reads plain numbers. Everything here is 1
    // (or 0, or off) with no card in play, so the rules behave as before v0.2.1-D. Stacking (roadmap: easy cards stack
    // additively): each copy adds its step; the sum is clamped to the easy floor and ceiling (cardEasyFloorPercent,
    // cardEasyCeilingPercent for multipliers, cardEasyChanceCeilingPercent for chances, cardEasyFlatCeiling for
    // reputation steps). Medium and harder cards are at most one each and multiply on top.
    public static class RrCardEffects
    {
        private static readonly int[] Counts = new int[RrCards.MaxId + 1];

        public static int Total { get; private set; }

        public static int Of(RrCard card) => (int)card >= 0 && (int)card < Counts.Length ? Counts[(int)card] : 0;

        public static bool Has(RrCard card) => Of(card) > 0;

        public static void SetCounts(IEnumerable<RrCard> cards)
        {
            Array.Clear(Counts, 0, Counts.Length);
            int total = 0;
            foreach (RrCard c in cards)
            {
                if ((int)c > 0 && (int)c < Counts.Length)
                {
                    Counts[(int)c]++;
                    total++;
                }
            }
            Total = total;
        }

        public static void Clear()
        {
            if (Total != 0)
            {
                SetCounts(Array.Empty<RrCard>());
            }
        }

        private static float Floor => RrConfig.CardEasyFloor;
        private static float Ceiling => Mathf.Max(Floor, RrConfig.CardEasyCeiling);

        private static float Stack(float value) => Mathf.Clamp(value, Floor, Ceiling);

        private static float Chance(float value) => Mathf.Clamp(value, 0f, RrConfig.CardEasyChanceCeiling);

        // Customer volume (ArrivalRules.PerSecond): Rush Hour +15%, Slow Day -10% per copy.
        public static float CustomerFactor => Stack(1f + (0.15f * Of(RrCard.RushHour)) - (0.10f * Of(RrCard.SlowDay)));

        // Dish payment (SettleCustomerPayments): Slow Day +10%, Inflation +10%, Tight Margins -10% per copy.
        public static float PaymentFactor => Stack(1f + (0.10f * Of(RrCard.SlowDay)) + (0.10f * Of(RrCard.Inflation)) - (0.10f * Of(RrCard.TightMargins)));

        // Promo Codes: 10% of customers per copy pay half; Big Tippers: 10% per copy pay double (one roll per customer).
        public static float PromoChance => Chance(0.10f * Of(RrCard.PromoCodes));

        public static float TipChance => Chance(0.10f * Of(RrCard.BigTippers));

        // Both patience bars (RrPatience): Short Fuse -10%, Easygoing Crowd +10% per copy; Skeleton Crew x0.7 on top.
        public static float PatienceFactor =>
            Stack(1f - (0.10f * Of(RrCard.ShortFuse)) + (0.10f * Of(RrCard.EasygoingCrowd))) * (Has(RrCard.SkeletonCrew) ? 0.7f : 1f);

        // Ordering time (RrIndecisive: a window customer's vanilla thinking time, CGroupChoosingOrder.RemainingTime):
        // Indecisive +10% per copy.
        public static float OrderTimeFactor => Stack(1f + (0.10f * Of(RrCard.Indecisive)));

        // Letter prices (TruckShopPicker): Inflation +15% per copy; Price Gouging x1.5 on top.
        public static float LetterPriceFactor => Stack(1f + (0.15f * Of(RrCard.Inflation))) * (Has(RrCard.PriceGouging) ? 1.5f : 1f);

        // Tight Margins: each copy takes 1 coin off every truck's reroll price when drawn (RrCardDraws), never below 0.
        public const int RerollDiscountPerCopy = 1;

        // A lost customer's transfer chance (ReputationRules.TriesTransfer): Fickle Crowd +15% per copy, up to 100%; Hot
        // Potato makes it 100%. The once-only transfer limit stays.
        public static float TransferChance(float baseChance) =>
            Has(RrCard.HotPotato) ? 1f : Mathf.Clamp01(baseChance + (0.15f * Of(RrCard.FickleCrowd)));

        // Reputation steps (ReputationRules): Word of Mouth +1 per serve, Bad Reviews +1 per walk-away, per copy.
        public static int ServeBonus => Mathf.Min(RrConfig.CardEasyFlatCeiling, Of(RrCard.WordOfMouth));

        public static int LossBonus => Mathf.Min(RrConfig.CardEasyFlatCeiling, Of(RrCard.BadReviews));

        // Food Critics x2 and High Stakes x3 on a walk-away; High Stakes x10 on a serve.
        public static int LossMultiplier => (Has(RrCard.FoodCritics) ? 2 : 1) * (Has(RrCard.HighStakes) ? 3 : 1);

        public static int GainMultiplier => Has(RrCard.HighStakes) ? 10 : 1;

        // Picky Eaters: a variant order that walks away costs this much more.
        public static int VariantLossExtra => Has(RrCard.PickyEaters) ? 2 : 0;

        // Variant order chance (TruckVariants): Adventurous Eaters +10% per copy.
        public static float VariantChance(float baseChance) => Mathf.Clamp01(baseChance + Chance(0.10f * Of(RrCard.AdventurousEaters)));

        // Good processes on every appliance (ProcessSpeedCard): Faulty Wiring 0.9x, Faulty Equipment 0.8x (same tag, so
        // never both).
        public static float SpeedFactor => Has(RrCard.FaultyEquipment) ? 0.8f : Has(RrCard.FaultyWiring) ? 0.9f : 1f;

        // Nothing Under the Sun: appliances on the aprons are broken during service (ApronBlackout).
        public static bool ApronOff => Has(RrCard.NothingUnderTheSun);

        public static bool LunchRush => Has(RrCard.LunchRush);

        public static bool Catering => Has(RrCard.CateringJob);

        public static bool FoodSnobs => Has(RrCard.FoodSnobs);

        // ---- Cards set 2 ----
        public static bool DoubleDipper => Has(RrCard.DoubleDipper);

        public static bool BadNeighbors => Has(RrCard.BadNeighbors);

        public static bool StickySituation => Has(RrCard.StickySituation);

        public static bool ReputationMatters => Has(RrCard.ReputationMatters);

        public static bool RoughStart => Has(RrCard.RoughStart);

        // Reputation Matters: the share of a truck's customers it keeps, from reputationMattersFloorPercent (50%) at 0
        // reputation up to 100% at maxReputation; 1 without the card.
        public static float CustomerShare(int reputation) =>
            !ReputationMatters ? 1f
                : Mathf.Lerp(RrConfig.ReputationMattersFloor, 1f, Mathf.Clamp01((float)reputation / Mathf.Max(1, RrConfig.MaxReputation)));

        // Rough Start: what a truck loses at the start of day `day` (roughStartPerDay x day).
        public static int RoughStartLoss(int day) => RoughStart ? RrConfig.RoughStartPerDay * Mathf.Max(0, day) : 0;
        // ---- end cards set 2
        // 5 Finger Discount: thieves during service (ThiefSpawner). I'll Eat Anything: window customers take any finished
        // dish (EatAnything), a wrong one paying RrConfig.EatAnythingPayment.
        public static bool Thieves => Has(RrCard.FiveFingerDiscount);

        public static bool EatAnything => Has(RrCard.IllEatAnything);

        public static string Describe() =>
            $"customers x{CustomerFactor:0.##}, payment x{PaymentFactor:0.##}, promo {PromoChance:0.##}, tips {TipChance:0.##}, patience x{PatienceFactor:0.##},"
            + $" letters x{LetterPriceFactor:0.##}, transfer {TransferChance(RrConfig.TransferChance):0.##}, serve +{ServeBonus} x{GainMultiplier},"
            + $" loss +{LossBonus} x{LossMultiplier} (+{VariantLossExtra} variant), variants {VariantChance(RrConfig.VariantOrderChance):0.##},"
            + $" speed x{SpeedFactor:0.##}{(ApronOff ? ", apron off" : "")}{(LunchRush ? ", lunch rush" : "")}{(Catering ? ", catering" : "")}{(FoodSnobs ? ", food snobs" : "")}"
            + $"{(DoubleDipper ? ", double dipper" : "")}{(BadNeighbors ? ", bad neighbors" : "")}{(StickySituation ? ", sticky situation" : "")}"
            + $"{(ReputationMatters ? ", reputation matters" : "")}{(RoughStart ? ", rough start" : "")}"
            + $"{(Thieves ? ", thieves" : "")}{(EatAnything ? ", eat anything" : "")}";
    }
}
