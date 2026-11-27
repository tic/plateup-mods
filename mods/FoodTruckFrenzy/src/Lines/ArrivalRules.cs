using UnityEngine;

namespace FoodTruckFrenzy.Lines
{
    // How many customers arrive and when (roadmap "Customers, lines and patience", "Volume"). The single place that
    // decides it; CustomerArrivals spends it. Customers per day = BaseCustomersPerTruck per 100 s of service x trucks
    // taking customers (running, with their dish on the menu) x (1 + DailyCustomerIncrease x (day - 1)), spread evenly
    // over the service day, so a longer vanilla day (STime.DayLength = ProgressionHelpers.GetDayLength(day - 1): 100 s
    // on days 1 to 3, 125 s on days 4 to 6) brings proportionally more. Vanilla's player-count curve
    // (DifficultyHelpers.CustomerPlayersRateModifier), courses and card modifiers are not used. The defaults and the
    // arithmetic behind them are in docs/GAME_INTERNALS.md, "Lines and patience". Milestone E's sudden death ("unlimited
    // customers") changes the rate here.
    public static class ArrivalRules
    {
        // Customers per second of service for the whole lot.
        public static float PerSecond(int day, int trucks) =>
            FtfConfig.BaseCustomersPerTruck / 100f * Mathf.Max(0, trucks) * DayFactor(day);

        // What a whole day brings, for logs and the dev menu.
        public static float PerDay(int day, int trucks, float dayLength) => PerSecond(day, trucks) * dayLength;

        // 1 on day 1, +DailyCustomerIncrease (0.4) each day after.
        public static float DayFactor(int day) => 1f + (FtfConfig.DailyCustomerIncrease * Mathf.Max(0, day - 1));
    }
}
