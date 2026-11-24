using System.Collections.Generic;
using FoodTruckFrenzy.Recipes;
using KitchenData;
using KitchenLib.DevUI;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // Tab in KitchenLib's DevUI (Ctrl+Shift+T) to check the reputation rules and the recipe pool before the trucks,
    // queues and serving hatch exist. Host only, during an FTF match.
    public class FtfDevMenu : BaseUI
    {
        private string _status = "";
        private string _recipes = "";

        public FtfDevMenu()
        {
            ButtonName = "Food Truck Frenzy";
        }

        public override void Setup()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            GUILayout.Label("Host only, during a run with 'Next run is an FTF match (dev)' on.");
            if (GUILayout.Button("Refresh truck status"))
            {
                _status = Describe(em);
            }
            for (int i = 0; i < FtfConfig.TruckCount; i++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Truck {i}");
                if (GUILayout.Button("Served (+)"))
                {
                    Fire(em, new CFtfServedEvent { Truck = i });
                }
                if (GUILayout.Button("1st walk-away"))
                {
                    Fire(em, new CFtfWalkAwayEvent { Customer = Entity.Null, Truck = i, PriorWalkAways = 0 });
                }
                if (GUILayout.Button("2nd walk-away"))
                {
                    Fire(em, new CFtfWalkAwayEvent { Customer = Entity.Null, Truck = i, PriorWalkAways = 1 });
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Label(_status);
            if (GUILayout.Button("List recipe pool"))
            {
                List<string> lines = new List<string>();
                foreach (Dish dish in RecipePool.Build())
                {
                    lines.Add($"{dish.Difficulty}* {dish.Name} ({dish.ID})");
                }
                _recipes = string.Join("\n", lines);
                Debug.Log("[FTF] Recipe pool:\n" + _recipes);
            }
            GUILayout.Label(_recipes);
        }

        private static void Fire<T>(EntityManager em, T data) where T : struct, IComponentData
        {
            Entity e = em.CreateEntity();
            em.AddComponentData(e, data);
        }

        private static string Describe(EntityManager em)
        {
            using EntityQuery matchQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SFtfMatch>());
            if (matchQuery.CalculateEntityCount() != 1)
            {
                return "No FTF match running";
            }
            SFtfMatch match = matchQuery.GetSingleton<SFtfMatch>();
            List<string> lines = new List<string> { match.Ended ? $"Match over, winner {match.Winner}" : "Match running" };
            using EntityQuery trucks = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfTruck>(), ComponentType.ReadOnly<CFtfReputation>());
            using NativeArray<Entity> entities = trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                int index = em.GetComponentData<CFtfTruck>(e).Index;
                int rep = em.GetComponentData<CFtfReputation>(e).Value;
                string state = em.HasComponent<CFtfEliminated>(e) ? " (eliminated)" : "";
                lines.Add($"Truck {index}: {rep} rep{state}");
            }
            return string.Join("\n", lines);
        }
    }
}
