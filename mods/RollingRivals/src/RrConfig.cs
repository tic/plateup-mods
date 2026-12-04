using ModCommon;
using UnityEngine;

namespace RollingRivals
{
    // Every tunable RR number. They are declared in settings.json (the "config" group, KitchenLib preferences for
    // "tic.rollingrivals.config", editable in that file or in the mod manager) and read here through handles, which
    // clamp to the declared limits. In game: the setup timer and final day in "Rolling Rivals Match"
    // (Lobby/MatchSettingsMenu.cs) and the dev menu's dev-match dishes.
    public static class RrConfig
    {
        // Also holds the feature toggles (RRFeatures.Set).
        public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "RR");

        private static readonly IntSetting _truckCount = I("truckCount");
        private static readonly IntSetting _startingReputation = I("startingReputation");
        private static readonly IntSetting _maxReputation = I("maxReputation");
        private static readonly IntSetting _reputationPerServe = I("reputationPerServe");
        private static readonly IntSetting _customerLostPenalty = I("customerLostPenalty");
        private static readonly IntSetting _transferredCustomerLostPenalty = I("transferredCustomerLostPenalty");
        private static readonly IntSetting _transferChancePercent = I("transferChancePercent");
        private static readonly IntSetting _devTransferChancePercent = I("devTransferChancePercent");
        private static readonly IntSetting _maxRecipeStars = I("maxRecipeStars");
        private static readonly IntSetting _poolIncludesDessertBases = I("poolIncludesDessertBases");
        private static readonly IntSetting _blueprintsPerTruck = I("lettersPerTruck");
        private static readonly IntSetting _rerollStartCost = I("rerollStartCost");
        private static readonly IntSetting _rerollCostStep = I("rerollCostStep");
        private static readonly IntSetting _upgradeChancePercent = I("upgradeChancePercent");
        private static readonly IntSetting _paymentMultiplier = I("paymentMultiplier");
        private static readonly IntSetting _devSetupSeconds = I("devSetupSeconds");
        private static readonly IntSetting _countdownSeconds = I("countdownSeconds");
        private static readonly IntSetting _dayBannerSeconds = I("dayBannerSeconds");
        private static readonly IntSetting _resultsSeconds = I("resultsSeconds");
        private static readonly IntSetting _suddenDeathRampSeconds = I("suddenDeathRampSeconds");
        private static readonly IntSetting _suddenDeathMidIntervalTenths = I("suddenDeathMidIntervalTenths");
        private static readonly IntSetting _suddenDeathEndIntervalTenths = I("suddenDeathEndIntervalTenths");
        private static readonly IntSetting _suddenDeathMidPatiencePercent = I("suddenDeathMidPatiencePercent");
        private static readonly IntSetting _suddenDeathMinPatiencePercent = I("suddenDeathFinalPatiencePercent");
        private static readonly IntSetting _customerVolumePercent = I("customerVolumePercent");
        private static readonly IntSetting _crewLeftGraceSeconds = I("crewLeftGraceSeconds");
        private static readonly IntSetting _repPopupTenths = I("repPopupTenths");
        private static readonly IntSetting _windowPatienceSeconds = I("windowPatienceSeconds");
        private static readonly IntSetting _linePatienceSeconds = I("linePatienceSeconds");
        private static readonly IntSetting _recipeStarPatienceBonusPercent = I("recipeStarPatienceBonusPercent");
        private static readonly IntSetting _baseCustomersPerTruck = I("baseCustomersPerTruck");
        private static readonly IntSetting _dailyCustomerIncreasePercent = I("dailyCustomerIncreasePercent");
        private static readonly IntSetting _lineLengthWeightExponentPercent = I("lineLengthWeightExponentPercent");
        private static readonly IntSetting _windowArriveTimeoutSeconds = I("windowArriveTimeoutSeconds");
        private static readonly IntSetting _leaveTimeoutSeconds = I("leaveTimeoutSeconds");
        private static readonly IntSetting _parkingLotDepth = I("parkingLotDepth");
        private static readonly IntSetting _customerTint = I("customerTint");
        private static readonly IntSetting _confinePlayers = I("confinePlayers");
        private static readonly IntSetting _customerTintPercent = I("customerTintPercent");

        // --- v0.2.1-B Ownership (Match/Ownership.cs) ---
        private static readonly IntSetting _rivalLock = I("rivalLock");
        private static readonly IntSetting _rivalDoorBarrier = I("rivalDoorBarrier");
        // --- end v0.2.1-B ---

