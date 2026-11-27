using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using UnityEngine;

namespace TestHarness
{
    // Run flow: HQ -> seeded run -> day/night, through the same components the HQ and restaurant systems use.
    internal sealed partial class Commands
    {
        // start_run {seed, dish?, slot?, force?}: from HQ, starts a run on a seeded layout.
        // 1. Seed: CSeededRunInfo { FixedSeed, IsSeedOverride = true } (what the HQ seed board sets). Vanilla
        //    SetSeededRunOverride then builds the seeded map on the seeded-layout pedestal and selects it.
        // 2. Save slot: if no empty slot is selected, select one (default: first empty, else "slot" or 5). The runner
        //    backs up and restores all saves, so overwriting a slot in a test run is undone afterwards.
        // 3. Dish: moves the requested (or the first) dish option onto the dish pedestal, as carrying it there would.
        // 4. Start: waits until SLoadoutStatus is ready, then puts every player inside the begin-game selector with
        //    empty hands; vanilla UpdateSelectorProgress fills it (2 s game time) and BeginRestaurant starts the run.
        //    force=true adds CSelectorActivated directly instead.
        // Answers when the Kitchen scene is up.
        private Result StartRun(JObject a)
        {
            if (!Game.HasWorld || GameInfo.CurrentScene != SceneType.Franchise)
            {
                return Result.Fail($"start_run needs the HQ (scene is {GameInfo.CurrentScene})");
            }
            EntityManager em = Game.EM;
            string seedText = (a.Value<string>("seed") ?? "harness1").ToLowerInvariant();
            if (seedText.Length > Seed.MaxLength)
            {
                return Result.Fail($"seed is at most {Seed.MaxLength} characters from '{Seed.Characters}'");
            }
            foreach (char c in seedText)
            {
                if (Seed.Characters.IndexOf(c) < 0)
                {
                    return Result.Fail($"seed character '{c}' not allowed (allowed: {Seed.Characters})");
                }
            }
            List<Entity> seedInfos = Game.All(ComponentType.ReadWrite<CSeededRunInfo>());
            if (seedInfos.Count == 0)
            {
                seedInfos.Add(em.CreateEntity(typeof(CSeededRunInfo)));
            }
            foreach (Entity e in seedInfos)
            {
                em.SetComponentData(e, new CSeededRunInfo { FixedSeed = new Seed(seedText), IsSeedOverride = true });
            }

            JObject info = new JObject { ["seed"] = seedText };
            string slotNote = SelectSaveSlot(a.Value<int?>("slot"));
            if (slotNote != null)
            {
                info["saveSlot"] = slotNote;
            }
            string dishError = PlaceDish(a.Value<string>("dish"), info);
            if (dishError != null)
            {
                return Result.Fail(dishError, info);
            }
            bool force = a.Value<bool?>("force") ?? false;
            bool triggered = false;
            return Result.Wait(() =>
            {
                if (GameInfo.CurrentScene == SceneType.Kitchen && Game.HasWorld && !Game.Has<SPerformSceneTransition>())
                {
                    info["scene"] = Dump.Scene();
                    return Result.Success(info);
                }
                if (GameInfo.CurrentScene != SceneType.Franchise || Game.Has<SPerformSceneTransition>())
                {
                    return Result.Pending;
                }
                if (!Game.TryGet(out SLoadoutStatus loadout) || !loadout.IsReady)
                {
                    return Result.Pending;
                }
                if (!Game.TryGetEntity<SBeginGameSelector>(out Entity selector) || !Game.EM.HasComponent<CGroupSelector>(selector))
                {
                    return Result.Fail("no begin-game selector in this HQ", info);
                }
                if (force)
                {
                    if (!triggered)
                    {
                        Game.EM.AddComponent<CSelectorActivated>(selector);
                        triggered = true;
                    }
                    return Result.Pending;
                }
                PutPlayersInSelector(Game.EM.GetComponentData<CGroupSelector>(selector).Bounds);
                return Result.Pending;
            }, () =>
            {
                info["state"] = Dump.Scene();
                return info;
            });
        }

