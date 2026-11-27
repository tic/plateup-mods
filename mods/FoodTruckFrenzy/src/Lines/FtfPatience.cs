using System.Collections.Generic;
using FoodTruckFrenzy.Match;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lines
{
    // How long a truck's two patience bars last, in real seconds: the config base (FtfConfig.WindowPatienceSeconds,
    // LinePatienceSeconds) x the recipe bonus (+RecipeStarPatienceBonus per star of the truck's dish above 1) x the
    // patience scale (SFtfPatienceScale, 1 unless milestone E's sudden death shrinks it). Read every frame by
    // ApplyWindowPatience and TickLineBars, so a change of scale applies to customers already waiting.
    public static class FtfPatience
    {
        private static readonly Dictionary<int, int> StarsByDish = new Dictionary<int, int>();
        private static World _world;
        private static EntityQuery _scale;

        public static float WindowSeconds(EntityManager em, Entity truck) =>
            FtfConfig.WindowPatienceSeconds * RecipeBonus(Dish(em, truck)) * Scale(em);

        public static float LineSeconds(EntityManager em, Entity truck) =>
            FtfConfig.LinePatienceSeconds * RecipeBonus(Dish(em, truck)) * Scale(em);

        // 1 + 15% per star above 1: a 2-star dish 1.15, a 3-star dish 1.30. A truck without a dish (0) gets 1.
        public static float RecipeBonus(int dish) => 1f + (FtfConfig.RecipeStarPatienceBonus * Mathf.Max(0, Stars(dish) - 1));

        // The sudden-death hook: SFtfPatienceScale.Multiplier, or 1 if the singleton is absent. Never below 0.05, so a
        // bar can't last zero seconds.
        public static float Scale(EntityManager em)
        {
            if (em.World == null || !em.World.IsCreated)
            {
                return 1f;
            }
            if (_world != em.World)
            {
                _world = em.World;
                _scale = em.CreateEntityQuery(ComponentType.ReadOnly<SFtfPatienceScale>());
            }
            return _scale.CalculateEntityCount() == 1 ? Mathf.Max(0.05f, _scale.GetSingleton<SFtfPatienceScale>().Multiplier) : 1f;
        }

        // The dish's difficulty (Dish.Difficulty, as RecipePool uses), 0 if unknown.
        public static int Stars(int dish)
        {
            if (dish == 0)
            {
                return 0;
            }
            if (!StarsByDish.TryGetValue(dish, out int stars))
            {
                stars = GameData.Main.TryGet(dish, out Dish d) ? d.Difficulty : 0;
                StarsByDish[dish] = stars;
            }
            return stars;
        }

        private static int Dish(EntityManager em, Entity truck) =>
            truck != Entity.Null && em.HasComponent<CFtfTruck>(truck) ? em.GetComponentData<CFtfTruck>(truck).Dish : 0;
    }
}