        // The match settings the host picks in the "Rolling Rivals Match" menu (Lobby/MatchSettingsMenu.cs).
        public static readonly ChoiceSetting SetupMinutesSetting = All.Choice("config.setupMinutes");
        public static readonly IntSetting FinalDaySetting = All.Int("config.finalDay");

        // Dev matches only: the dish (Dish ID) each truck brings, 0 = the dish the run was started with. Set from the dev
        // menu in HQ before starting the run; the lobby (milestone G) replaces this.
        public const int DevDishSlots = 4;

        private static readonly IntSetting[] _devDishes = { I("devDishTruck0"), I("devDishTruck1"), I("devDishTruck2"), I("devDishTruck3") };

        public static int TruckCount => _truckCount.Value;
        public static int StartingReputation => _startingReputation.Value;
        public static int MaxReputation => Mathf.Max(StartingReputation, _maxReputation.Value);
        public static int ReputationPerServe => _reputationPerServe.Value;
        // Roadmap "Reputation and elimination": losing a customer -10, losing one who transferred in from another truck -5.
        public static int CustomerLostPenalty => _customerLostPenalty.Value;
        public static int TransferredCustomerLostPenalty => _transferredCustomerLostPenalty.Value;
        // Chance a lost customer joins another running truck's line instead of leaving the lot (roadmap: 35%, allowed
        // range 25 to 50).
        // devTransferChancePercent (tests only, -1 = off) replaces it, unclamped 0..100, so a test can force transfers.
        public static float TransferChance => _devTransferChancePercent.Value >= 0
            ? _devTransferChancePercent.Value / 100f
            : _transferChancePercent.Value / 100f;
        public static int MaxRecipeStars => _maxRecipeStars.Value;
        // Recipe pool (Recipes/RecipePool.cs): also offer base dishes whose only menu items are desserts (coffee, cakes,
        // sundaes). Open user question; 0 = no.
        public static bool PoolIncludesDessertBases => _poolIncludesDessertBases.Value != 0;

        // Economy (src/Economy/). Blueprint letters each truck gets each night (v0.2: 5; key renamed from blueprintsPerTruck
        // so a saved v0.1 value of 3 doesn't override the new default; suddenDeathFinalPatiencePercent likewise), the first reroll's cost (vanilla
        // CreateRerollCostTracker: 10) and what each reroll adds (v0.2: 1; vanilla IncreasedRerollCost adds 10), never reset.
        public static int BlueprintsPerTruck => _blueprintsPerTruck.Value;
        public static int RerollStartCost => _rerollStartCost.Value;
        public static int RerollCostStep => _rerollCostStep.Value;
        // v0.2: the chance each letter is an upgraded appliance (TruckShopPicker), and the customer payment multiplier
        // (SettleCustomerPayments; playtest 1: the short match needs more money to automate).
        public static float UpgradeChance => _upgradeChancePercent.Value / 100f;
        public static int PaymentMultiplier => _paymentMultiplier.Value;

        // Match flow (Match/MatchFlow.cs). Host settings, snapshotted into the match when it starts (RrMatchStart.Prepare):
        // the setup timer (1, 2, 3 or 5 minutes; anything else counts as 2) and the final day.
        // devSetupSeconds (tests only, -1 = off) replaces the setup timer, in seconds.
        public static int SetupSeconds
        {
            get
            {
                int dev = _devSetupSeconds.Value;
                return dev >= 0 ? Mathf.Max(1, dev) : SetupMinutesSetting.Value * 60;
            }
        }

        public static int FinalDay => FinalDaySetting.Value;
        public static int CountdownSeconds => _countdownSeconds.Value;
        // The night banner with each truck's day, before the setup timer starts.
        public static int DayBannerSeconds => _dayBannerSeconds.Value;
        // The results screen, then everyone goes back to HQ.
        public static int ResultsSeconds => _resultsSeconds.Value;
        // Sudden death (v0.2, user decision 2026-11-30), in two stages of RampSeconds (5 min) each: a truck's customer
        // interval goes from the final day's down to MidInterval (5 s), then down to EndInterval (1 s) and stays; patience
        // goes from 100% down to MidPatience (50%), then down to MinPatience (15%) and stays.
        public static float SuddenDeathRampSeconds => _suddenDeathRampSeconds.Value;
        public static float SuddenDeathMidInterval => _suddenDeathMidIntervalTenths.Value / 10f;
        public static float SuddenDeathEndInterval => _suddenDeathEndIntervalTenths.Value / 10f;
        public static float SuddenDeathMidPatience => _suddenDeathMidPatiencePercent.Value / 100f;
        public static float SuddenDeathMinPatience => _suddenDeathMinPatiencePercent.Value / 100f;
        // A truck whose whole crew left is eliminated after this many seconds unless one of them comes back; it is inert
        // (no customers) meanwhile. 0 = at once.
        public static int CrewLeftGraceSeconds => _crewLeftGraceSeconds.Value;
        // A reputation popup's time on screen, rise and fade (user decision 2026-11-26: about a second), tenths of a second.
        public static float RepPopupSeconds => _repPopupTenths.Value / 10f;

