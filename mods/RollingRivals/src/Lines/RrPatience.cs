using System.Collections.Generic;
using RollingRivals.Match;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lines
{
    // How long a truck's two patience bars last, in real seconds: the config base (RrConfig.WindowPatienceSeconds,
    // LinePatienceSeconds) x the recipe bonus (+RecipeStarPatienceBonus per star of the truck's dish above 1) x the
    // patience scale (SRrPatienceScale, 1 unless milestone E's sudden death shrinks it). Read every frame by
    // ApplyWindowPatience and TickLineBars, so a change of scale applies to customers already waiting.
    public static class RrPatience
    {
        private static readonly Dictionary<int, int> StarsByDish = new Dictionary<int, int>();
        private static World _world;
        private static EntityQuery _scale;

        // v0.2.1 (playtest 5): both bars are also divided by LoneTruckDrain's factor (1 except for a lone truck after
        // closing), so its customers' patience drains faster; a change of length keeps the bar's fraction.
        public static float WindowSeconds(EntityManager em, Entity truck) =>
            RrConfig.WindowPatienceSeconds * RecipeBonus(Dish(em, truck)) * Scale(em) * Cards.RrCardEffects.PatienceFactor
            / LoneTruckDrain.Factor(Index(em, truck));

        // v0.2.1-D: both bars also x the cards' patience factor (Short Fuse, Easygoing Crowd, Skeleton Crew).
        public static float LineSeconds(EntityManager em, Entity truck) =>
            RrConfig.LinePatienceSeconds * RecipeBonus(Dish(em, truck)) * Scale(em) * Cards.RrCardEffects.PatienceFactor
            / LoneTruckDrain.Factor(Index(em, truck));

        // 1 + 15% per star above 1: a 2-star dish 1.15, a 3-star dish 1.30. A truck without a dish (0) gets 1.
        public static float RecipeBonus(int dish) => 1f + (RrConfig.RecipeStarPatienceBonus * Mathf.Max(0, Stars(dish) - 1));

        // The sudden-death hook: SRrPatienceScale.Multiplier, or 1 if the singleton is absent. Never below 0.05, so a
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
                _scale = em.CreateEntityQuery(ComponentType.ReadOnly<SRrPatienceScale>());
            }
            return _scale.CalculateEntityCount() == 1 ? Mathf.Max(0.05f, _scale.GetSingleton<SRrPatienceScale>().Multiplier) : 1f;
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

        private static int Index(EntityManager em, Entity truck) =>
            truck != Entity.Null && em.HasComponent<CRrTruck>(truck) ? em.GetComponentData<CRrTruck>(truck).Index : -1;

        private static int Dish(EntityManager em, Entity truck) =>
            truck != Entity.Null && em.HasComponent<CRrTruck>(truck) ? em.GetComponentData<CRrTruck>(truck).Dish : 0;
    }
}
