using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using UnityEngine;

namespace TestHarness
{
    // Structured state for assertions. Everything here reads; nothing changes the game.
    internal static class Dump
    {
        public static JObject Scene()
        {
            JObject o = new JObject
            {
                ["scene"] = GameInfo.CurrentScene.ToString(),
                ["network"] = Session.NetworkedPlayState.ToString(),
                ["hasWorld"] = Game.HasWorld,
                ["frame"] = Harness.Frame,
                ["realtime"] = Math.Round(Time.realtimeSinceStartup, 2),
                ["focused"] = Application.isFocused,
                ["runInBackground"] = Application.runInBackground,
                ["screen"] = $"{Screen.width}x{Screen.height}",
                ["scriptedPlayers"] = ScriptedPlayers.List.Count,
            };
            if (!Game.HasWorld)
            {
                return o;
            }
            o["players"] = Game.Count<CPlayer>();
            o["day"] = Game.TryGet(out SDay day) ? day.Day : -1;
            o["isDay"] = Game.Has<SIsDayTime>();
            o["isNight"] = Game.Has<SIsNightTime>();
            o["gameOver"] = Game.Has<SGameOver>();
            o["practice"] = Game.Has<SPracticeMode>();
            if (Game.TryGet(out STime time))
            {
                o["time"] = Values.ToJson(time);
            }
            if (Game.TryGet(out SGameTime gameTime))
            {
                o["gameTime"] = Values.ToJson(gameTime);
            }
            if (Game.TryGet(out SMoney money))
            {
                o["money"] = money.Amount;
            }
            if (Game.TryGet(out SLoadoutStatus loadout))
            {
                o["loadout"] = loadout.Required.ToString();
            }
            if (Game.TryGet(out SSelectedLocation location))
            {
                o["saveSlot"] = location.Valid ? location.Selected.Slot : -1;
            }
            // The run's dish (BeginRestaurant puts SRunHeat { Dish } on the layout, which becomes the run's SLayout).
            if (Game.TryGet(out SRunHeat heat))
            {
                o["runDish"] = heat.Dish;
                o["runDishName"] = Game.GdoName(heat.Dish);
                o["heat"] = heat.Level;
            }
            o["popupsOpen"] = Game.Count<CPopup>();
            if (Game.TryGet(out SStartDayWarnings warnings))
            {
                o["startDayWarnings"] = Values.ToJson(warnings);
            }
            return o;
        }

        public static JArray Players()
        {
            JArray arr = new JArray();
            if (!Game.HasWorld)
            {
                return arr;
            }
            EntityManager em = Game.EM;
            List<Entity> players = Game.All(ComponentType.ReadOnly<CPlayer>());
            players.Sort((a, b) => em.GetComponentData<CPlayer>(a).Index.CompareTo(em.GetComponentData<CPlayer>(b).Index));
            foreach (Entity e in players)
            {
                CPlayer p = em.GetComponentData<CPlayer>(e);
                int scripted = ScriptedPlayers.List.FindIndex(s => s.Id == p.ID);
                JObject o = new JObject
                {
                    ["entity"] = Values.ToJson(e),
                    ["id"] = p.ID,
                    ["index"] = p.Index,
                    ["inputSource"] = p.InputSource,
                    ["scripted"] = scripted,
                    ["kind"] = scripted >= 0 ? ScriptedPlayers.List[scripted].Kind : "real",
                };
                if (em.HasComponent<CPosition>(e))
                {
                    CPosition pos = em.GetComponentData<CPosition>(e);
                    o["pos"] = Values.Vec(pos.Position);
                    o["tile"] = new JArray(Mathf.RoundToInt(pos.Position.x), Mathf.RoundToInt(pos.Position.z));
                }
                if (em.HasComponent<CItemHolder>(e))
                {
                    // An item, or (prep) a carried appliance; null when empty.
                    o["held"] = Held.Describe(e);
                }
                if (em.HasComponent<CInputData>(e))
                {
                    o["input"] = Values.ToJson(em.GetComponentData<CInputData>(e).State.Movement);
                }
                arr.Add(o);
            }
            return arr;
        }

        public static JArray Appliances(int limit)
        {
            JArray arr = new JArray();
            if (!Game.HasWorld)
            {
                return arr;
            }
            EntityManager em = Game.EM;
            foreach (Entity e in Game.All(ComponentType.ReadOnly<CAppliance>(), ComponentType.ReadOnly<CPosition>()))
            {
                if (arr.Count >= limit)
                {
                    break;
                }
                int id = em.GetComponentData<CAppliance>(e).ID;
                Vector3 pos = em.GetComponentData<CPosition>(e).Position;
                arr.Add(new JObject
                {
                    ["entity"] = Values.ToJson(e),
                    ["id"] = id,
                    ["name"] = Game.GdoName(id),
                    ["pos"] = Values.Vec(pos),
                });
            }
            return arr;
        }

