using UnityEngine;

namespace RollingRivals.Lines
{
    // How many customers arrive and when (roadmap "Customers, lines and patience", "Volume"). The single place that
    // decides it; CustomerArrivals spends it. Customers per day = BaseCustomersPerTruck per 100 s of service x trucks
    // taking customers (running, with their dish on the menu) x (1 + DailyCustomerIncrease x (day - 1)), spread evenly
    // over the service day, so a longer vanilla day (STime.DayLength = ProgressionHelpers.GetDayLength(day - 1): 100 s
    // on days 1 to 3, 125 s on days 4 to 6) brings proportionally more. Vanilla's player-count curve
    // (DifficultyHelpers.CustomerPlayersRateModifier), courses and card modifiers are not used. The defaults and the
    // arithmetic behind them are in docs/GAME_INTERNALS.md, "Lines and patience". Sudden death has its own rate
    // (v0.2: SuddenDeathPerSecond).
    public static class ArrivalRules
    {
        // Customers per second of service for the whole lot. v0.2: x CustomerVolume (115%, playtest 1: "scale difficulty
        // 10-20% faster across the board"), which scales the base and the daily increase alike. v0.2.1-D: x the cards'
        // customer factor (Rush Hour, Slow Day).
        public static float PerSecond(int day, int trucks) =>
            RrConfig.BaseCustomersPerTruck / 100f * RrConfig.CustomerVolume * Mathf.Max(0, trucks) * DayFactor(day)
            * Cards.RrCardEffects.CustomerFactor;

        // v0.2 sudden death (user decision 2026-11-30): one customer per running truck every SuddenDeathInterval seconds.
        public static float SuddenDeathPerSecond(float elapsed, int finalDay, int trucks) =>
            Mathf.Max(0, trucks) / SuddenDeathInterval(elapsed, finalDay);

        // The seconds between two customers for one truck: from the final day's interval at the start, linearly down to
        // SuddenDeathMidInterval (5 s) at SuddenDeathRampSeconds (5 min), then linearly down to SuddenDeathEndInterval (1 s)
        // at twice that (10 min), and there until one truck is left. If the final day was already faster than 5 s, the
        // first stage holds that rate instead of slowing down.
        public static float SuddenDeathInterval(float elapsed, int finalDay)
        {
            float start = 1f / Mathf.Max(0.0001f, PerSecond(finalDay, 1));
            float mid = Mathf.Min(start, RrConfig.SuddenDeathMidInterval);
            float end = Mathf.Min(mid, RrConfig.SuddenDeathEndInterval);
            float ramp = Mathf.Max(1f, RrConfig.SuddenDeathRampSeconds);
            return elapsed < ramp ? Mathf.Lerp(start, mid, elapsed / ramp) : Mathf.Lerp(mid, end, (elapsed - ramp) / ramp);
        }

        // What a whole day brings, for logs and the dev menu.
        public static float PerDay(int day, int trucks, float dayLength) => PerSecond(day, trucks) * dayLength;

        // 1 on day 1, +DailyCustomerIncrease (0.4) each day after.
        public static float DayFactor(int day) => 1f + (RrConfig.DailyCustomerIncrease * Mathf.Max(0, day - 1));
    }
}
