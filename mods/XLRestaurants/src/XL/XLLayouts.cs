using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using KitchenData;
using KitchenMods;
using UnityEngine;
using Unity.Entities;

namespace XLRestaurants.XL
{
    // On every HQ map item: which layout it was generated from and whether it is the XL version. Lets ToggleXLMap
    // rebuild the same map at the other size.
    public struct CXLRMapInfo : IComponentData, IModComponent
    {
        public int LayoutID;
        public bool XL;
    }

    // On the layout entity of an XL map. That entity becomes the restaurant's SLayout singleton and is saved with the
    // run, so the restaurant can tell it is XL.
    public struct CXLRXLLayout : IComponentData, IModComponent
    {
    }

    // XL layouts: the vanilla layout graph builds its blueprint as usual, then every tile becomes a 2x2 block (twice
    // as long and twice as wide), before the layout is decorated. Works for every vanilla layout, including the
    // texture-driven ones, and needs no extra GameDataObjects: an XL map is a vanilla layout ID plus the XL flag.
    public static class XLLayouts
    {
        private static readonly FieldInfo LayoutIdField = AccessTools.Field(typeof(LayoutSeed), "<LayoutID>k__BackingField");
        private static readonly System.Type ClearOnRequestType = AccessTools.Inner(typeof(HandleLayoutRequests), "CClearOnLayoutRequest");

        private static World _world;
        private static EntityQuery _xlLayouts;

        // Set only while ToggleXLMap regenerates a map; read by the ConstructLayout and GenerateMap patches.
        public static bool Requested
        {
            get => _requested || TestForceXL;
            private set => _requested = value;
        }

        private static bool _requested;

        // Test-only (set through XLRestaurants.Testing.XLRTest): every map generated while this is on is built XL,
        // e.g. the seeded map MechChef's start_run makes. Off unless a test turns it on.
        public static bool TestForceXL;

        // True in a restaurant whose layout was built XL.
        public static bool IsXLRun(EntityManager em)
        {
            if (em.World == null || !em.World.IsCreated)
            {
                return false;
            }
            if (_world != em.World)
            {
                _world = em.World;
                _xlLayouts = em.CreateEntityQuery(ComponentType.ReadOnly<CXLRXLLayout>(), ComponentType.ReadOnly<SLayout>());
            }
            return !_xlLayouts.IsEmpty;
        }

        // Rebuilds the map held by `holder` at the other size. The seed and layout ID are kept, so the result is the
        // same for everyone: seed S plus "XL" always gives the same XL restaurant.
        public static void ToggleMap(EntityManager em, Entity holder, Entity oldMap)
        {
            CXLRMapInfo info = em.GetComponentData<CXLRMapInfo>(oldMap);
            CSetting setting = em.GetComponentData<CSetting>(oldMap);
            LayoutSeed seed = new LayoutSeed(setting.FixedSeed);
            if (LayoutIdField == null)
            {
                Debug.LogWarning("[XLR] LayoutSeed.LayoutID backing field not found, can't switch map size");
                return;
            }
            LayoutIdField.SetValue(seed, info.LayoutID);

            Entity newMap;
            Requested = !info.XL;
            try
            {
                newMap = seed.GenerateMap(em, setting.RestaurantSetting);
            }
            finally
            {
                Requested = false;
            }

            if (ClearOnRequestType != null && em.HasComponent(oldMap, ComponentType.ReadWrite(ClearOnRequestType)))
            {
                em.AddComponent(newMap, ComponentType.ReadWrite(ClearOnRequestType));
            }
            em.SetComponentData(holder, (CItemHolder)newMap);
            em.SetComponentData(newMap, (CHeldBy)holder);
            if (em.HasComponent<CHome>(oldMap))
            {
                em.SetComponentData(newMap, em.GetComponentData<CHome>(oldMap));
            }

            Entity oldLayout = em.HasComponent<CItemLayoutMap>(oldMap) ? em.GetComponentData<CItemLayoutMap>(oldMap).Layout : Entity.Null;
            em.DestroyEntity(oldMap);
            if (oldLayout != Entity.Null && em.Exists(oldLayout))
            {
                em.DestroyEntity(oldLayout);
            }
        }