        // Patience (Lines/RrPatience.cs). PROVISIONAL, to tune in playtests; the reasoning is in docs/GAME_INTERNALS.md
        // "Lines and patience". Window: how long the customer at the hatch waits for its food. Line: how long the line
        // waits between two advances before its longest-waiting customer gives up. Both get +RecipeStarPatienceBonus per
        // recipe star above 1 (roadmap: 15%).
        public static int WindowPatienceSeconds => _windowPatienceSeconds.Value;
        public static int LinePatienceSeconds => _linePatienceSeconds.Value;
        public static float RecipeStarPatienceBonus => _recipeStarPatienceBonusPercent.Value / 100f;

        // Customer volume (Lines/ArrivalRules.cs). PROVISIONAL: customers per truck per 100 s of service on day 1, and
        // how much that rate grows each day, as a percentage of the day-1 rate (vanilla grows 25%; see GAME_INTERNALS.md).
        public static float BaseCustomersPerTruck => _baseCustomersPerTruck.Value;
        // v0.2: every customer rate (the base and the daily increase alike) x this (playtest 1: 10-20% faster; 115%).
        public static float CustomerVolume => _customerVolumePercent.Value / 100f;
        public static float DailyCustomerIncrease => _dailyCustomerIncreasePercent.Value / 100f;
        // How strongly an arriving customer prefers short lines: weight / (1 + line length) ^ exponent. 100 = 1.0.
        public static float LineLengthWeightExponent => _lineLengthWeightExponentPercent.Value / 100f;

        // Watchdogs (Hatch/HatchSystems.cs, Lines/LineSystems.cs): a customer still walking to its window or line place
        // after this many seconds is put there; a leaving customer still on the lot after this many seconds is put at
        // vanilla's leave point.
        public static int WindowArriveTimeoutSeconds => _windowArriveTimeoutSeconds.Value;
        public static int LeaveTimeoutSeconds => _leaveTimeoutSeconds.Value;

        // How far the HQ parking lot reaches out from the HQ's -x wall, in tiles (host only; clients read the lot
        // from the floor plan). The lobby needs 12 (Lobby.LobbyLayout.Depth); AddParkingLot raises anything smaller.
        public static int ParkingLotDepth => _parkingLotDepth.Value;

        // Customers wear the colour of the truck they were first assigned to (Customers/CustomerTint.cs; user decision
        // 2026-11-26). The switch is the host's (it decides whether the colour is sent); the strength is read by each machine
        // when it draws: 0 = the customer's own vanilla colour, 100 = the pure truck colour.
        public static bool CustomerTint => _customerTint.Value != 0;

        // v0.2 (playtest 1, shared dumpster): players are kept inside their own truck + apron + ring. Off by default, so
        // anyone can walk to the dumpster (and, for now, to other trucks). Read by every machine (the invisible walls are
        // built on each) and by the host (ConfinePlayers), so all players should use the same value.
        public static bool ConfinePlayers => _confinePlayers.Value != 0;
        public static float CustomerTintStrength => _customerTintPercent.Value / 100f;

        // --- v0.2.1-B Ownership (Match/Ownership.cs) ---
        // Host: rivals can't interact with another truck's things in setup, nor inside it or with its grabbers in service.
        public static bool RivalLock => _rivalLock.Value != 0;
        // Every machine (the barrier collider at each back door) and the host (a rival inside a truck in service is put
        // outside its back door), so all players should use the same value.
        public static bool RivalDoorBarrier => _rivalDoorBarrier.Value != 0;
        // --- end v0.2.1-B ---

        public static int DevDish(int truck) => truck >= 0 && truck < DevDishSlots ? _devDishes[truck].Value : 0;

