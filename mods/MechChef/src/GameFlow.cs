using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenData;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using UnityEngine;

namespace MechChef
{
    // What a player (or any holder) is holding: an item (CItem) or, in prep, a carried appliance (CAppliance, tagged
    // CHeldAppliance). null when empty.
    internal static class Held
    {
        public static JToken Describe(Entity holder)
        {
            EntityManager em = Game.EM;
            if (holder == Entity.Null || !em.Exists(holder) || !em.HasComponent<CItemHolder>(holder))
            {
                return JValue.CreateNull();
            }
            Entity held = em.GetComponentData<CItemHolder>(holder).HeldItem;
            if (held == Entity.Null || !em.Exists(held))
            {
                return JValue.CreateNull();
            }
            JObject o = new JObject { ["entity"] = Values.ToJson(held) };
            if (em.HasComponent<CItem>(held))
            {
                CItem item = em.GetComponentData<CItem>(held);
                o["kind"] = "item";
                o["id"] = item.ID;
                o["name"] = Game.GdoName(item.ID);
                if (item.Items.Count > 1)
                {
                    o["components"] = Values.ToJson(item.Items);
                }
            }
            else if (em.HasComponent<CAppliance>(held))
            {
                int id = em.GetComponentData<CAppliance>(held).ID;
                o["kind"] = "appliance";
                o["id"] = id;
                o["name"] = Game.GdoName(id);
            }
            else
            {
                o["kind"] = "other";
            }
            return o;
        }
    }

    internal sealed partial class Commands
    {
        // ---- vanilla game preferences (Kitchen.Preferences, keyed by the static Pref fields) ----------------------
        // On PC these live in the registry (Unity PlayerPrefs: HKCU\Software\It's Happening\PlateUp), not in the
        // save folder; the runner exports and re-imports that key around every run.

