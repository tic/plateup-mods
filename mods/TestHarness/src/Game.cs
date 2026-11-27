using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenData;
using Platforms;
using Unity.Collections;
using Unity.Entities;

namespace TestHarness
{
    // Small helpers over the current game world. Queries are created per call and disposed: the harness runs a handful
    // of them per frame at most, so caching isn't worth the world-change bookkeeping.
    internal static class Game
    {
        public static World World
        {
            get
            {
                World w = Session.GameCreator != null ? Session.GameCreator.CurrentWorld : null;
                return w != null && w.IsCreated ? w : null;
            }
        }

        public static bool HasWorld => World != null;

        public static EntityManager EM => World.EntityManager;

        public static bool IsHost => Session.NetworkedPlayState == NetworkedPlayState.Host
            || Session.NetworkedPlayState == NetworkedPlayState.NotNetworked;

        public static int Count<T>() where T : struct, IComponentData
        {
            if (!HasWorld)
            {
                return 0;
            }
            using (EntityQuery q = EM.CreateEntityQuery(ComponentType.ReadOnly<T>()))
            {
                return q.CalculateEntityCount();
            }
        }

        public static bool Has<T>() where T : struct, IComponentData => Count<T>() > 0;

        public static bool TryGet<T>(out T value) where T : struct, IComponentData
        {
            value = default;
            if (!HasWorld)
            {
                return false;
            }
            using (EntityQuery q = EM.CreateEntityQuery(ComponentType.ReadOnly<T>()))
            {
                if (q.CalculateEntityCount() != 1)
                {
                    return false;
                }
                value = q.GetSingleton<T>();
                return true;
            }
        }

        public static bool TryGetEntity<T>(out Entity entity) where T : struct, IComponentData
        {
            entity = Entity.Null;
            if (!HasWorld)
            {
                return false;
            }
            using (EntityQuery q = EM.CreateEntityQuery(ComponentType.ReadOnly<T>()))
            {
                if (q.CalculateEntityCount() < 1)
                {
                    return false;
                }
                using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
                {
                    entity = all[0];
                    return true;
                }
            }
        }

        public static List<Entity> All(params ComponentType[] types)
        {
            List<Entity> result = new List<Entity>();
            if (!HasWorld)
            {
                return result;
            }
            using (EntityQuery q = EM.CreateEntityQuery(types))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    result.Add(e);
                }
            }
            return result;
        }

        // Adds a tag singleton (or sets a data singleton), creating its entity if missing.
        public static void SetSingleton<T>(T value) where T : struct, IComponentData
        {
            if (TryGetEntity<T>(out Entity e))
            {
                if (!IsZeroSized(typeof(T)))
                {
                    EM.SetComponentData(e, value);
                }
                return;
            }
            Entity created = EM.CreateEntity(typeof(T));
            if (!IsZeroSized(typeof(T)))
            {
                EM.SetComponentData(created, value);
            }
        }

        public static void ClearSingleton<T>() where T : struct, IComponentData
        {
            foreach (Entity e in All(ComponentType.ReadOnly<T>()))
            {
                EM.DestroyEntity(e);
            }
        }

        public static bool IsZeroSized(Type t) => t.IsValueType
            && t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Length == 0;

        public static float GameTotalTime() => TryGet(out SGameTime t) ? t.TotalTime : -1f;

        public static string GdoName(int id)
        {
            if (id == 0 || GameData.Main == null)
            {
                return null;
            }
            return GameData.Main.TryGet(id, out GameDataObject gdo, warn_if_fail: false) ? gdo.name : null;
        }

        private static Dictionary<string, Type> _componentTypes;

        // Finds an ECS component or buffer type by short or full name across every loaded assembly, so mod components
        // can be queried without the harness referencing the mod.
        public static Type FindComponentType(string name)
        {
            if (_componentTypes == null)
            {
                _componentTypes = new Dictionary<string, Type>(StringComparer.Ordinal);
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] types;
                    try
                    {
                        types = asm.GetTypes();
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        types = e.Types.Where(t => t != null).ToArray();
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    foreach (Type t in types)
                    {
                        if (!t.IsValueType || (!typeof(IComponentData).IsAssignableFrom(t) && !typeof(IBufferElementData).IsAssignableFrom(t)))
                        {
                            continue;
                        }
                        string full = t.FullName?.Replace('+', '.');
                        if (full != null && !_componentTypes.ContainsKey(full))
                        {
                            _componentTypes[full] = t;
                        }
                        if (!_componentTypes.ContainsKey(t.Name))
                        {
                            _componentTypes[t.Name] = t;
                        }
                    }
                }
            }
            return _componentTypes.TryGetValue(name, out Type found) ? found : null;
        }
    }
}