        private static string SelectSaveSlot(int? wanted)
        {
            if (Game.TryGet(out SSelectedLocation selected) && selected.Valid && wanted == null)
            {
                return null;
            }
            EntityManager em = Game.EM;
            List<Entity> choices = Game.All(ComponentType.ReadOnly<CLocationChoice>());
            CLocationChoice? pick = null;
            foreach (Entity e in choices)
            {
                CLocationChoice c = em.GetComponentData<CLocationChoice>(e);
                if ((wanted != null && c.Slot == wanted) || (wanted == null && c.State == SaveState.Empty && pick == null))
                {
                    pick = c;
                }
            }
            if (pick == null)
            {
                int slot = wanted ?? 5;
                foreach (Entity e in choices)
                {
                    CLocationChoice c = em.GetComponentData<CLocationChoice>(e);
                    if (c.Slot == slot)
                    {
                        pick = c;
                    }
                }
            }
            if (pick == null)
            {
                return "no save slot choices found";
            }
            CLocationChoice chosen = pick.Value;
            bool overwrite = chosen.State != SaveState.Empty;
            chosen.State = SaveState.Empty;
            Game.SetSingleton(new SSelectedLocation { Valid = true, Selected = chosen });
            string note = $"slot {chosen.Slot}{(overwrite ? " (had a saved run; it is overwritten in this session and restored by the runner)" : "")}";
            Debug.Log($"{Harness.Prefix} Save slot: {note}");
            return note;
        }

        // The run's dish. The HQ's dish shelf offers a rotating handful of dishes, so picking from it is not
        // repeatable. Instead the harness puts a dish paper for the requested dish (default "Salad", a base dish with
        // no variant choice) on the dish pedestal, built exactly like vanilla SetDishPedestalOverride builds the paper
        // for the fixed-dish pedestal: a CCreateItem(DishPaper) entity with CDishChoice, held by the pedestal. Any base
        // dish in GameData can be used, unlocked or not. The pedestal's previous paper goes home (or is removed).
        private static string PlaceDish(string wanted, JObject info)
        {
            EntityManager em = Game.EM;
            if (!Game.TryGetEntity<SDishPedestal>(out Entity pedestal) || !em.HasComponent<CItemHolder>(pedestal))
            {
                return "no dish pedestal in this HQ";
            }
            JArray shelf = new JArray();
            foreach (Entity e in Game.All(ComponentType.ReadOnly<CDishChoice>()))
            {
                int d = em.GetComponentData<CDishChoice>(e).Dish;
                if (d != 0)
                {
                    shelf.Add(Game.GdoName(d));
                }
            }
            info["hqDishOptions"] = shelf;

            string name = wanted ?? "Salad";
            Dish dish = null;
            foreach (Dish d in GameData.Main.Get<Dish>())
            {
                if (d.Type != DishType.Base || !Matches(name, d.ID, d.name))
                {
                    continue;
                }
                // Prefer an exact name or "<name> - Base" over a longer partial match.
                if (dish == null || d.name.Length < dish.name.Length)
                {
                    dish = d;
                }
            }
            if (dish == null)
            {
                return $"no base dish matching '{name}' in GameData";
            }
            info["dish"] = dish.name;
            info["dishId"] = dish.ID;

            Entity current = em.GetComponentData<CItemHolder>(pedestal).HeldItem;
            if (current != Entity.Null && em.Exists(current))
            {
                if (em.HasComponent<CDishChoice>(current) && em.GetComponentData<CDishChoice>(current).Dish == dish.ID)
                {
                    return null;
                }
                if (!HolderHelpers.GoHome(em, current))
                {
                    em.DestroyEntity(current);
                }
            }
            Entity paper = em.CreateEntity(typeof(CCreateItem), typeof(RebuildKitchen.CNonKitchen), typeof(CHeldBy));
            em.SetComponentData(paper, (CCreateItem)AssetReference.DishPaper);
            em.SetComponentData(paper, (CHeldBy)pedestal);
            em.SetComponentData(pedestal, (CItemHolder)paper);
            em.AddComponentData(paper, new CDishChoice { Dish = dish.ID, Reason = FixedDishReason.None });
            return null;
        }

