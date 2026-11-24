using System.Collections.Generic;
using System.Linq;
using KitchenData;
using KitchenLib.Utils;

namespace FoodTruckFrenzy.Recipes
{
    // The recipes a truck can bring (Q-I, Q-K): vanilla base dishes (the main course a run is built on) rated
    // FtfConfig.MaxRecipeStars or fewer. Modded dishes are excluded, and so is the rotating seasonal dish. Side,
    // starter and dessert cards don't apply: FTF is main courses only.
    public static class RecipePool
    {
        // Vanilla seasonal dishes, by ID. To be filled from the GameData dump (M0); AssetReference.AlwaysAvailableDish
        // covers the one currently in rotation.
        private static readonly HashSet<int> SeasonalDishes = new HashSet<int>();

        public static List<Dish> Build()
        {
            int maxStars = FtfConfig.MaxRecipeStars;
            return GameData.Main.Get<Dish>()
                .Where(d => IsEligible(d, maxStars))
                .OrderBy(d => d.Difficulty)
                .ThenBy(d => d.ID)
                .ToList();
        }

        public static bool IsEligible(Dish dish, int maxStars)
        {
            return dish != null
                && dish.Type == DishType.Base
                && dish.IsUnlockable
                && dish.Difficulty >= 1
                && dish.Difficulty <= maxStars
                && dish.ID != AssetReference.AlwaysAvailableDish
                && !SeasonalDishes.Contains(dish.ID)
                && GDOUtils.GetCustomGameDataObject(dish.ID) == null;
        }
    }
}