        // Same as CreateLayoutHelper.ConstructLayout, with Scale2x between building and decorating.
        public static Entity ConstructXL(EntityManager em, LayoutProfile profile, RestaurantSetting setting, int seed)
        {
            Entity entity = em.CreateEntity(typeof(CStartingItem), typeof(CLayoutRoomTile), typeof(CLayoutFeature), typeof(CLayoutAppliancePlacement));
            LayoutBlueprint blueprint = null;
            LayoutDecorator decorator = null;
            bool built = false;
            for (int i = 0; i < CreateLayoutHelper.MapAttemptsMax; i++)
            {
                try
                {
                    LayoutBlueprint source = profile.Graph.Build(seed + i);
                    blueprint = Scale2x(source);
                    decorator = new LayoutDecorator(blueprint, profile, setting);
                    decorator.AttemptDecoration();
                    ExtendGround(decorator.Decorations, source.GetBounds(), blueprint.GetBounds(), setting);
                    built = true;
                }
                catch (LayoutFailureException)
                {
                    continue;
                }
                break;
            }
            if (!built || decorator?.Decorations == null)
            {
                Debug.LogError($"[XLR] Giving up on XL {profile.name} after {CreateLayoutHelper.MapAttemptsMax} attempts");
                em.DestroyEntity(entity);
                return Entity.Null;
            }
            blueprint.ToEntity(em, entity);
            DynamicBuffer<CLayoutAppliancePlacement> buffer = em.GetBuffer<CLayoutAppliancePlacement>(entity);
            foreach (CLayoutAppliancePlacement decoration in decorator.Decorations)
            {
                buffer.Add(decoration);
            }
            em.AddComponent<CXLRXLLayout>(entity);
            return entity;
        }

        // The outdoor ground (grass / backdrop) is one fixed-size appliance that the setting's outdoor decorator
        // (Countryside/Farm/Banquet at (0, 0), Witch at the layout's min corner) places once. It is sized for a vanilla
        // layout, so an XL layout runs off its edge into the black void. Add copies shifted to line up with each corner
        // of the XL bounds (shift = XL edge - vanilla edge, per axis), each slightly lower so the copies don't
        // z-fight with the original or each other.
        private static void ExtendGround(List<CLayoutAppliancePlacement> decorations, Bounds vanilla, Bounds xl, RestaurantSetting setting)
        {
            if (decorations == null || setting?.Decorators == null)
            {
                return;
            }
            HashSet<int> groundIds = new HashSet<int>();
            foreach (IDecorationConfiguration config in setting.Decorators)
            {
                if (config != null && AccessTools.Field(config.GetType(), "Ground")?.GetValue(config) is Appliance ground && ground != null)
                {
                    groundIds.Add(ground.ID);
                }
            }
            if (groundIds.Count == 0)
            {
                return;
            }
            float[] shiftsX = { 0f, xl.min.x - vanilla.min.x, xl.max.x - vanilla.max.x };
            float[] shiftsZ = { 0f, xl.min.y - vanilla.min.y, xl.max.y - vanilla.max.y };
            List<CLayoutAppliancePlacement> extra = new List<CLayoutAppliancePlacement>();
            foreach (CLayoutAppliancePlacement piece in decorations)
            {
                if (!groundIds.Contains(piece.Appliance))
                {
                    continue;
                }
                HashSet<Vector2> used = new HashSet<Vector2> { Vector2.zero };
                foreach (float sx in shiftsX)
                {
                    foreach (float sz in shiftsZ)
                    {
                        if (!used.Add(new Vector2(sx, sz)))
                        {
                            continue;
                        }
                        extra.Add(new CLayoutAppliancePlacement
                        {
                            Appliance = piece.Appliance,
                            Position = piece.Position + new Vector3(sx, -0.01f * used.Count, sz),
                            Rotation = piece.Rotation,
                        });
                    }
                }
            }
            // First, so CreateNewKitchen's initial occupancy for a tile ends up with the real appliance placed there.
            decorations.InsertRange(0, extra);
        }

