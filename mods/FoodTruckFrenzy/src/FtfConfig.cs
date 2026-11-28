using KitchenLib.Preferences;
using UnityEngine;

namespace FoodTruckFrenzy
{
    // Every tunable FTF number. Stored through a KitchenLib PreferenceManager of its own, so the values live in
    // KitchenLib's preference file for "tic.foodtruckfrenzy.config" and can be edited there (the roadmap's
    // "config file"). In game: the setup timer and final day in "Food Truck Frenzy Match" (Lobby/MatchSettingsMenu.cs) and the dev menu's dev-match dishes.
    public static class FtfConfig
    {
        private const string ConfigId = Mod.MOD_GUID + ".config";

        private static PreferenceManager _prefs;

        public static int TruckCount => Clamp(Get("truckCount", 2), 2, 4);
        public static int StartingReputation => Mathf.Max(1, Get("startingReputation", 100));
        public static int MaxReputation => Mathf.Max(StartingReputation, Get("maxReputation", 100));
        public static int ReputationPerServe => Get("reputationPerServe", 1);
        // Roadmap "Reputation and elimination": losing a customer -10, losing one who transferred in from another truck -5.
        public static int CustomerLostPenalty => Mathf.Max(0, Get("customerLostPenalty", 10));
        public static int TransferredCustomerLostPenalty => Mathf.Max(0, Get("transferredCustomerLostPenalty", 5));
        // Chance a lost customer joins another running truck's line instead of leaving the lot (roadmap: 35%, allowed
        // range 25 to 50).
        // devTransferChancePercent (tests only, -1 = off) replaces it, unclamped 0..100, so a test can force transfers.
        public static float TransferChance => Get("devTransferChancePercent", -1) >= 0
            ? Clamp(Get("devTransferChancePercent", -1), 0, 100) / 100f
            : Clamp(Get("transferChancePercent", 35), 25, 50) / 100f;
        public static int MaxRecipeStars => Get("maxRecipeStars", 3);
        // Recipe pool (Recipes/RecipePool.cs): also offer base dishes whose only menu items are desserts (coffee, cakes,
        // sundaes). Open user question; 0 = no.
        public static bool PoolIncludesDessertBases => Get("poolIncludesDessertBases", 0) != 0;

        // Economy (src/Economy/). Blueprint letters each truck gets each night (roadmap: 3), and the first reroll's cost
        // (vanilla CreateRerollCostTracker: 10; DifficultyHelpers.IncreasedRerollCost adds 10 per reroll).
        public static int BlueprintsPerTruck => Clamp(Get("blueprintsPerTruck", 3), 0, 6);
        public static int RerollStartCost => Mathf.Max(0, Get("rerollStartCost", 10));

        // Match flow (Match/MatchFlow.cs). Host settings, snapshotted into the match when it starts (FtfMatchStart.Prepare):
        // the setup timer (1, 2, 3 or 5 minutes; anything else counts as 2) and the final day.
        // devSetupSeconds (tests only, -1 = off) replaces the setup timer, in seconds.
        public static int SetupSeconds
        {
            get
            {
                int dev = Get("devSetupSeconds", -1);
                if (dev >= 0)
                {
                    return Mathf.Max(1, dev);
                }
                int minutes = Get("setupMinutes", 2);
                return (minutes == 1 || minutes == 2 || minutes == 3 || minutes == 5 ? minutes : 2) * 60;
            }
        }

        public static int FinalDay => Clamp(Get("finalDay", 6), 1, 15);
        public static int CountdownSeconds => Clamp(Get("countdownSeconds", 3), 1, 10);
        // The night banner with each truck's day, before the setup timer starts.
        public static int DayBannerSeconds => Clamp(Get("dayBannerSeconds", 5), 1, 30);
        // The results screen, then everyone goes back to HQ.
        public static int ResultsSeconds => Clamp(Get("resultsSeconds", 15), 3, 120);
        // Sudden death: every StepSeconds of service, patience shrinks by StepPercent of its full length, down to MinPercent.
        public static int SuddenDeathStepSeconds => Mathf.Max(1, Get("suddenDeathStepSeconds", 30));
        public static float SuddenDeathPatienceStep => Clamp(Get("suddenDeathPatienceStepPercent", 10), 0, 100) / 100f;
        public static float SuddenDeathMinPatience => Clamp(Get("suddenDeathMinPatiencePercent", 20), 5, 100) / 100f;
        // A truck whose whole crew left is eliminated after this many seconds unless one of them comes back; it is inert
        // (no customers) meanwhile. 0 = at once.
        public static int CrewLeftGraceSeconds => Mathf.Max(0, Get("crewLeftGraceSeconds", 30));
        // A reputation popup's time on screen, rise and fade (user decision 2026-11-26: about a second), tenths of a second.
        public static float RepPopupSeconds => Mathf.Clamp(Get("repPopupTenths", 10), 3, 50) / 10f;


        // Patience (Lines/FtfPatience.cs). PROVISIONAL, to tune in playtests; the reasoning is in docs/GAME_INTERNALS.md
        // "Lines and patience". Window: how long the customer at the hatch waits for its food. Line: how long the line
        // waits between two advances before its longest-waiting customer gives up. Both get +RecipeStarPatienceBonus per
        // recipe star above 1 (roadmap: 15%).
        public static int WindowPatienceSeconds => Mathf.Max(5, Get("windowPatienceSeconds", 60));
        public static int LinePatienceSeconds => Mathf.Max(5, Get("linePatienceSeconds", 75));
        public static float RecipeStarPatienceBonus => Mathf.Max(0, Get("recipeStarPatienceBonusPercent", 15)) / 100f;