        private static bool TryFindPref(string name, out Pref pref, out object preference, out Type valueType, out string error)
        {
            pref = default;
            preference = null;
            valueType = null;
            error = null;
            FieldInfo field = typeof(Pref).GetFields(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(f => f.FieldType == typeof(Pref) && string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
            if (field == null)
            {
                error = $"no Pref named '{name}'";
                return false;
            }
            pref = (Pref)field.GetValue(null);
            if (!(typeof(Preferences).GetField("PreferenceMap", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is IDictionary map) || !map.Contains(pref))
            {
                error = $"preference '{name}' is not registered";
                return false;
            }
            preference = map[pref];
            for (Type t = preference.GetType(); t != null; t = t.BaseType)
            {
                if (t.IsGenericType && t.GetGenericTypeDefinition().Name.StartsWith("Preference", StringComparison.Ordinal))
                {
                    valueType = t.GetGenericArguments()[0];
                    break;
                }
            }
            if (valueType == null)
            {
                error = $"can't tell the value type of '{name}'";
                return false;
            }
            return true;
        }

        private static JObject DescribePref(string key, object preference, Type valueType)
        {
            object value = preference.GetType().GetProperty("Value")?.GetValue(preference);
            return new JObject { ["key"] = key, ["type"] = valueType.Name, ["value"] = Values.ToJson(value) };
        }

        private Result GetGamePref(JObject a)
        {
            string key = a.Value<string>("key");
            if (key == null)
            {
                string[] names = typeof(Pref).GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(f => f.FieldType == typeof(Pref)).Select(f => f.Name).ToArray();
                return Result.Success(new JObject { ["keys"] = new JArray(names) });
            }
            return TryFindPref(key, out _, out object preference, out Type valueType, out string error)
                ? Result.Success(DescribePref(key, preference, valueType))
                : Result.Fail(error);
        }

        private Result SetGamePref(JObject a)
        {
            string key = a.Value<string>("key");
            JToken value = a["value"];
            if (key == null || value == null)
            {
                return Result.Fail("set_game_pref needs key and value");
            }
            if (!TryFindPref(key, out Pref pref, out object preference, out Type valueType, out string error))
            {
                return Result.Fail(error);
            }
            object converted;
            try
            {
                converted = value.ToObject(valueType);
            }
            catch (Exception e)
            {
                return Result.Fail($"'{key}' takes a {valueType.Name}: {e.Message}");
            }
            typeof(Preferences).GetMethod("Set").MakeGenericMethod(valueType).Invoke(null, new[] { (object)pref, converted });
            return Result.Success(DescribePref(key, preference, valueType));
        }

        // ---- scene transition -------------------------------------------------------------------------------------

        // scene_transition {scene, save?}: the game's own transition (SPerformSceneTransition, what
        // TransitionUtilities.StartTransition creates), in the same world. For Kitchen -> Franchise it first does what
        // "Quit to lobby" does before its confirmation popup (PlayerManager.HandleRequest QuitToLobby): a full save of
        // the run to its slot unless SPreventSaving or save:false. Answers once the target scene has settled.
        private Result SceneTransition(JObject a)
        {
            string scene = a.Value<string>("scene") ?? "Franchise";
            if (!Enum.TryParse(scene, true, out SceneType target))
            {
                return Result.Fail($"unknown scene '{scene}'");
            }
            if (!Game.HasWorld)
            {
                return Result.Fail("no game world");
            }
            if (!Game.IsHost)
            {
                return Result.Fail("not host");
            }
            EntityManager em = Game.EM;
            if (Game.Has<SPerformSceneTransition>())
            {
                return Result.Fail("a scene transition is already running");
            }
            JObject info = new JObject { ["from"] = GameInfo.CurrentScene.ToString(), ["to"] = target.ToString() };
            bool save = a.Value<bool?>("save") ?? true;
            if (save && GameInfo.CurrentScene == SceneType.Kitchen && target == SceneType.Franchise
                && !Game.Has<SPreventSaving>() && Game.TryGet(out SSelectedLocation location))
            {
                Persistence.FullWorld.Save(em, location.Selected.Slot);
                info["savedSlot"] = location.Selected.Slot;
            }
            Entity e = em.CreateEntity(typeof(SPerformSceneTransition), typeof(CDoNotPersist));
            em.SetComponentData(e, new SPerformSceneTransition { NextScene = target });
            World world = Game.World;
            int stable = 0;
            bool started = false;
            return Result.Wait(() =>
            {
                started |= GameInfo.CurrentScene != target || Game.Has<SPerformSceneTransition>();
                bool there = started && Game.World == world && GameInfo.CurrentScene == target && !Game.Has<SPerformSceneTransition>();
                stable = there ? stable + 1 : 0;
                if (stable < 30)
                {
                    return Result.Pending;
                }
                info["scene"] = Dump.Scene();
                info["sameWorld"] = Game.World == world;
                return Result.Success(info);
            }, () => Dump.Scene());
        }

        // ---- ready up -----------------------------------------------------------------------------------------------

        // ready_up {}: the vanilla "hold to ready" path. In prep, the start-day warning entity captures players' input
        // and StartDayWarningView toggles a player's consent when SecondaryAction1 is pressed; when every captured
        // player consents and no other warning blocks, CPlayersReadyToStart.Ready turns true and StartNewDay starts the
        // day. Each scripted player presses SecondaryAction1 once. Answers when it is day; on timeout reports the
        // start-day warnings so a test can see what blocked.
        // Options: "players" (scripted player indexes; default all) presses only for those; "until": "consent" answers
        // as soon as each of them has a checkmark, or the ready view was replaced or removed (a mod may reset it on
        // completion, e.g. RollingRivals' card reveal), instead of waiting for the day.
        private Result ReadyUp(JObject a)
        {
            List<ScriptedPlayer> targets = new List<ScriptedPlayer>();
            if (a["players"] is JArray idx)
            {
                foreach (JToken t in idx)
                {
                    ScriptedPlayer p = ScriptedPlayers.Get(t.Value<int>());
                    if (p == null)
                    {
                        return Result.Fail($"no scripted player {t}");
                    }
                    targets.Add(p);
                }
            }
            else
            {
                targets.AddRange(ScriptedPlayers.List);
            }
            string until = a.Value<string>("until") ?? "day";
            if (until != "day" && until != "consent")
            {
                return Result.Fail("until must be \"day\" or \"consent\"");
            }
            bool untilConsent = until == "consent";
            if (GameInfo.CurrentScene != SceneType.Kitchen || !Game.HasWorld)
            {
                return Result.Fail("ready_up needs a restaurant");
            }
            if (Game.Has<SIsDayTime>() && !untilConsent)
            {
                return Result.Success(Dump.Scene());
            }
            Game.TryGetEntity<SStartDayWarnings>(out Entity view0);
            // Consent toggles on each press, so only press for players the view says haven't consented yet, and only
            // once their press has had time to register (re-checked every second).
            float nextPress = 0f;
            return Result.Wait(() =>
            {
                if (Game.Has<SIsDayTime>() && !untilConsent)
                {
                    return Result.Success(Dump.Scene());
                }
                if (untilConsent)
                {
                    Game.TryGetEntity<SStartDayWarnings>(out Entity view);
                    JObject now = ReadyState();
                    bool all = targets.TrueForAll(sp => now[sp.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)] is JObject c
                        && c.Value<bool>("consent"));
                    if (all || view != view0)
                    {
                        return Result.Success(new JObject { ["consent"] = now, ["viewReplaced"] = view != view0 });
                    }
                }
                if (Time.realtimeSinceStartup >= nextPress)
                {
                    nextPress = Time.realtimeSinceStartup + 1f;
                    JObject consent = ReadyState();
                    foreach (ScriptedPlayer sp in targets)
                    {
                        string key = sp.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if (consent[key] is JObject c && c.Value<bool>("captured") && !c.Value<bool>("consent"))
                        {
                            ScriptedPlayers.Press(sp, "secondary1", 0f);
                        }
                    }
                }
                return Result.Pending;
            }, () =>
            {
                JObject s = Dump.Scene();
                if (Game.TryGetEntity<SStartDayWarnings>(out Entity w) && Game.EM.HasComponent<CPlayersReadyToStart>(w))
                {
                    s["playersReady"] = Game.EM.GetComponentData<CPlayersReadyToStart>(w).Ready;
                }
                s["consent"] = ReadyState();
                return s;
            });
        }

        // Per player ID: whether the start-day warning view captures that player's input, and whether it has
        // consented (read from StartDayWarningView's ConsentElement on this machine).
        private static JObject ReadyState()
        {
            JObject result = new JObject();
            StartDayWarningView view = UnityEngine.Object.FindObjectOfType<StartDayWarningView>();
            if (view == null)
            {
                return result;
            }
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object element = typeof(StartDayWarningView).GetField("ConsentElement", any)?.GetValue(view);
            MethodInfo getConsent = element?.GetType().GetMethod("GetConsent");
            if (!(typeof(StartDayWarningView).GetField("Data", any)?.GetValue(view) is StartDayWarningView.ViewData data) || data.Inputs == null)
            {
                return result;
            }
            foreach (PlayerInputData input in data.Inputs)
            {
                bool consent = getConsent != null && (bool)getConsent.Invoke(element, new object[] { input.PlayerID });
                result[input.PlayerID.ToString(System.Globalization.CultureInfo.InvariantCulture)] = new JObject { ["captured"] = true, ["consent"] = consent };
            }
            foreach (ScriptedPlayer sp in ScriptedPlayers.List)
            {
                string key = sp.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (result[key] == null)
                {
                    result[key] = new JObject { ["captured"] = false, ["consent"] = false };
                }
            }
            return result;
        }
    }
}
