using FoodTruckFrenzy.Match;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Hatch
{
    // Test hooks (the TestHarness's "call" command; host only). The harness sends one command at a time and each answer
    // costs a network round trip, so two harness actions can't be placed in the same frame. These do both halves of the
    // "food lands as the window bar runs out" race inside one call, so a test can provoke it deterministically.
    public static class HatchTestHooks
    {
        public sealed class HatchEffects
        {
            public int truck;
            // Tile-range effects on the hatch now (vanilla CAffectedBy, after HatchEffectRange), by appliance name.
            public System.Collections.Generic.List<string> tileEffects = new System.Collections.Generic.List<string>();
            public int tileEffectCount;
            // The hatch table set's patience and representation icons (vanilla ApplyTableModifiers).
            public float waitForFoodModifier = 1f;
            public int icons;
            // Tiles round the hatch for scripting moves: in front of it to either side, the aisle and the back row.
            public Vector3 frontLeft;
            public Vector3 frontRight;
            public Vector3 aisleLeft;
            public Vector3 aisleRight;
            public Vector3 aisleLeft2;
            public Vector3 aisleRight2;
            public Vector3 backLeft;
            public Vector3 backRight;
        }

        // Every hatch's table effects (host).
        public static System.Collections.Generic.List<HatchEffects> Effects()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var list = new System.Collections.Generic.List<HatchEffects>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfHatch>(), ComponentType.ReadOnly<CPosition>());
            using NativeArray<Entity> hatches = q.ToEntityArray(Allocator.Temp);
            foreach (Entity h in hatches)
            {
                Vector3 p = em.GetComponentData<CPosition>(h).Position;
                int index = em.GetComponentData<CFtfHatch>(h).Truck;
                // In the truck's frame (FtfTruckSpace.Local: u along the long side, v back from the hatch row).
                Lot.FtfTruckSpace s = Lot.FtfLot.Host(em)?.Truck(index);
                Vector3 T(int u, int v) => s != null ? Lot.FtfTruckSpace.World(s.Local(u, v)) : p + new Vector3(u, 0f, v);
                var r = new HatchEffects
                {
                    truck = index,
                    frontLeft = T(-1, 0),
                    frontRight = T(1, 0),
                    aisleLeft = T(-1, 1),
                    aisleRight = T(1, 1),
                    aisleLeft2 = T(-2, 1),
                    aisleRight2 = T(2, 1),
                    backLeft = T(-1, 2),
                    backRight = T(1, 2),
                };
                if (em.HasComponent<CAffectedBy>(h))
                {
                    foreach (CAffectedBy a in em.GetBuffer<CAffectedBy>(h))
                    {
                        Entity source = a;
                        if (em.Exists(source) && em.HasComponent<CEffectRangeTiles>(source) && em.HasComponent<CAppliance>(source)
                            && KitchenData.GameData.Main.TryGet(em.GetComponentData<CAppliance>(source).ID, out KitchenData.Appliance gdo))
                        {
                            r.tileEffects.Add(gdo.name);
                        }
                    }
                }
                // The hatch's table set (its first part is the hatch) holds the modifier.
                using (EntityQuery sets = em.CreateEntityQuery(ComponentType.ReadOnly<CTableSetModifier>(), ComponentType.ReadOnly<CTableSetParts>()))
                using (NativeArray<Entity> all = sets.ToEntityArray(Allocator.Temp))
                {
                    foreach (Entity set in all)
                    {
                        DynamicBuffer<CTableSetParts> parts = em.GetBuffer<CTableSetParts>(set);
                        if (parts.Length > 0 && parts[0].Entity == h)
                        {
                            r.waitForFoodModifier = em.GetComponentData<CTableSetModifier>(set).PatienceModifiers.WaitForFood;
                            r.icons = em.HasComponent<CTableAffectedBy>(set) ? em.GetBuffer<CTableAffectedBy>(set).Length : 0;
                        }
                    }
                }
                r.tileEffectCount = r.tileEffects.Count;
                list.Add(r);
            }
            list.Sort((a, b) => a.truck.CompareTo(b.truck));
            return list;
        }

        // At truck's window customer (who must be waiting for its food):
        //  - place: moves the item held by one of the truck's crew onto the hatch (EntityContext.UpdateHolder, what the
        //    harness's create_item and vanilla transfers end with);
        //  - expire: sets its window patience to 0, so vanilla UpdateCustomerImpatience gives up on it on the next frame
        //    (CGroupStartLeaving through ECB.End).
        // Both happen before the next ECS update, i.e. in the same frame. Returns what was done, or why not.
        public static string RaceWindowExpiry(int truck, bool place, bool expire)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity group = FtfWindow.Customer(em, truck);
            if (group == Entity.Null || !em.HasComponent<CGroupAwaitingOrder>(group))
            {
                return $"truck {truck} has no window customer waiting for food";
            }
            Entity hatch = FtfWindow.Hatch(em, truck);
            Entity item = place ? CrewItem(em, truck) : Entity.Null;
            if (place && (item == Entity.Null || hatch == Entity.Null || em.GetComponentData<CItemHolder>(hatch).HeldItem != Entity.Null))
            {
                return $"truck {truck}: no crew member holding an item, or the hatch is not empty";
            }
            CPatience patience = em.GetComponentData<CPatience>(group);
            if (place)
            {
                new EntityContext(em).UpdateHolder(item, hatch);
            }
            if (expire)
            {
                patience.RemainingTime = 0f;
                em.SetComponentData(group, patience);
            }
            string done = $"truck {truck} group {group}: {(place ? "item " + item + " put on the hatch" : "nothing placed")},"
                + $" {(expire ? "window patience set to 0" : "patience left at " + patience.RemainingTime.ToString("0.000"))}"
                + $" (reason {patience.Reason}, active {patience.Active})";
            Debug.Log("[FTF] Test hook: " + done);
            return done;
        }

        // Puts each truck's crew item on its hatch in one call, so every truck's window customer gets its food in the same
        // frame (the test of two trucks paid in one frame). Returns how many trucks got an item.
        public static string PlaceForAllTrucks()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int placed = 0;
            for (int truck = 0; truck < Lot.FtfLot.MaxTrucks; truck++)
            {
                Entity hatch = FtfWindow.Hatch(em, truck);
                Entity item = CrewItem(em, truck);
                if (hatch == Entity.Null || item == Entity.Null || em.GetComponentData<CItemHolder>(hatch).HeldItem != Entity.Null)
                {
                    continue;
                }
                new EntityContext(em).UpdateHolder(item, hatch);
                placed++;
            }
            Debug.Log($"[FTF] Test hook: crew items put on {placed} hatches at frame {UnityEngine.Time.frameCount}");
            return $"placed {placed}";
        }

        private static Entity CrewItem(EntityManager em, int truck)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfCrew>(), ComponentType.ReadOnly<CItemHolder>());
            using NativeArray<Entity> players = query.ToEntityArray(Allocator.Temp);
            foreach (Entity p in players)
            {
                Entity held = em.GetComponentData<CItemHolder>(p).HeldItem;
                if (em.GetComponentData<CFtfCrew>(p).Truck == truck && held != Entity.Null && em.Exists(held))
                {
                    return held;
                }
            }
            return Entity.Null;
        }
    }
}