        // Customer volume (Lines/ArrivalRules.cs). PROVISIONAL: customers per truck per 100 s of service on day 1, and
        // how much that rate grows each day, as a percentage of the day-1 rate (vanilla grows 25%; see GAME_INTERNALS.md).
        public static float BaseCustomersPerTruck => Mathf.Max(0, Get("baseCustomersPerTruck", 5));
        public static float DailyCustomerIncrease => Mathf.Max(0, Get("dailyCustomerIncreasePercent", 40)) / 100f;
        // How strongly an arriving customer prefers short lines: weight / (1 + line length) ^ exponent. 100 = 1.0.
        public static float LineLengthWeightExponent => Mathf.Max(0, Get("lineLengthWeightExponentPercent", 100)) / 100f;

        // Watchdogs (Hatch/HatchSystems.cs, Lines/LineSystems.cs): a customer still walking to its window or line place
        // after this many seconds is put there; a leaving customer still on the lot after this many seconds is put at
        // vanilla's leave point.
        public static int WindowArriveTimeoutSeconds => Mathf.Max(5, Get("windowArriveTimeoutSeconds", 30));
        public static int LeaveTimeoutSeconds => Mathf.Max(5, Get("leaveTimeoutSeconds", 30));

        // How far the HQ parking lot reaches out from the HQ's -x wall, in tiles (host only; clients read the lot
        // from the floor plan). The lobby needs 12 (Lobby.LobbyLayout.Depth); AddParkingLot raises anything smaller.
        public static int ParkingLotDepth => Clamp(Get("parkingLotDepth", 12), 3, 16);

        // Customers wear the colour of the truck they were first assigned to (Customers/CustomerTint.cs; user decision
        // 2026-11-26). The switch is the host's (it decides whether the colour is sent); the strength is read by each machine
        // when it draws: 0 = the customer's own vanilla colour, 100 = the pure truck colour.
        public static bool CustomerTint => Get("customerTint", 1) != 0;
        public static float CustomerTintStrength => Clamp(Get("customerTintPercent", 85), 0, 100) / 100f;

        // The match settings the host picks in the "Food Truck Frenzy Match" menu (Lobby/MatchSettingsMenu.cs).
        public static int SetupMinutes => Get("setupMinutes", 2);

        public static void SetSetupMinutes(int minutes) => Set("setupMinutes", minutes);

        public static void SetFinalDay(int day) => Set("finalDay", day);

        // Dev matches only: the dish (Dish ID) each truck brings, 0 = the dish the run was started with. Set from the dev
        // menu in HQ before starting the run; the lobby (milestone G) replaces this.
        public const int DevDishSlots = 4;

        public static int DevDish(int truck) => truck >= 0 && truck < DevDishSlots ? Get(DevDishKey(truck), 0) : 0;

        public static void SetDevDish(int truck, int dish) => Set(DevDishKey(truck), dish);

        private static void Set(string key, int value)
        {
            PreferenceInt pref = _prefs?.GetPreference<PreferenceInt>(key);
            if (pref == null)
            {
                return;
            }
            pref.Set(value);
            _prefs.Save();
        }

        public static void Load()
        {
            _prefs = new PreferenceManager(ConfigId);
            Register("truckCount", 2);
            Register("startingReputation", 100);
            Register("maxReputation", 100);
            Register("reputationPerServe", 1);
            Register("customerLostPenalty", 10);
            Register("transferredCustomerLostPenalty", 5);
            Register("transferChancePercent", 35);
            Register("devTransferChancePercent", -1);
            Register("maxRecipeStars", 3);
            Register("poolIncludesDessertBases", 0);
            Register("blueprintsPerTruck", 3);
            Register("rerollStartCost", 10);
            Register("setupMinutes", 2);
            Register("devSetupSeconds", -1);
            Register("finalDay", 6);
            Register("countdownSeconds", 3);
            Register("dayBannerSeconds", 5);
            Register("resultsSeconds", 15);
            Register("suddenDeathStepSeconds", 30);
            Register("suddenDeathPatienceStepPercent", 10);
            Register("suddenDeathMinPatiencePercent", 20);
            Register("crewLeftGraceSeconds", 30);
            Register("repPopupTenths", 10);
            Register("windowPatienceSeconds", 60);
            Register("linePatienceSeconds", 75);
            Register("recipeStarPatienceBonusPercent", 15);
            Register("baseCustomersPerTruck", 5);
            Register("dailyCustomerIncreasePercent", 40);
            Register("lineLengthWeightExponentPercent", 100);
            Register("windowArriveTimeoutSeconds", 30);
            Register("leaveTimeoutSeconds", 30);
            Register("parkingLotDepth", 12);
            Register("customerTint", 1);
            Register("customerTintPercent", 85);
            for (int i = 0; i < DevDishSlots; i++)
            {
                Register(DevDishKey(i), 0);
            }
            _prefs.Load();
            _prefs.Save();
        }

        private static string DevDishKey(int truck) => "devDishTruck" + truck;

        private static void Register(string key, int value) => _prefs.RegisterPreference(new PreferenceInt(key, value));

        private static int Get(string key, int fallback) => _prefs?.GetPreference<PreferenceInt>(key)?.Value ?? fallback;

        private static int Clamp(int value, int min, int max) => Mathf.Clamp(value, min, max);
    }
}