        private static bool Matches(string wanted, int id, string name) =>
            wanted == id.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || (name != null && name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0);

        private static void PutPlayersInSelector(Bounds bounds)
        {
            EntityManager em = Game.EM;
            List<Entity> players = Game.All(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CPosition>());
            Vector3 centre = bounds.center;
            centre.y = 0f;
            for (int i = 0; i < players.Count; i++)
            {
                Vector3 current = em.GetComponentData<CPosition>(players[i]).Position;
                Vector3 target = centre + new Vector3(((i % 2) - 0.5f) * 0.3f, 0f, ((i / 2) - 0.5f) * 0.3f);
                if (!bounds.Contains(new Vector3(current.x, bounds.center.y, current.z)))
                {
                    em.SetComponentData(players[i], new CPosition(bounds.Contains(new Vector3(target.x, bounds.center.y, target.z)) ? target : centre));
                }
            }
        }

        // start_day: vanilla StartNewDay.STriggerStartDay skips the ready/table checks (not unopened parcels or a
        // carried appliance). Answers when it is day.
        private Result StartDay(JObject a)
        {
            if (GameInfo.CurrentScene != SceneType.Kitchen || !Game.HasWorld)
            {
                return Result.Fail("start_day needs a restaurant");
            }
            if (Game.Has<SIsDayTime>())
            {
                return Result.Success(Dump.Scene());
            }
            Game.SetSingleton(new StartNewDay.STriggerStartDay());
            return Result.Wait(() => Game.Has<SIsDayTime>() ? Result.Success(Dump.Scene()) : Result.Pending, () => Dump.Scene());
        }

        // end_day: vanilla AdvanceTime ends the day at once while SIsDebugSpeedrun exists in daytime. The harness adds
        // it until night starts, then removes it. mode "natural" instead sets the clock to the end of the day, which
        // waits for the remaining customers like a normal day end.
        private Result EndDay(JObject a)
        {
            if (GameInfo.CurrentScene != SceneType.Kitchen || !Game.HasWorld)
            {
                return Result.Fail("end_day needs a restaurant");
            }
            if (!Game.Has<SIsDayTime>())
            {
                return Result.Success(Dump.Scene());
            }
            bool natural = (a.Value<string>("mode") ?? "force") == "natural";
            if (natural)
            {
                if (Game.TryGetEntity<STime>(out Entity te))
                {
                    STime t = Game.EM.GetComponentData<STime>(te);
                    t.TimeOfDayUnbounded = 1f;
                    Game.EM.SetComponentData(te, t);
                }
            }
            else
            {
                Game.SetSingleton(new SIsDebugSpeedrun());
            }
            return Result.Wait(() =>
            {
                if (!Game.Has<SIsNightTime>())
                {
                    return Result.Pending;
                }
                if (!natural)
                {
                    Game.ClearSingleton<SIsDebugSpeedrun>();
                }
                return Result.Success(Dump.Scene());
            }, () =>
            {
                if (!natural)
                {
                    Game.ClearSingleton<SIsDebugSpeedrun>();
                }
                return Dump.Scene();
            });
        }

