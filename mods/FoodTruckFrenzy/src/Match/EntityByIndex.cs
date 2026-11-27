using System;
using Unity.Collections;
using Unity.Entities;

namespace FoodTruckFrenzy.Match
{
    // Finds the one entity carrying T for a truck index (the truck entity, its serving hatch) without allocating on every
    // call: the answer is cached and only checked (exists, still has T, same index). The cache is rebuilt from the query
    // only when that check fails and the query's entities changed since the last rebuild (EntityQuery order version), so
    // asking for an index that has no entity (a hatch not created yet) costs no allocation either. Main thread.
    internal sealed class EntityByIndex<T> where T : struct, IComponentData
    {
        private readonly Func<T, int> _indexOf;
        private readonly Entity[] _cache;
        private World _world;
        private EntityQuery _query;
        private int _builtAtVersion = -1;

        public EntityByIndex(Func<T, int> indexOf, int capacity)
        {
            _indexOf = indexOf;
            _cache = new Entity[capacity];
        }

        public Entity Get(EntityManager em, int index)
        {
            if (index < 0 || index >= _cache.Length || em.World == null || !em.World.IsCreated)
            {
                return Entity.Null;
            }
            if (_world != em.World)
            {
                _world = em.World;
                _query = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
                _builtAtVersion = -1;
            }
            Entity cached = _cache[index];
            if (cached != Entity.Null && em.Exists(cached) && em.HasComponent<T>(cached) && _indexOf(em.GetComponentData<T>(cached)) == index)
            {
                return cached;
            }
            int version = _query.GetCombinedComponentOrderVersion();
            if (version == _builtAtVersion)
            {
                return Entity.Null;
            }
            _builtAtVersion = version;
            Array.Clear(_cache, 0, _cache.Length);
            using NativeArray<Entity> all = _query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                int i = _indexOf(em.GetComponentData<T>(e));
                if (i >= 0 && i < _cache.Length)
                {
                    _cache[i] = e;
                }
            }
            return _cache[index];
        }
    }
}
