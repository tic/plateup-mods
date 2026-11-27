using System.Diagnostics;

namespace ChefsEyeView.Testing
{
    // Cheap timing and "what ran this frame" flags for CEVSmooth. Inert (one bool test) unless a recording is running.
    public static class CEVPerf
    {
        public const int ScanPlayers = 1 << 0;
        public const int DevUiScan = 1 << 1;
        public const int BodyRefresh = 1 << 2;
        public const int ViewCacheRefresh = 1 << 3;
        public const int HudScan = 1 << 4;
        public const int IconRender = 1 << 5;
        public const int StateLog = 1 << 6;

        public static bool Enabled;

        // Per-frame totals, reset by CEVSmooth after each sample.
        public static long TickTicks;
        public static long RenderTicks;
        public static long GuiTicks;
        public static int Flags;

        public static long Now() => Enabled ? Stopwatch.GetTimestamp() : 0;

        public static void AddTick(long start)
        {
            if (Enabled)
            {
                TickTicks += Stopwatch.GetTimestamp() - start;
            }
        }

        public static void AddRender(long start)
        {
            if (Enabled)
            {
                RenderTicks += Stopwatch.GetTimestamp() - start;
            }
        }

        public static void AddGui(long start)
        {
            if (Enabled)
            {
                GuiTicks += Stopwatch.GetTimestamp() - start;
            }
        }

        public static void Mark(int flag)
        {
            if (Enabled)
            {
                Flags |= flag;
            }
        }

        public static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    }
}
