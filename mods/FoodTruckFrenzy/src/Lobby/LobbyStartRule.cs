using System.Collections.Generic;
using FoodTruckFrenzy.Identity;
using FoodTruckFrenzy.Lot;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // The lobby's start rule (roadmap "The lobby", host). Every frame:
    //  - who stands in which zone (the zone's bounds, x and z only, like vanilla UpdateSelectorProgress's Bounds.Contains
    //    with a 10-high box), and which recipe stands on each truck's pedestal;
    //  - the rule: every player in the session stands in a zone, at least two zones are occupied, none holds more than two,
    //    every occupied truck has a recipe, and nobody carries anything (as vanilla's start pad: an item in hand would not
    //    cross the scene change);
    //  - the shared fill, at vanilla's rates (+0.5/s while the rule holds, -3/s otherwise), shown on every occupied zone
    //    through vanilla CGroupSelector.Progress (CSelectorActivated keeps vanilla UpdateSelectorProgress off these
    //    entities, so FTF's value is the one GroupSelectorView sends);
    //  - the two signs: the host's match settings and what the lobby waits for;
    //  - at a full fill, the launch (Launch).
    // Players still joining (CJoiningPlayer) count as not in a zone.
    public class LobbyStartRule : FranchiseSystem, IModSystem
    {
        private const float FillRate = 0.5f;
        private const float DrainRate = 3f;

        private EntityQuery _players;
        private EntityQuery _trucks;
        private EntityQuery _pedestals;
        private EntityQuery _signs;
        private readonly System.Random _random = new System.Random();

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(typeof(CPlayer));
            _trucks = GetEntityQuery(typeof(CFtfParkedTruck), typeof(CGroupSelector));
            _pedestals = GetEntityQuery(typeof(CFtfTruckPedestal), typeof(CItemHolder));
            _signs = GetEntityQuery(typeof(CFtfLobbySign));
            RequireSingletonForUpdate<SFtfLobby>();
        }

        // Reused every frame (this runs every frame of every HQ session).
        private readonly Entity[] _trucksBuffer = new Entity[LobbyLayout.ParkedTrucks];
        private readonly CFtfParkedTruck[] _parked = new CFtfParkedTruck[LobbyLayout.ParkedTrucks];

        // The signs' texts, rebuilt only when what they say changes.
        private FixedString64 _statusText;
        private LobbyStatus _textStatus = (LobbyStatus)(-1);
        private int _textSubject = -2;
        private int _textSubjectHue = -1;
        private FixedString64 _settingsText;
        private int _textSetup = -1;
        private int _textFinalDay = -1;

        protected override void OnUpdate()
        {
            SFtfLobby lobby = GetSingleton<SFtfLobby>();
            // A scene transition already requested (vanilla's start pad, a load) wins, as in FM BeginRestaurant:
            // StartSceneTransition would do nothing and the prepared match would land in the wrong scene.
            if (lobby.Disabled || lobby.Launched || Has<SPerformSceneTransition>() || _trucks.CalculateEntityCount() != LobbyLayout.ParkedTrucks)
            {
                return;
            }
            Entity[] trucks = _trucksBuffer;
            CFtfParkedTruck[] parked = _parked;
            using (NativeArray<Entity> entities = _trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    CFtfParkedTruck t = EntityManager.GetComponentData<CFtfParkedTruck>(e);
                    trucks[t.Index] = e;
                    parked[t.Index] = new CFtfParkedTruck { Index = t.Index, Hue = t.Hue };
                }
            }

            int players = 0;
            bool everyoneIn = true;
            bool holding = false;
            using (NativeArray<Entity> entities = _players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity p in entities)
                {
                    players++;
                    int zone = -1;
                    if (!Has<CJoiningPlayer>(p) && Require(p, out CPosition pos))
                    {
                        zone = ZoneAt(trucks, pos.Position);
                    }
                    if (zone < 0)
                    {
                        everyoneIn = false;
                        continue;
                    }
                    int id = EntityManager.GetComponentData<CPlayer>(p).ID;
                    CFtfParkedTruck t = parked[zone];
                    t.Members++;
                    if (t.Members == 1)
                    {
                        t.PlayerA = id;
                    }
                    else if (t.Members == 2)
                    {
                        t.PlayerB = id;
                    }
                    parked[zone] = t;
                    holding |= Require(p, out CItemHolder held) && held.HeldItem != Entity.Null;
                }
            }
            using (NativeArray<Entity> entities = _pedestals.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    int k = EntityManager.GetComponentData<CFtfTruckPedestal>(e).Truck;
                    Entity card = EntityManager.GetComponentData<CItemHolder>(e).HeldItem;
                    if (k >= 0 && k < parked.Length && card != Entity.Null && Has<CFtfRecipeCard>(card) && Require(card, out CDishChoice choice))
                    {
                        parked[k].Dish = choice.Dish;
                    }
                }
            }

            int occupied = 0;
            int full = -1;
            int missing = -1;
            for (int k = 0; k < parked.Length; k++)
            {
                if (parked[k].Members == 0)
                {
                    continue;
                }
                occupied++;
                full = full < 0 && parked[k].Members > 2 ? k : full;
                missing = missing < 0 && parked[k].Dish == 0 ? k : missing;
            }
            LobbyStatus status = players == 0 ? LobbyStatus.NoPlayers
                : !everyoneIn ? LobbyStatus.NotEveryoneInZone
                : full >= 0 ? LobbyStatus.ZoneFull
                : occupied < 2 ? LobbyStatus.NeedTwoTrucks
                : missing >= 0 ? LobbyStatus.NeedRecipe
                : holding ? LobbyStatus.HoldingSomething
                : LobbyStatus.Ready;
            int subject = full >= 0 ? full : missing;
            float dt = Time.DeltaTime;
            lobby.Progress = Mathf.Clamp01(lobby.Progress + (status == LobbyStatus.Ready ? dt * FillRate : -dt * DrainRate));
            if (status != lobby.Status)
            {
                Debug.Log($"[FTF] Lobby: {StatusText(status, subject, parked)} ({players} players, {occupied} trucks occupied,"
                    + $" members {parked[0].Members}/{parked[1].Members}/{parked[2].Members}/{parked[3].Members},"
                    + $" dishes {parked[0].Dish}/{parked[1].Dish}/{parked[2].Dish}/{parked[3].Dish})");
            }
            lobby.Status = status;

            for (int k = 0; k < parked.Length; k++)
            {
                EntityManager.SetComponentData(trucks[k], parked[k]);
                CGroupSelector selector = EntityManager.GetComponentData<CGroupSelector>(trucks[k]);
                selector.Progress = parked[k].Members > 0 ? lobby.Progress : 0f;
                EntityManager.SetComponentData(trucks[k], selector);
            }
            UpdateTexts(status, subject, parked);
            WriteSigns();

            if (lobby.Progress >= 1f && status == LobbyStatus.Ready)
            {
                lobby.Launched = Launch(parked);
                lobby.Progress = lobby.Launched ? 1f : 0f;
            }
            SetSingleton(lobby);
        }

        private int ZoneAt(Entity[] trucks, Vector3 position)
        {
            for (int k = 0; k < trucks.Length; k++)
            {
                Bounds b = EntityManager.GetComponentData<CGroupSelector>(trucks[k]).Bounds;
                if (position.x >= b.min.x && position.x <= b.max.x && position.z >= b.min.z && position.z <= b.max.z)
                {
                    return k;
                }
            }
            return -1;
        }

        private void UpdateTexts(LobbyStatus status, int subject, CFtfParkedTruck[] parked)
        {
            int hue = subject >= 0 && subject < parked.Length ? parked[subject].Hue : -1;
            if (status != _textStatus || subject != _textSubject || hue != _textSubjectHue)
            {
                _textStatus = status;
                _textSubject = subject;
                _textSubjectHue = hue;
                _statusText = StatusText(status, subject, parked);
            }
            int setup = FtfConfig.SetupSeconds;
            int finalDay = FtfConfig.FinalDay;
            if (setup != _textSetup || finalDay != _textFinalDay)
            {
                _textSetup = setup;
                _textFinalDay = finalDay;
                _settingsText = SettingsText(setup, finalDay);
            }
        }

        public static string StatusText(LobbyStatus status, int truck, CFtfParkedTruck[] parked)
        {
            string colour = truck >= 0 && truck < parked.Length ? TruckColours.Name(parked[truck].Hue) : "";
            switch (status)
            {
                case LobbyStatus.NoPlayers: return "Waiting for players";
                case LobbyStatus.NotEveryoneInZone: return "Everyone: stand at a truck";
                case LobbyStatus.ZoneFull: return $"{colour} truck: 2 players max";
                case LobbyStatus.NeedTwoTrucks: return "Need 2 trucks to start";
                case LobbyStatus.NeedRecipe: return $"{colour} truck needs a recipe";
                case LobbyStatus.HoldingSomething: return "Put down what you carry";
                default: return "Starting...";
            }
        }

        public static string SettingsText(int setupSeconds, int finalDay)
        {
            string setup = setupSeconds % 60 == 0 ? $"{setupSeconds / 60} min" : $"{setupSeconds} s";
            return $"Setup {setup}, final day {finalDay}";
        }

        // The signs show the host's values on every machine through vanilla NameplateView (it sends CRenameRestaurant.Name
        // as NameplateView.ViewData.RestaurantName, a vanilla type). The name is written whenever it differs, which also
        // covers vanilla AttachApplianceProperties setting the GDO's empty default a frame after creation. Signs are never
        // interactive (an Act would open vanilla's rename box).
        private void WriteSigns()
        {
            using NativeArray<Entity> signs = _signs.ToEntityArray(Allocator.Temp);
            foreach (Entity e in signs)
            {
                if (Has<CIsInteractive>(e))
                {
                    EntityManager.RemoveComponent<CIsInteractive>(e);
                }
                if (!Require(e, out CRenameRestaurant name))
                {
                    continue;
                }
                FixedString64 text = EntityManager.GetComponentData<CFtfLobbySign>(e).Kind == LobbySign.Settings ? _settingsText : _statusText;
                if (name.Name != text)
                {
                    name.Name = text;
                    EntityManager.SetComponentData(e, name);
                }
            }
        }

        // Starts the match without FM BeginRestaurant (which needs a map, a dish on the office pedestal and a free save
        // slot, and consumes loadout items and a selected franchise). FTF builds its own layout entity with the archetype
        // CreateLayoutHelper.ConstructLayout gives a map's layout, marks it as BeginRestaurant marks the chosen one
        // (CSceneChangeData, SSceneData, CSetting, SRunHeat), lets FtfMatchStart.Prepare put the lot, trucks, crews, dishes,
        // colours and settings on it, and starts the scene transition as BeginRestaurant does. RM CreateNewKitchen treats
        // every other layout component as optional. The run is never saved (milestone E's FullWorldSaveSystem.Save
        // prefix), so the selected save slot doesn't matter, even when every slot is full.
        private bool Launch(CFtfParkedTruck[] parked)
        {
            var setup = new FtfMatchSetup { FromLobby = true };
            var dishes = new List<int>();
            var hues = new List<int>();
            var describe = new List<string>();
            foreach (CFtfParkedTruck t in parked)
            {
                if (t.Members == 0)
                {
                    continue;
                }
                int index = dishes.Count;
                dishes.Add(t.Dish);
                hues.Add(t.Hue);
                setup.CrewByPlayerId[t.PlayerA] = index;
                if (t.Members > 1)
                {
                    setup.CrewByPlayerId[t.PlayerB] = index;
                }
                describe.Add($"truck {index} = parked {t.Index} ({TruckColours.Name(t.Hue)}, dish {DishName(t.Dish)}, players {t.PlayerA}{(t.Members > 1 ? "," + t.PlayerB : "")})");
            }
            setup.TruckCount = dishes.Count;
            setup.DishByTruck = dishes.ToArray();
            setup.HueByTruck = hues.ToArray();

            Entity layout = EntityManager.CreateEntity(typeof(CStartingItem), typeof(CLayoutRoomTile), typeof(CLayoutFeature), typeof(CLayoutAppliancePlacement));
            EntityManager.AddComponentData(layout, new CSetting { RestaurantSetting = AssetReference.DefaultSetting, FixedSeed = Seed.Generate(_random.Next()) });
            EntityManager.AddComponentData(layout, new SRunHeat { Dish = dishes[0], Level = 0 });
            EntityManager.AddComponent<CSceneChangeData>(layout);
            EntityManager.AddComponent<SSceneData>(layout);
            if (!FtfMatchStart.Prepare(EntityManager, layout, setup))
            {
                EntityManager.DestroyEntity(layout);
                Debug.LogWarning("[FTF] Lobby launch failed: the match could not be prepared");
                return false;
            }
            Debug.Log($"[FTF] Lobby launch: {setup.TruckCount} trucks: {string.Join("; ", describe)}");
            StartSceneTransition(SceneType.Kitchen);
            return true;
        }

        private static string DishName(int dish) => GameData.Main.TryGet(dish, out Dish d) ? d.Name : dish.ToString();
    }
}