        // restart_day: the game-over "restart day" event (reloads the start-of-day autosave), as DevTools does.
        private Result RestartDay(JObject a)
        {
            if (GameInfo.CurrentScene != SceneType.Kitchen || !Game.HasWorld)
            {
                return Result.Fail("restart_day needs a restaurant");
            }
            Game.EM.CreateEntity(typeof(CRestartDayEvent), typeof(CDoNotPersist));
            bool left = false;
            return Result.Wait(() =>
            {
                left |= Game.Has<SPerformSceneTransition>() || GameInfo.CurrentScene != SceneType.Kitchen;
                return left && GameInfo.CurrentScene == SceneType.Kitchen && !Game.Has<SPerformSceneTransition>()
                    ? Result.Success(Dump.Scene())
                    : Result.Pending;
            }, () => Dump.Scene());
        }

        // time {speed?, dayLength?}: SGameTime.GameSpeed multiplies the ECS delta time (Time.timeScale is overwritten
        // every frame by vanilla UpdateTime, so it can't be used). Player walking uses Unity time and is not sped up.
        private Result TimeCommand(JObject a)
        {
            if (!Game.HasWorld)
            {
                return Result.Fail("no game world");
            }
            float? speed = a.Value<float?>("speed");
            if (speed != null && Game.TryGetEntity<SGameTime>(out Entity ge))
            {
                SGameTime t = Game.EM.GetComponentData<SGameTime>(ge);
                t.GameSpeed = Mathf.Clamp(speed.Value, 0.1f, 16f);
                Game.EM.SetComponentData(ge, t);
            }
            float? dayLength = a.Value<float?>("dayLength");
            if (dayLength != null)
            {
                if (!Game.TryGetEntity<STime>(out Entity te))
                {
                    return Result.Fail("no STime (dayLength only works in a restaurant)");
                }
                STime t = Game.EM.GetComponentData<STime>(te);
                t.DayLength = Mathf.Max(1f, dayLength.Value);
                Game.EM.SetComponentData(te, t);
            }
            return Result.Success(Dump.Scene());
        }

        // singleton {type, on?}: makes sure an entity with that component exists (on, default true; created with its
        // default value plus CDoNotPersist so it never reaches a save), or removes the component everywhere (on: false;
        // entities the harness created are destroyed). Host only. Meant for tag singletons such as vanilla's
        // SCheatNoPatienceDecrease (no customer or queue patience loss: UpdateCustomerImpatience/UpdateQueuePatience).
        private Result SingletonCommand(JObject a)
        {
            if (!Game.HasWorld)
            {
                return Result.Fail("no game world");
            }
            if (!Game.IsHost)
            {
                return Result.Fail("not host");
            }
            string name = a.Value<string>("type");
            Type type = string.IsNullOrEmpty(name) ? null : Game.FindComponentType(name);
            if (type == null || !typeof(IComponentData).IsAssignableFrom(type))
            {
                return Result.Fail($"no IComponentData type '{name}'");
            }
            bool on = a.Value<bool?>("on") ?? true;
            EntityManager em = Game.EM;
            ComponentType component = new ComponentType(type);
            ComponentType noPersist = ComponentType.ReadWrite<CDoNotPersist>();
            using (EntityQuery query = em.CreateEntityQuery(component))
            {
                int existing = query.CalculateEntityCount();
                if (on)
                {
                    if (existing == 0)
                    {
                        em.CreateEntity(component, noPersist);
                    }
                    Debug.Log($"{Harness.Prefix} Singleton {type.Name} on (existed: {existing})");
                }
                else
                {
                    using (Unity.Collections.NativeArray<Entity> entities = query.ToEntityArray(Unity.Collections.Allocator.Temp))
                    {
                        foreach (Entity e in entities)
                        {
                            if (em.HasComponent(e, noPersist) && em.GetComponentTypes(e, Unity.Collections.Allocator.Temp).Length == 2)
                            {
                                em.DestroyEntity(e);
                            }
                            else
                            {
                                em.RemoveComponent(e, component);
                            }
                        }
                    }
                    Debug.Log($"{Harness.Prefix} Singleton {type.Name} off (removed from {existing})");
                }
            }
            return Result.Success(new JObject { ["type"] = type.FullName, ["on"] = on });
        }
    }
}
