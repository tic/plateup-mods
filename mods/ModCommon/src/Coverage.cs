using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace ModCommon
{
    // Works out which appliance an add-on covers. Used by the fume hood (the appliance on its tile), the grease trap
    // (the appliances next to it) and the garbage disposal (the sinks next to it). Neighbours behind a wall do not count.
    public static class Coverage
    {
        // Up, right, down, left: the clockwise order the roadmap uses for picking between neighbours.
        public static readonly Vector3[] ClockwiseFromUp =
        {
            new Vector3(0f, 0f, 1f),
            new Vector3(1f, 0f, 0f),
            new Vector3(0f, 0f, -1f),
            new Vector3(-1f, 0f, 0f),
        };

        public static Entity Faced(TileManager tiles, CPosition position) => tiles.GetOccupant(position.ForwardPosition);

        public static Entity SameTile(TileManager tiles, CPosition position) => tiles.GetOccupant(position.Position);

        public static IEnumerable<Entity> Neighbours(TileManager tiles, CPosition position)
        {
            foreach (Vector3 offset in ClockwiseFromUp)
            {
                if (!tiles.CanReach(position.Position, position.Position + offset))
                {
                    continue;
                }
                Entity e = tiles.GetOccupant(position.Position + offset);
                if (e != Entity.Null)
                {
                    yield return e;
                }
            }
        }
    }

    public static class ModUtil
    {
        // Ghosts, blueprints and appliances being carried (CHeldBy) carry an appliance's properties but aren't placed.
        public static bool IsPlaced(EntityManager em, Entity e)
        {
            return e != Entity.Null && em.Exists(e) && em.HasComponent<CAppliance>(e)
                && !em.HasComponent<CApplianceGhost>(e) && !em.HasComponent<CApplianceBlueprint>(e)
                && !em.HasComponent<CHeldBy>(e);
        }

        public static Material FindMaterial(params string[] names)
        {
            Material[] all = Resources.FindObjectsOfTypeAll<Material>();
            foreach (string name in names)
            {
                Material found = all.FirstOrDefault(m => m.name == name);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        public static void SetPrivateField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            field?.SetValue(target, value);
        }

        private static GameObject _prefabContainer;

        // Inactive, persistent parent so cloned prefabs never appear in a scene on their own.
        public static Transform PrefabContainer
        {
            get
            {
                if (_prefabContainer == null)
                {
                    _prefabContainer = new GameObject($"{Assembly.GetExecutingAssembly().GetName().Name} Prefabs");
                    _prefabContainer.SetActive(false);
                    Object.DontDestroyOnLoad(_prefabContainer);
                }
                return _prefabContainer.transform;
            }
        }

        public static GameObject ClonePrefab(GameData gameData, int applianceId, string name)
        {
            GameObject prefab = Object.Instantiate(gameData.Get<Appliance>(applianceId).Prefab, PrefabContainer);
            prefab.name = name;
            return prefab;
        }

        // A plain coloured box, without a collider, for simple add-on models.
        public static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(box.GetComponent<Collider>());
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            if (material != null)
            {
                box.GetComponent<Renderer>().sharedMaterial = material;
            }
            return box;
        }
    }
}
