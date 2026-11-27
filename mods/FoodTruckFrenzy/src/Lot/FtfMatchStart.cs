using System.Collections.Generic;
using FoodTruckFrenzy.Match;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lot
{
    // What a match starts with. The dev toggle fills only TruckCount; the lobby (milestone G) fills all of it.
    public sealed class FtfMatchSetup
    {
        public int TruckCount;
        // CPlayer.ID -> truck index. Players not listed are assigned round-robin in join order.
        public Dictionary<int, int> CrewByPlayerId = new Dictionary<int, int>();
        // Dish ID per truck index. Missing or 0 entries use the dish the run was started with (SRunHeat.Dish).
        public int[] DishByTruck;
        // Stripe hue per truck index (0..19 into vanilla's palette, milestone H). Null: FtfTrucks.DefaultHue.
        public int[] HueByTruck;
        // Host settings; null uses the config (FtfConfig.SetupSeconds, FinalDay).
        public int? SetupSeconds;
        public int? FinalDay;
        // Milestone G's launch: everyone is in CrewByPlayerId, so the roster is closed from the start and anyone else
        // spectates.
        public bool FromLobby;
    }

    // The one entry point that turns a run that is about to start into an FTF match. Call it in HQ on the layout entity
    // that is about to load: the lobby's own (Lobby/LobbyStartRule.Launch, milestone G) or, for the dev match, the one
    // FM BeginRestaurant is about to load (SSceneData + CSceneChangeData); before the scene transition clears
    // HQ. It replaces that layout's floorplan with the FTF lot, tags it with SFtfLot (which makes FTFFeatures.IsMatch
    // true for the whole run), and creates the truck entities and crew choices so they cross into the run.
    public static class FtfMatchStart
    {
        // FTF's own random (UnityEngine.Random's shared state is reseeded by vanilla).
        private static readonly System.Random Random = new System.Random();

        public static bool Prepare(EntityManager em, Entity layout, FtfMatchSetup setup)
        {
            if (!em.HasComponent<CLayoutRoomTile>(layout) || !em.HasComponent<CLayoutFeature>(layout))
            {
                Debug.LogWarning("[FTF] Match start: the layout entity has no floorplan buffers; starting a normal run");
                return false;
            }
            int count = Mathf.Clamp(setup.TruckCount, 2, FtfLot.MaxTrucks);
            LayoutBlueprint bp = LotDesign.Build(count);
            if (!FtfLot.TryRead(bp, out FtfLot lot, out string describe))
            {
                Debug.LogWarning($"[FTF] Match start: the lot design could not be read back ({describe}); starting a normal run");
                return false;
            }

            // Replace the floorplan the way LayoutExtensions.ToEntity writes it, and drop the chosen map's appliance
            // placements (its kitchen kit, ground, street, nameplate), which belong to the old floorplan.
            em.GetBuffer<CLayoutRoomTile>(layout).Clear();
            em.GetBuffer<CLayoutFeature>(layout).Clear();
            int dropped = 0;
            if (em.HasComponent<CLayoutAppliancePlacement>(layout))
            {
                DynamicBuffer<CLayoutAppliancePlacement> placements = em.GetBuffer<CLayoutAppliancePlacement>(layout);
                dropped = placements.Length;
                placements.Clear();
            }
            em.RemoveComponent<CBounds>(layout);
            em.RemoveComponent<CFrontDoorMarker>(layout);
            em.RemoveComponent<CRoadMarker>(layout);
            bp.ToEntity(em, layout);
            // The layout bounds cover the whole lot, not just the truck rooms: CreateNewKitchen frames the camera on
            // them, and vanilla EnforcePlayerBounds / PickUpAndDropAppliance only allow positions inside them.
            em.SetComponentData(layout, new CBounds { Bounds = WorldBounds(lot.Bounds) });
            em.AddComponentData(layout, new SFtfLot { TruckCount = count });

            // The restaurant setting decides more than looks: CreateCardSetsFromSetting adds the setting's card sets and
            // CreateNewKitchen its weather. A themed or seasonal HQ map must not change FTF's rules, so every match uses
            // the default setting. The map's seed is kept.
            CSetting setting = em.HasComponent<CSetting>(layout) ? em.GetComponentData<CSetting>(layout) : default;
            int mapSetting = setting.RestaurantSetting;
            setting.RestaurantSetting = AssetReference.DefaultSetting;
            if (em.HasComponent<CSetting>(layout))
            {
                em.SetComponentData(layout, setting);
            }
            else
            {
                em.AddComponentData(layout, setting);
            }

            int runDish = em.HasComponent<SRunHeat>(layout) ? em.GetComponentData<SRunHeat>(layout).Dish : 0;
            var dishes = new List<int>();
            for (int i = 0; i < count; i++)
            {
                dishes.Add(setup.DishByTruck != null && i < setup.DishByTruck.Length && setup.DishByTruck[i] != 0 ? setup.DishByTruck[i] : runDish);
            }
            // Milestone H: each truck's starting name, a pun on its dish (Identity.TruckNames), no two alike.
            string[] names = Identity.TruckNames.Pick(dishes, Random);
            for (int i = 0; i < count; i++)
            {
                int dish = dishes[i];
                Entity truck = em.CreateEntity(typeof(CFtfTruck), typeof(CSceneChangeData));
                em.SetComponentData(truck, new CFtfTruck { Index = i, Dish = dish });
                em.AddComponentData(truck, new CFtfTruckName { Name = names[i] });
                if (setup.HueByTruck != null && i < setup.HueByTruck.Length)
                {
                    em.AddComponentData(truck, new CFtfTruckLook { Hue = Mathf.Clamp(setup.HueByTruck[i], 0, 19) });
                }
            }
            // The match settings, snapshotted now so a preference changed mid-match changes nothing (CreateFtfMatch).
            var settings = new CFtfMatchSettings
            {
                SetupSeconds = Mathf.Max(1, setup.SetupSeconds ?? FtfConfig.SetupSeconds),
                FinalDay = Mathf.Max(1, setup.FinalDay ?? FtfConfig.FinalDay),
                FromLobby = setup.FromLobby,
            };
            Entity settingsEntity = em.CreateEntity(typeof(CFtfMatchSettings), typeof(CSceneChangeData));
            em.SetComponentData(settingsEntity, settings);
            StripHqStartingState(em, layout);
            AddStartingDishes(em, layout, dishes);
            foreach (KeyValuePair<int, int> crew in setup.CrewByPlayerId)
            {
                Entity request = em.CreateEntity(typeof(CFtfCrewRequest), typeof(CSceneChangeData));
                em.SetComponentData(request, new CFtfCrewRequest { PlayerId = crew.Key, Truck = Mathf.Clamp(crew.Value, 0, count - 1) });
            }
            Debug.Log($"[FTF] Match start: FTF lot replaces the chosen layout ({dropped} map placements dropped), restaurant setting"
                + $" {mapSetting} -> default {AssetReference.DefaultSetting}, dishes {string.Join(",", dishes)},"
                + $" names {string.Join(" / ", names)},"
                + $" {setup.CrewByPlayerId.Count} fixed crew choices, setup {settings.SetupSeconds}s, final day {settings.FinalDay}"
                + $"{(settings.FromLobby ? ", from the lobby" : "")}. {lot.Describe()}");
            return true;
        }

        // Every truck's dish must be unlocked in the run like the dish of a normal run, which CreateStartingItems does
        // for each CStartingItem on the layout. BeginRestaurant has already added the pedestal dish.
        // What FM BeginRestaurant carries over from HQ besides the dish: a selected franchise's cards (CStartingItem with
        // SkipFirstTimeInfo), CFranchiseTier and CFranchiseItem, loadout pedestal items (CStartingItem appliances) and
        // plants (CStartingPlant entities with CSceneChangeData), and the HQ heat (SRunHeat.Level, which CreateNewKitchen
        // turns into heat cards). None of it belongs in an FTF match: every non-dish starting item is dropped, the franchise
        // components removed, the heat set to 0 and the plants destroyed.
        private static void StripHqStartingState(EntityManager em, Entity layout)
        {
            int dropped = 0;
            if (em.HasComponent<CStartingItem>(layout))
            {
                DynamicBuffer<CStartingItem> items = em.GetBuffer<CStartingItem>(layout);
                for (int i = items.Length - 1; i >= 0; i--)
                {
                    if (!GameData.Main.TryGet(items[i].ID, out Dish _))
                    {
                        items.RemoveAt(i);
                        dropped++;
                    }
                }
            }
            bool franchise = em.HasComponent<CFranchiseTier>(layout) || em.HasComponent<CFranchiseItem>(layout);
            em.RemoveComponent<CFranchiseTier>(layout);
            em.RemoveComponent<CFranchiseItem>(layout);
            // Milestone H: BeginRestaurant's restaurant name (CStartingName) goes too. RM SetNameFromFranchise writes it into
            // every CRenameRestaurant, and with none existing yet it waits without setting CHasRun, so it would later
            // overwrite the trucks' nameplates. Without a name it sets CHasRun at once and never touches them.
            em.RemoveComponent<CStartingName>(layout);
            int heat = 0;
            if (em.HasComponent<SRunHeat>(layout))
            {
                SRunHeat runHeat = em.GetComponentData<SRunHeat>(layout);
                heat = runHeat.Level;
                runHeat.Level = 0;
                em.SetComponentData(layout, runHeat);
            }
            using EntityQuery plants = em.CreateEntityQuery(ComponentType.ReadOnly<CStartingPlant>());
            int plantCount = plants.CalculateEntityCount();
            em.DestroyEntity(plants);
            Debug.Log($"[FTF] Match start: HQ starting state stripped: {dropped} non-dish starting items, franchise {(franchise ? "removed" : "none")},"
                + $" heat {heat} -> 0, {plantCount} plants");
        }

        private static void AddStartingDishes(EntityManager em, Entity layout, List<int> dishes)
        {
            if (!em.HasComponent<CStartingItem>(layout))
            {
                em.AddBuffer<CStartingItem>(layout);
            }
            DynamicBuffer<CStartingItem> items = em.GetBuffer<CStartingItem>(layout);
            var present = new HashSet<int>();
            foreach (CStartingItem item in items)
            {
                present.Add(item.ID);
            }
            foreach (int dish in dishes)
            {
                if (dish != 0 && present.Add(dish))
                {
                    items.Add(new CStartingItem { ID = dish });
                }
            }
        }

        // Same convention as LayoutBlueprint.GetWorldBounds: from tile centre to tile centre, 10 high.
        public static Bounds WorldBounds(TileRect rect) => new Bounds(
            new Vector3((rect.MinX + rect.MaxX) / 2f, 0f, (rect.MinY + rect.MaxY) / 2f),
            new Vector3(rect.MaxX - rect.MinX, 10f, rect.MaxY - rect.MinY));
    }

    // Dev entry: with "Next run is an FTF match (dev)" on, a run started from HQ in the normal way becomes an FTF match
    // with FtfConfig.TruckCount trucks, each with its dev dish (FtfConfig.DevDish, chosen in the dev menu; 0 = the run's
    // dish). Runs right after BeginRestaurant, in the same frame it marks the chosen layout
    // with SSceneData and starts the transition (only BeginRestaurant adds SSceneData, so this never touches a saved run).
    [UpdateAfter(typeof(BeginRestaurant))]
    public class StartDevMatch : FranchiseSystem, IModSystem
    {
        private readonly HashSet<Entity> _failed = new HashSet<Entity>();
        private EntityQuery _starting;

        protected override void Initialise()
        {
            base.Initialise();
            _starting = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(SSceneData), typeof(CSceneChangeData), typeof(CLayoutRoomTile) },
                None = new ComponentType[] { typeof(SFtfLot) },
            });
        }

        protected override void OnUpdate()
        {
            if (_starting.IsEmpty || !FTFFeatures.Set.GetPreference(FTFFeatures.Match))
            {
                return;
            }
            using NativeArray<Entity> layouts = _starting.ToEntityArray(Allocator.Temp);
            foreach (Entity layout in layouts)
            {
                if (_failed.Contains(layout))
                {
                    continue;
                }
                Debug.Log("[FTF] Dev match toggle is on: this run is an FTF match");
                var dishes = new int[FtfConfig.DevDishSlots];
                for (int i = 0; i < dishes.Length; i++)
                {
                    dishes[i] = FtfConfig.DevDish(i);
                }
                FtfMatchSetup setup = TestLobbyLaunch ?? new FtfMatchSetup { TruckCount = FtfConfig.TruckCount };
                TestLobbyLaunch = null;
                setup.DishByTruck = dishes;
                if (!FtfMatchStart.Prepare(EntityManager, layout, setup))
                {
                    _failed.Add(layout);
                }
            }
        }

        // Test hook (the harness's "call"; HQ, before start_run): the next dev match is set up as milestone G's lobby
        // launch would set it up: FromLobby, with fixed crews (playerA -> truckA, playerB -> truckB). One-shot.
        public static FtfMatchSetup TestLobbyLaunch;

        public static string TestNextLaunchFromLobby(int truckCount, int playerA, int truckA, int playerB, int truckB)
        {
            TestLobbyLaunch = new FtfMatchSetup
            {
                TruckCount = truckCount,
                FromLobby = true,
                CrewByPlayerId = new Dictionary<int, int> { [playerA] = truckA, [playerB] = truckB },
            };
            Debug.Log($"[FTF] Test hook: the next dev match is a lobby launch ({truckCount} trucks, player {playerA} -> truck {truckA}, player {playerB} -> truck {truckB})");
            return "ok";
        }
    }

    // A dev match goes through vanilla FM BeginRestaurant, which consumes HQ state for good: a selected franchise is
    // destroyed (its cards go into the run) and the loadout pedestals' items are destroyed (they become starting items),
    // then a Progress save (SaveType.Auto) makes that permanent. An FTF match uses none of it (Prepare strips it), so while
    // the dev toggle is on, a start with a franchise selected or an item on a loadout pedestal is refused, with a warning.
    // Milestone G's lobby launch does not go through BeginRestaurant.
    [HarmonyLib.HarmonyPatch(typeof(BeginRestaurant), "OnUpdate")]
    public static class RefuseDevMatchConsumingHq
    {
        private static float _lastWarning = -100f;

        public static bool Prefix(BeginRestaurant __instance)
        {
            if (!FTFFeatures.Set.GetPreference(FTFFeatures.Match))
            {
                return true;
            }
            EntityManager em = __instance.EntityManager;
            bool franchise = false;
            using (EntityQuery selector = em.CreateEntityQuery(ComponentType.ReadOnly<SFranchiseSelector>()))
            {
                franchise = selector.CalculateEntityCount() == 1 && selector.GetSingleton<SFranchiseSelector>().SelectedFranchise != Entity.Null;
            }
            int loadout = 0;
            using (EntityQuery pedestals = em.CreateEntityQuery(ComponentType.ReadOnly<CItemHolder>(), ComponentType.ReadOnly<CItemPedestal>()))
            using (NativeArray<CItemHolder> holders = pedestals.ToComponentDataArray<CItemHolder>(Allocator.Temp))
            {
                foreach (CItemHolder h in holders)
                {
                    loadout += h.HeldItem != Entity.Null && em.HasComponent<CProvidesLoadoutItem>(h.HeldItem) ? 1 : 0;
                }
            }
            if (!franchise && loadout == 0)
            {
                return true;
            }
            if (Time.unscaledTime - _lastWarning > 5f)
            {
                _lastWarning = Time.unscaledTime;
                Debug.LogWarning($"[FTF] Dev match not started: {(franchise ? "a franchise is selected" : "")}{(franchise && loadout > 0 ? " and " : "")}"
                    + $"{(loadout > 0 ? loadout + " loadout items are on pedestals" : "")}; starting would use them up for good. Clear them, or turn the dev toggle off");
            }
            return false;
        }
    }
}
