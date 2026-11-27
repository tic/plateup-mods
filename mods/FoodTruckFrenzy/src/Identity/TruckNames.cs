using System.Collections.Generic;
using KitchenData;

namespace FoodTruckFrenzy.Identity
{
    // Each truck's starting name (roadmap "Truck identity"): a pun on its recipe and on being a truck, picked at random
    // from its dish's list, never the same as another truck's. Lists by vanilla dish ID (docs/VANILLA_INVENTORY.md),
    // drafted for the user's approval. At most HudWire.MaxNameLength (24) characters, vanilla's rename limit
    // (NameplateView: TextInputView.RequestTextInput(..., 24, ...)). A dish without a list (dessert bases, modded dishes)
    // falls back to its vanilla restaurant names (Dish.StartingNameSet), then "<Dish> Truck".
    public static class TruckNames
    {
        public const int MaxLength = 24;

        private static readonly Dictionary<int, string[]> ByDish = new Dictionary<int, string[]>
        {
            [-1778969928] = new[] { "Patty Wagon", "Bun Voyage", "The Grillmobile", "Rolling Patties", "Meat Me Halfway", "The Meat Wagon", "Burger Me Timbers" },
            [-959076098] = new[] { "Steak Out", "Sirloin Cruiser", "Rare Wheels", "Well Driven", "T-Bone Truck", "Medium Rarely Parked" },
            [-133939790] = new[] { "Highway Pie", "Pie on the Fly", "Crust Mobile", "Sweetie Pie Wagon", "Easy as Pie Express" },
            [-2075899] = new[] { "Eggs-press Delivery", "Brunch on Wheels", "Rise and Drive", "Sunny Side Road", "Bacon Tracks", "Toast Coast" },
            [506626805] = new[] { "Taco Bout Wheels", "Nacho Average Truck", "Guac and Roll", "Shell Yeah", "Wheel Tacos" },
            [550743424] = new[] { "Pizza the Action", "Slice Slice Baby", "Crust Rider", "Fast and Cheesy", "Slice Cruise", "Doughn the Road" },
            [1356267749] = new[] { "Lettuce Roll", "Kale on Wheels", "Toss and Go", "Green Machine", "Dressed to Drive", "Lettuce Turnip the Beet" },
            [1626323920] = new[] { "Weenie Wagon", "Relish the Road", "Hot Diggity Drive", "Bark and Ride", "Top Dog Truck", "Frankly Mobile" },
            [1743900205] = new[] { "Cod on Wheels", "Reel Wheels", "Hook Line and Diesel", "Fintastic Voyage", "The Sole Truck", "Codzilla" },
            [544487102] = new[] { "Fajitas and Furious", "Sizzle Wheels", "Sizzle Shuttle", "Pepper Express", "Tortilla Trail" },
            // Dessert bases (only with poolIncludesDessertBases).
            [16318784] = new[] { "Bean There", "Grounds Patrol", "Espresso Express", "Latte Liner", "Daily Grind Rig" },
            [934171642] = new[] { "Sundae Driver", "Scoop There It Is", "Cone Ranger", "Rocky Road Trip", "Brain Freeze Truck" },
        };

        public static IReadOnlyList<string> For(int dish) => ByDish.TryGetValue(dish, out string[] names) ? names : Fallback(dish);

        public static bool IsListed(int dish, string name) => ByDish.TryGetValue(dish, out string[] names) && System.Array.IndexOf(names, name) >= 0;

        // One name per truck, in truck order; no two alike (case ignored).
        public static string[] Pick(IList<int> dishes, System.Random random)
        {
            var names = new string[dishes.Count];
            var taken = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dishes.Count; i++)
            {
                var free = new List<string>();
                foreach (string n in For(dishes[i]))
                {
                    if (!taken.Contains(n))
                    {
                        free.Add(n);
                    }
                }
                string name = free.Count > 0 ? free[random.Next(free.Count)] : $"Truck {i + 1}";
                taken.Add(name);
                names[i] = name;
            }
            return names;
        }

        private static IReadOnlyList<string> Fallback(int dish)
        {
            var list = new List<string>();
            if (GameData.Main.TryGet(dish, out Dish d))
            {
                if (d.StartingNameSet != null)
                {
                    foreach (string n in d.StartingNameSet)
                    {
                        if (!string.IsNullOrWhiteSpace(n) && n.Length <= MaxLength)
                        {
                            list.Add(n);
                        }
                    }
                }
                string plain = $"{d.Name} Truck";
                if (list.Count == 0 && plain.Length <= MaxLength)
                {
                    list.Add(plain);
                }
            }
            return list;
        }
    }
}
