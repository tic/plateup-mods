using System.Collections.Generic;
using System.Linq;
using FoodTruckFrenzy.Economy;
using KitchenData;
using KitchenLib.Utils;

namespace FoodTruckFrenzy.Recipes
{
    // The recipes a truck can bring (Q-I, Q-K): vanilla base dishes (the main course a run is built on) rated
    // FtfConfig.MaxRecipeStars or fewer, whose starting kit fits the truck (StartingKits.Fits; roadmap: the truck does not
    // grow for a recipe). Modded dishes are excluded, and so are seasonal dishes. Side, starter and dessert cards don't
    // apply: FTF is main courses only.
    //
    // Base dishes whose only menu items are desserts (coffee, cakes, sundaes...) are a switch (FtfConfig
    // PoolIncludesDessertBases, off by default; an open user question). With them in, a truck with such a dish gets no
    // customers until ordering is taught dessert-phase mains (FtfLines.HasMenu needs a main menu item).
    public static class RecipePool
    {
        // Vanilla seasonal dishes by ID, from docs/VANILLA_INVENTORY.md: the Christmas dishes vanilla names in
        // AssetReference. Also seasonal: any dish whose kit needs an appliance restricted to a season (IsSeasonal).
        private static readonly HashSet<int> SeasonalDishes = new HashSet<int>
        {
            AssetReference.DishChristmasMeat,
            AssetReference.DishChristmasVeg,
        };

        public static List<Dish> Build() => Build(FtfConfig.PoolIncludesDessertBases);

        public static List<Dish> Build(bool includeDessertBases)
        {
            int maxStars = FtfConfig.MaxRecipeStars;
            return GameData.Main.Get<Dish>()
                .Where(d => IsEligible(d, maxStars, includeDessertBases))
                .OrderBy(d => d.Difficulty)
                .ThenBy(d => d.ID)
                .ToList();
        }

        public static bool IsEligible(Dish dish, int maxStars, bool includeDessertBases)
        {
            return dish != null
                && dish.Type == DishType.Base
                && dish.IsUnlockable
                && dish.Difficulty >= 1
                && dish.Difficulty <= maxStars
                && (includeDessertBases || HasMain(dish))
                && !IsSeasonal(dish)
                && GDOUtils.GetCustomGameDataObject(dish.ID) == null
                && StartingKits.Fits(dish);
        }

        // The dish puts a main course on the menu (a menu item of phase Main).
        public static bool HasMain(Dish dish) => dish.UnlocksMenuItems != null && dish.UnlocksMenuItems.Any(m => m.Phase == MenuPhase.Main);

        public static bool IsSeasonal(Dish dish)
        {
            if (dish.ID == AssetReference.AlwaysAvailableDish || SeasonalDishes.Contains(dish.ID))
            {
                return true;
            }
            foreach (KitItem k in StartingKits.For(dish))
            {
                if (GameData.Main.TryGet(k.Appliance, out Appliance a) && a.RestrictedToSeason != Season.Normal)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