        public static void SetDevDish(int truck, int dish)
        {
            if (truck >= 0 && truck < DevDishSlots)
            {
                _devDishes[truck].Set(dish);
            }
        }

        // ---- v0.2.1-C opt-in variants (Recipes/TruckVariants.cs). Kept together so other v0.2.1 milestones' additions don't
        // interleave. The chance each customer of a truck that can make a variant orders one (35%; tests force 100), and
        // what a variant order pays, as a percentage of the base payment (150 = x1.5).
        private static readonly IntSetting _variantOrderPercent = I("variantOrderPercent");
        private static readonly IntSetting _variantPaymentPercent = I("variantPaymentPercent");

        public static float VariantOrderChance => _variantOrderPercent.Value / 100f;
        public static float VariantPaymentMultiplier => _variantPaymentPercent.Value / 100f;
        // ---- end v0.2.1-C

        // ---- v0.2.1-D cards (Cards/). Whether the host draws a card each day; the easy-card stacking floor and ceilings
        // (multipliers, chances, flat reputation steps); the Food Snobs, Catering Job and Lunch Rush numbers; how long the
        // new card is shown; and devCards (tests: cards put in play at the first setup).
        private static readonly IntSetting _dailyCards = I("dailyCards");
        private static readonly IntSetting _cardEasyFloorPercent = I("cardEasyFloorPercent");
        private static readonly IntSetting _cardEasyCeilingPercent = I("cardEasyCeilingPercent");
        private static readonly IntSetting _cardEasyChanceCeilingPercent = I("cardEasyChanceCeilingPercent");
        private static readonly IntSetting _cardEasyFlatCeiling = I("cardEasyFlatCeiling");
        private static readonly IntSetting _foodSnobsPercent = I("foodSnobsPercent");
        private static readonly IntSetting _cateringPay = I("cateringPay");
        private static readonly IntSetting _cateringPenalty = I("cateringPenalty");
        private static readonly IntSetting _lunchRushBurstPerTruck = I("lunchRushBurstPerTruck");
        private static readonly IntSetting _cardRevealSeconds = I("cardRevealSeconds");
        private static readonly StringSetting _devCards = All.String("config.devCards");

        public static bool DailyCards => _dailyCards.Value != 0;
        public static float CardEasyFloor => _cardEasyFloorPercent.Value / 100f;
        public static float CardEasyCeiling => _cardEasyCeilingPercent.Value / 100f;
        public static float CardEasyChanceCeiling => _cardEasyChanceCeilingPercent.Value / 100f;
        public static int CardEasyFlatCeiling => _cardEasyFlatCeiling.Value;
        public static float FoodSnobsChance => _foodSnobsPercent.Value / 100f;
        public static int CateringPay => _cateringPay.Value;
        public static int CateringPenalty => _cateringPenalty.Value;
        public static int LunchRushBurstPerTruck => _lunchRushBurstPerTruck.Value;
        public static int CardRevealSeconds => _cardRevealSeconds.Value;
        public static string DevCards => _devCards.Value;

        // ---- cards set 2 (Cards/CustomerCards.cs, Cards/DayStartCards.cs): Double Dipper, Bad Neighbors, Reputation
        // Matters, Rough Start.
        private static readonly IntSetting _doubleDipperPercent = I("doubleDipperPercent");
        private static readonly IntSetting _badNeighborsLoss = I("badNeighborsLoss");
        private static readonly IntSetting _reputationMattersFloorPercent = I("reputationMattersFloorPercent");
        private static readonly IntSetting _roughStartPerDay = I("roughStartPerDay");

        public static float DoubleDipperChance => _doubleDipperPercent.Value / 100f;
        public static int BadNeighborsLoss => _badNeighborsLoss.Value;
        public static float ReputationMattersFloor => _reputationMattersFloorPercent.Value / 100f;
        public static int RoughStartPerDay => _roughStartPerDay.Value;
        // ---- end cards set 2

        // Playtest 2026-12-01 (3): no letters in the first setup; tests that need them there turn this on.
        private static readonly IntSetting _devFirstSetupLetters = I("devFirstSetupLetters");
        public static bool DevFirstSetupLetters => _devFirstSetupLetters.Value != 0;
        // ---- end v0.2.1-D

