using KitchenLib.Preferences;
using UnityEngine;

namespace FoodTruckFrenzy
{
    // Every tunable FTF number. Stored through a KitchenLib PreferenceManager of its own, so the values live in
    // KitchenLib's preference file for "gmf.foodtruckfrenzy.config" and can be edited there (the roadmap's
    // "config file"). There is no in-game UI for them yet.
    public static class FtfConfig
    {
        private const string ConfigId = Mod.MOD_GUID + ".config";

        private static PreferenceManager _prefs;

        public static int TruckCount => Clamp(Get("truckCount", 2), 2, 4);
        public static int StartingReputation => Mathf.Max(1, Get("startingReputation", 100));
        public static int MaxReputation => Mathf.Max(StartingReputation, Get("maxReputation", 100));
        public static int ReputationPerServe => Get("reputationPerServe", 1);
        public static int FirstWalkAwayPenalty => Get("firstWalkAwayPenalty", 10);
        public static int SecondWalkAwayPenalty => Get("secondWalkAwayPenalty", 5);
        public static int MaxRecipeStars => Get("maxRecipeStars", 3);
        public static int SetupSeconds => Get("setupSeconds", 120);

        // How far the HQ parking lot reaches out from the HQ's -x wall, in tiles (host only; clients read the lot
        // from the floor plan). Roughly the width of the HQ garage/workshop block.
        public static int ParkingLotDepth => Clamp(Get("parkingLotDepth", 9), 3, 16);

        public static void Load()
        {
            _prefs = new PreferenceManager(ConfigId);
            Register("truckCount", 2);
            Register("startingReputation", 100);
            Register("maxReputation", 100);
            Register("reputationPerServe", 1);
            Register("firstWalkAwayPenalty", 10);
            Register("secondWalkAwayPenalty", 5);
            Register("maxRecipeStars", 3);
            Register("setupSeconds", 120);
            Register("parkingLotDepth", 9);
            _prefs.Load();
            _prefs.Save();
        }

        private static void Register(string key, int value) => _prefs.RegisterPreference(new PreferenceInt(key, value));

        private static int Get(string key, int fallback) => _prefs?.GetPreference<PreferenceInt>(key)?.Value ?? fallback;

        private static int Clamp(int value, int min, int max) => Mathf.Clamp(value, min, max);
    }
}
