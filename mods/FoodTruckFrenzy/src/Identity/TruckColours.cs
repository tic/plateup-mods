using UnityEngine;

namespace FoodTruckFrenzy.Identity
{
    // A truck's stripe colour is a hue index 0..19 into vanilla's player palette (Kitchen.Modules.ColourGrid.BuildColours:
    // Color.HSVToRGB(0.05 i, 0.75, 0.75)); the bedroom colour selector (KC ChangeColour) steps the same hue by 0.05. The
    // index is what the host stores (CFtfParkedTruck, CFtfTruckLook) and what the HUD and lobby payloads carry.
    public static class TruckColours
    {
        public const int Count = 20;

        // Colour names for the status sign and the logs, one per hue step of 18 degrees.
        private static readonly string[] Names =
        {
            "Red", "Vermilion", "Orange", "Yellow", "Lime", "Chartreuse", "Leaf", "Green", "Emerald", "Jade",
            "Teal", "Cyan", "Blue", "Cobalt", "Indigo", "Violet", "Purple", "Magenta", "Pink", "Rose",
        };

        public static int Clamp(int hue) => ((hue % Count) + Count) % Count;

        public static Color Of(int hue) => Color.HSVToRGB(0.05f * Clamp(hue), 0.75f, 0.75f);

        public static string Name(int hue) => Names[Clamp(hue)];

        // The next hue from current in direction step (+1 or -1) that is at least two steps from every hue in taken (the
        // other parked trucks' colours): neighbouring 0.05 hues look alike. Returns current if no hue is free.
        public static int Next(int current, int step, int[] taken, int self)
        {
            int hue = Clamp(current);
            for (int i = 0; i < Count; i++)
            {
                hue = Clamp(hue + step);
                if (IsFree(hue, taken, self))
                {
                    return hue;
                }
            }
            return Clamp(current);
        }

        public static bool IsFree(int hue, int[] taken, int self)
        {
            for (int i = 0; i < taken.Length; i++)
            {
                if (i == self)
                {
                    continue;
                }
                int d = Mathf.Abs(Clamp(hue) - Clamp(taken[i]));
                if (Mathf.Min(d, Count - d) < 2)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