        // ---- v0.2.1 patience (Lines/RrPatience.cs, LineSystems.cs, LoneTruckDrain.cs). Playtest (6): a line customer
        // stepping up to the window starts its window bar at min(1, its remaining line patience + StepUpPatienceBonus).
        // Playtest (5): after closing, when exactly one truck still has waiting customers, its patience drains faster:
        // 1 + LoneTruckDrainRampPerSecond x seconds, capped at LoneTruckDrainMax.
        private static readonly IntSetting _stepUpPatienceBonusPercent = I("stepUpPatienceBonusPercent");
        private static readonly IntSetting _loneTruckDrainRampPercentPerSecond = I("loneTruckDrainRampPercentPerSecond");
        private static readonly IntSetting _loneTruckDrainMaxPercent = I("loneTruckDrainMaxPercent");

        public static float StepUpPatienceBonus => _stepUpPatienceBonusPercent.Value / 100f;
        public static float LoneTruckDrainRampPerSecond => _loneTruckDrainRampPercentPerSecond.Value / 100f;
        public static float LoneTruckDrainMax => Mathf.Max(1f, _loneTruckDrainMaxPercent.Value / 100f);
        // ---- end v0.2.1 patience

        // ---- v0.2.1 dev menu (Match/RrDevActions.cs): the dev menu's card picker writes devCards for the next match.
        public static void SetDevCards(string value) => _devCards.Set(value);
        // ---- end v0.2.1 dev menu
        // ---- v0.2.1 dev stats panel (Match/RrDevStats.cs): shown on the host in a match when 1 (the dev menu overrides it).
        private static readonly IntSetting _devStatsPanel = I("devStatsPanel");
        public static bool DevStatsPanel => _devStatsPanel.Value != 0;
        // ---- end v0.2.1 dev stats panel
        // ---- v0.2.1 persuasion (Lines/Persuasion.cs). A player holding a to-go main within PersuasionRange tiles of a
        // rival's line customer may win it over: per customer per second, PersuasionChanceFull at full line patience up to
        // PersuasionChanceEmpty at none. DevPersuasionChance (tests; < 0 off) replaces the chance.
        private static readonly IntSetting _persuasion = I("persuasion");
        private static readonly IntSetting _persuasionRangeTiles = I("persuasionRangeTiles");
        private static readonly IntSetting _persuasionChanceFullPermille = I("persuasionChanceFullPermille");
        private static readonly IntSetting _persuasionChanceEmptyPermille = I("persuasionChanceEmptyPermille");
        private static readonly IntSetting _devPersuasionChancePercent = I("devPersuasionChancePercent");

        public static bool Persuasion => _persuasion.Value != 0;
        public static float PersuasionRange => _persuasionRangeTiles.Value;
        public static float PersuasionChanceFull => _persuasionChanceFullPermille.Value / 1000f;
        public static float PersuasionChanceEmpty => _persuasionChanceEmptyPermille.Value / 1000f;
        public static float DevPersuasionChance => _devPersuasionChancePercent.Value < 0 ? -1f : _devPersuasionChancePercent.Value / 100f;
        // ---- end v0.2.1 persuasion

        // ---- v0.2.1 cards: 5 Finger Discount and I'll Eat Anything (Cards/FiveFingerDiscount.cs, Cards/EatAnything.cs).
        private static readonly IntSetting _fiveFingerChancePercent = I("fiveFingerChancePercent");
        private static readonly IntSetting _fiveFingerIntervalSeconds = I("fiveFingerIntervalSeconds");
        private static readonly IntSetting _thiefSpeedPercent = I("thiefSpeedPercent");
        private static readonly IntSetting _thiefArriveTimeoutSeconds = I("thiefArriveTimeoutSeconds");
        private static readonly IntSetting _devThiefChancePercent = I("devThiefChancePercent");
        private static readonly IntSetting _eatAnythingPaymentPercent = I("eatAnythingPaymentPercent");

        // The chance a thief comes at each roll: devThiefChancePercent (tests) when 0 or more, else fiveFingerChancePercent.
        public static float ThiefChance => (_devThiefChancePercent.Value >= 0 ? _devThiefChancePercent.Value : _fiveFingerChancePercent.Value) / 100f;
        public static float ThiefRollSeconds => _fiveFingerIntervalSeconds.Value;
        public static float ThiefSpeed => _thiefSpeedPercent.Value / 100f;
        public static float ThiefArriveTimeoutSeconds => _thiefArriveTimeoutSeconds.Value;
        public static float EatAnythingPayment => _eatAnythingPaymentPercent.Value / 100f;
        // ---- end 5 Finger Discount / I'll Eat Anything

        private static IntSetting I(string key) => All.Int("config." + key);
    }
}
