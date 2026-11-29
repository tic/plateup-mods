using ModCommon;
using UnityEngine;

namespace FoodTruckFrenzy
{
    // Every tunable FTF number. They are declared in settings.json (the "config" group, KitchenLib preferences for
    // "tic.foodtruckfrenzy.config", editable in that file or in the mod manager) and read here through handles, which
    // clamp to the declared limits. In game: the setup timer and final day in "Food Truck Frenzy Match"
    // (Lobby/MatchSettingsMenu.cs) and the dev menu's dev-match dishes.
    public static class FtfConfig
    {
        // Also holds the feature toggles (FTFFeatures.Set).
        public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "FTF");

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
        private static readonly IntSetting _blueprintsPerTruck = I("blueprintsPerTruck");
        private static readonly IntSetting _rerollStartCost = I("rerollStartCost");
        private static readonly IntSetting _devSetupSeconds = I("devSetupSeconds");
        private static readonly IntSetting _countdownSeconds = I("countdownSeconds");
        private static readonly IntSetting _dayBannerSeconds = I("dayBannerSeconds");
        private static readonly IntSetting _resultsSeconds = I("resultsSeconds");
        private static readonly IntSetting _suddenDeathStepSeconds = I("suddenDeathStepSeconds");
        private static readonly IntSetting _suddenDeathPatienceStepPercent = I("suddenDeathPatienceStepPercent");
        private static readonly IntSetting _suddenDeathMinPatiencePercent = I("suddenDeathMinPatiencePercent");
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
        private static readonly IntSetting _customerTintPercent = I("customerTintPercent");

        // The match settings the host picks in the "Food Truck Frenzy Match" menu (Lobby/MatchSettingsMenu.cs).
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

        // Economy (src/Economy/). Blueprint letters each truck gets each night (roadmap: 3), and the first reroll's cost
        // (vanilla CreateRerollCostTracker: 10; DifficultyHelpers.IncreasedRerollCost adds 10 per reroll).
        public static int BlueprintsPerTruck => _blueprintsPerTruck.Value;
        public static int RerollStartCost => _rerollStartCost.Value;

        // Match flow (Match/MatchFlow.cs). Host settings, snapshotted into the match when it starts (FtfMatchStart.Prepare):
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
        // Sudden death: every StepSeconds of service, patience shrinks by StepPercent of its full length, down to MinPercent.
        public static int SuddenDeathStepSeconds => _suddenDeathStepSeconds.Value;
        public static float SuddenDeathPatienceStep => _suddenDeathPatienceStepPercent.Value / 100f;
        public static float SuddenDeathMinPatience => _suddenDeathMinPatiencePercent.Value / 100f;
        // A truck whose whole crew left is eliminated after this many seconds unless one of them comes back; it is inert
        // (no customers) meanwhile. 0 = at once.
        public static int CrewLeftGraceSeconds => _crewLeftGraceSeconds.Value;
        // A reputation popup's time on screen, rise and fade (user decision 2026-11-26: about a second), tenths of a second.
        public static float RepPopupSeconds => _repPopupTenths.Value / 10f;

        // Patience (Lines/FtfPatience.cs). PROVISIONAL, to tune in playtests; the reasoning is in docs/GAME_INTERNALS.md
        // "Lines and patience". Window: how long the customer at the hatch waits for its food. Line: how long the line
        // waits between two advances before its longest-waiting customer gives up. Both get +RecipeStarPatienceBonus per
        // recipe star above 1 (roadmap: 15%).
        public static int WindowPatienceSeconds => _windowPatienceSeconds.Value;
        public static int LinePatienceSeconds => _linePatienceSeconds.Value;
        public static float RecipeStarPatienceBonus => _recipeStarPatienceBonusPercent.Value / 100f;

        // Customer volume (Lines/ArrivalRules.cs). PROVISIONAL: customers per truck per 100 s of service on day 1, and
        // how much that rate grows each day, as a percentage of the day-1 rate (vanilla grows 25%; see GAME_INTERNALS.md).
        public static float BaseCustomersPerTruck => _baseCustomersPerTruck.Value;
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
        public static float CustomerTintStrength => _customerTintPercent.Value / 100f;

        public static int DevDish(int truck) => truck >= 0 && truck < DevDishSlots ? _devDishes[truck].Value : 0;

        public static void SetDevDish(int truck, int dish)
        {
            if (truck >= 0 && truck < DevDishSlots)
            {
                _devDishes[truck].Set(dish);
            }
        }

        private static IntSetting I(string key) => All.Int("config." + key);
    }
}