        // Entities matching all/any/none component type names (resolved by reflection, so mod types work), with
        // every component in "all" (plus "include") serialized.
        public static JObject Entities(JObject args, out string error)
        {
            error = null;
            if (!Game.HasWorld)
            {
                error = "no game world";
                return null;
            }
            List<Type> all = Resolve(args["all"], ref error);
            List<Type> any = Resolve(args["any"], ref error);
            List<Type> none = Resolve(args["none"], ref error);
            List<Type> include = Resolve(args["include"], ref error);
            if (error != null)
            {
                return null;
            }
            if (all.Count == 0 && any.Count == 0)
            {
                error = "give at least one type in 'all' or 'any'";
                return null;
            }
            int limit = args.Value<int?>("limit") ?? 100;
            EntityQueryDesc desc = new EntityQueryDesc
            {
                All = all.Select(t => ComponentType.ReadOnly(t)).ToArray(),
                Any = any.Select(t => ComponentType.ReadOnly(t)).ToArray(),
                None = none.Select(t => ComponentType.ReadOnly(t)).ToArray(),
            };
            EntityManager em = Game.EM;
            JArray arr = new JArray();
            // where: {"CFtfTruck.Index": 1, ...} keeps entities whose serialized component field equals the value.
            JObject where = args["where"] as JObject;
            int count = 0;
            using (EntityQuery q = em.CreateEntityQuery(desc))
            using (Unity.Collections.NativeArray<Entity> entities = q.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                IEnumerable<Type> show = all.Concat(any).Concat(include).Distinct().ToList();
                foreach (Entity e in entities)
                {
                    JObject o = new JObject { ["entity"] = Values.ToJson(e) };
                    foreach (Type t in show)
                    {
                        if (em.HasComponent(e, ComponentType.ReadOnly(t)))
                        {
                            o[t.Name] = Read(em, e, t);
                        }
                    }
                    if (em.HasComponent<CPosition>(e))
                    {
                        o["pos"] = Values.Vec(em.GetComponentData<CPosition>(e).Position);
                    }
                    if (where != null && where.Properties().Any(p => !string.Equals(o.SelectToken(p.Name)?.ToString(), p.Value.ToString(), StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }
                    count++;
                    if (arr.Count < limit)
                    {
                        arr.Add(o);
                    }
                }
            }
            return new JObject { ["count"] = count, ["entities"] = arr };
        }

        private static List<Type> Resolve(JToken names, ref string error)
        {
            List<Type> result = new List<Type>();
            if (names == null)
            {
                return result;
            }
            IEnumerable<string> list = names.Type == JTokenType.Array ? names.Values<string>() : new[] { names.Value<string>() };
            foreach (string name in list)
            {
                Type t = Game.FindComponentType(name);
                if (t == null)
                {
                    error = $"unknown component type '{name}'";
                }
                else
                {
                    result.Add(t);
                }
            }
            return result;
        }

        private static readonly MethodInfo GetData = typeof(EntityManager).GetMethods()
            .First(m => m.Name == "GetComponentData" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);

        private static readonly MethodInfo GetBuffer = typeof(EntityManager).GetMethods()
            .First(m => m.Name == "GetBuffer" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);

        private static JToken Read(EntityManager em, Entity e, Type t)
        {
            try
            {
                if (typeof(IBufferElementData).IsAssignableFrom(t))
                {
                    object buffer = GetBuffer.MakeGenericMethod(t).Invoke(em, new object[] { e });
                    JArray items = new JArray();
                    int length = (int)buffer.GetType().GetProperty("Length").GetValue(buffer);
                    PropertyInfo indexer = buffer.GetType().GetProperty("Item");
                    for (int i = 0; i < length && i < 64; i++)
                    {
                        items.Add(Values.ToJson(indexer.GetValue(buffer, new object[] { i })));
                    }
                    return items;
                }
                if (Game.IsZeroSized(t))
                {
                    return true;
                }
                return Values.ToJson(GetData.MakeGenericMethod(t).Invoke(em, new object[] { e }));
            }
            catch (TargetInvocationException ex)
            {
                return "unreadable: " + ex.InnerException?.Message;
            }
            catch (ArgumentException ex)
            {
                return "unreadable: " + ex.Message;
            }
        }

        // Non-fatal helper for callers that want a list as text.
        public static string Join(IEnumerable items) => string.Join(", ", items.Cast<object>());
    }
}