        // Every tile (x, y) becomes (2x..2x+1, 2y..2y+1) in the same room. A feature sits on the edge between two
        // neighbouring tiles; that edge is now two tiles long. Doors and walls-with-a-feature go on the first half
        // only (one door, not a double); hatches cover both halves.
        public static LayoutBlueprint Scale2x(LayoutBlueprint source)
        {
            if (source == null)
            {
                throw new LayoutFailureException("Layout graph produced no blueprint");
            }
            LayoutBlueprint scaled = new LayoutBlueprint { ID = source.ID };
            foreach (KeyValuePair<LayoutPosition, Room> tile in source.Tiles)
            {
                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        scaled.Tiles[new LayoutPosition((2 * tile.Key.x) + dx, (2 * tile.Key.y) + dy)] = tile.Value;
                    }
                }
            }
            foreach (Feature feature in source.Features)
            {
                LayoutPosition a = feature.Tile1;
                LayoutPosition b = feature.Tile2;
                int dx = b.x - a.x;
                int dy = b.y - a.y;
                bool adjacent = (Mathf.Abs(dx) + Mathf.Abs(dy)) == 1;
                if (!adjacent)
                {
                    scaled.Features.Add(new Feature(new LayoutPosition(2 * a.x, 2 * a.y), new LayoutPosition(2 * b.x, 2 * b.y), feature.Type));
                    continue;
                }
                int halves = feature.Type == FeatureType.Hatch ? 2 : 1;
                for (int k = 0; k < halves; k++)
                {
                    scaled.Features.Add(new Feature(EdgeTile(a, dx, dy, k), EdgeTile(b, -dx, -dy, k), feature.Type));
                }
            }
            return scaled;
        }

        // The tile of p's 2x2 block that touches the neighbour in direction (dx, dy); k picks which of the two.
        private static LayoutPosition EdgeTile(LayoutPosition p, int dx, int dy, int k)
        {
            int x = 2 * p.x;
            int y = 2 * p.y;
            if (dx != 0)
            {
                return new LayoutPosition(x + (dx > 0 ? 1 : 0), y + k);
            }
            return new LayoutPosition(x + k, y + (dy > 0 ? 1 : 0));
        }
    }

    [HarmonyPatch(typeof(CreateLayoutHelper), nameof(CreateLayoutHelper.ConstructLayout))]
    public static class ConstructLayoutPatch
    {
        public static bool Prefix(EntityManager em, LayoutProfile profile, RestaurantSetting setting, int seed, ref Entity __result)
        {
            if (!XLLayouts.Requested)
            {
                return true;
            }
            __result = XLLayouts.ConstructXL(em, profile, setting, seed);
            return false;
        }
    }

    // Tags every map item the HQ generates (map table slots, the seeded-run pedestal) so it can be switched later.
    [HarmonyPatch(typeof(LayoutSeed), nameof(LayoutSeed.GenerateMap))]
    public static class GenerateMapPatch
    {
        public static void Postfix(LayoutSeed __instance, EntityManager em, Entity __result)
        {
            if (__result == Entity.Null || !em.Exists(__result))
            {
                return;
            }
            em.AddComponentData(__result, new CXLRMapInfo { LayoutID = __instance.LayoutID, XL = XLLayouts.Requested });
        }
    }

    // More blueprints: DifficultyHelpers.TotalShopCount is only used for normal days (CreateShopRequests builds the
    // decoration shop every 5th day without it), so +1 here gives an extra appliance blueprint and leaves decor days
    // alone. A CRemovesShopBlueprint { Count = -1 } entity would also add decor shops, which we don't want.
    [HarmonyPatch(typeof(DifficultyHelpers), nameof(DifficultyHelpers.TotalShopCount))]
    public static class MoreBlueprintsPatch
    {
        // Set every frame by TrackRunLock: run lock has More Blueprints on and the restaurant is XL.
        public static bool Enabled;

        public static void Postfix(ref int __result)
        {
            if (Enabled)
            {
                __result++;
            }
        }
    }
}
