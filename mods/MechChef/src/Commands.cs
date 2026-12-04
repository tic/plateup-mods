using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Kitchen;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using UnityEngine;

namespace MechChef
{
    // Outcome of a command. Immediate commands return Done; waiting commands return a Poll delegate that Tick calls
    // every frame until it reports Done or the command's timeout passes.
    internal sealed class Result
    {
        public bool Done;
        public bool Ok;
        public JToken Data;
        public string Error;
        public Func<Result> Poll;
        // Called once when the command ends by timeout, to clean up and describe the state it was waiting in.
        public Func<JToken> OnTimeout;

        public static Result Success(JToken data = null) => new Result { Done = true, Ok = true, Data = data };

        public static Result Fail(string error, JToken data = null) => new Result { Done = true, Ok = false, Error = error, Data = data };

        public static Result Wait(Func<Result> poll, Func<JToken> onTimeout = null) => new Result { Poll = poll, OnTimeout = onTimeout };

        public static readonly Result Pending = new Result();
    }

    // Command dispatcher. Runs on the main thread from Harness.Tick, one command at a time, in arrival order.
    internal sealed partial class Commands
    {
        private readonly ConcurrentQueue<PendingCommand> _queue = new ConcurrentQueue<PendingCommand>();
        private readonly Dictionary<string, Func<JObject, Result>> _handlers = new Dictionary<string, Func<JObject, Result>>();

        private PendingCommand _current;
        private Result _currentResult;
        private float _deadline;
        private int _logMark;
        private bool _quitRequested;

        public Commands()
        {
            _handlers["status"] = Status;
            _handlers["ping"] = _ => Result.Success("pong");
            _handlers["log_mark"] = LogMark;
            _handlers["log"] = Log;
            _handlers["wait_log"] = WaitLog;
            _handlers["wait_scene"] = WaitScene;
            _handlers["wait_frames"] = WaitFrames;
            _handlers["wait_seconds"] = WaitSeconds;
            _handlers["wait_entities"] = WaitEntities;
            _handlers["new_game"] = NewGame;
            _handlers["set_pref"] = SetPref;
            _handlers["prefs"] = a => Result.Success(Prefs.List(a.Value<string>("mod")));
            _handlers["add_player"] = AddPlayer;
            _handlers["remove_player"] = RemovePlayer;
            _handlers["teleport"] = Teleport;
            _handlers["move"] = Move;
            _handlers["walk_to"] = WalkTo;
            _handlers["button"] = Button;
            _handlers["start_run"] = StartRun;
            _handlers["start_day"] = StartDay;
            _handlers["end_day"] = EndDay;
            _handlers["restart_day"] = RestartDay;
            _handlers["time"] = TimeCommand;
            _handlers["singleton"] = SingletonCommand;
            _handlers["dump"] = DumpCommand;
            _handlers["screenshot"] = Screenshot;
            _handlers["call"] = Call;
            _handlers["inspect_player"] = InspectPlayer;
            _handlers["interact"] = Interact;
            _handlers["create_item"] = CreateItem;
            _handlers["wait_until"] = WaitUntil;
            _handlers["open_parcels"] = OpenParcels;
            _handlers["set_game_pref"] = SetGamePref;
            _handlers["get_game_pref"] = GetGamePref;
            _handlers["scene_transition"] = SceneTransition;
            _handlers["ready_up"] = ReadyUp;
            _handlers["save_slots"] = SaveSlots;
            _handlers["quit"] = Quit;
            _handlers["overlay"] = Overlay.Command;
            RegisterApplianceCommands();
        }

        public PendingCommand Enqueue(JObject request)
        {
            PendingCommand p = new PendingCommand { Request = request };
            _queue.Enqueue(p);
            return p;
        }

        public void Tick()
        {
            ScriptedPlayers.Tick();
            if (_quitRequested)
            {
                _quitRequested = false;
                Debug.Log($"{Harness.Prefix} Quitting on request");
                Harness.Shutdown();
                Application.Quit(0);
                return;
            }
            if (_current == null && _queue.TryDequeue(out PendingCommand next))
            {
                Begin(next);
            }
            if (_current != null && _currentResult != null && !_currentResult.Done)
            {
                Result r;
                try
                {
                    r = _currentResult.Poll();
                }
                catch (Exception e)
                {
                    r = Result.Fail("exception: " + e);
                }
                if (r != null && r.Done)
                {
                    Finish(r);
                }
                else if (Time.realtimeSinceStartup > _deadline)
                {
                    JToken state = null;
                    try
                    {
                        state = _currentResult.OnTimeout?.Invoke();
                    }
                    catch (Exception e)
                    {
                        state = "timeout handler failed: " + e.Message;
                    }
                    Finish(Result.Fail("timeout", state));
                }
            }
        }

        private void Begin(PendingCommand p)
        {
            _current = p;
            string name = p.Request.Value<string>("cmd") ?? "";
            float timeout = p.Request.Value<float?>("timeout") ?? 30f;
            _deadline = Time.realtimeSinceStartup + timeout;
            Debug.Log($"{Harness.Prefix} cmd {name}");
            Result r;
            if (!_handlers.TryGetValue(name, out Func<JObject, Result> handler))
            {
                r = Result.Fail($"unknown command '{name}'. Known: {string.Join(", ", _handlers.Keys)}");
            }
            else
            {
                try
                {
                    r = handler(p.Request);
                }
                catch (Exception e)
                {
                    r = Result.Fail("exception: " + e);
                }
            }
            if (r.Done)
            {
                Finish(r);
            }
            else
            {
                _currentResult = r;
            }
        }

        private void Finish(Result r)
        {
            JObject response = new JObject
            {
                ["id"] = _current.Request["id"],
                ["cmd"] = _current.Request["cmd"],
                ["ok"] = r.Ok,
                ["frame"] = Harness.Frame,
                ["realtime"] = Math.Round(Time.realtimeSinceStartup, 2),
                ["scene"] = GameInfo.CurrentScene.ToString(),
            };
            if (r.Data != null)
            {
                response["data"] = r.Data;
            }
            if (!r.Ok)
            {
                response["error"] = r.Error;
                Debug.Log($"{Harness.Prefix} cmd {_current.Request.Value<string>("cmd")} failed: {r.Error}");
            }
            _current.Response = response;
            _current.Done.Set();
            _current = null;
            _currentResult = null;
        }

        // ---- helpers ------------------------------------------------------------------------------------------------

        private static Vector3 ReadPosition(JToken token)
        {
            JArray a = (JArray)token;
            if (a.Count == 2)
            {
                return new Vector3((float)a[0], 0f, (float)a[1]);
            }
            return new Vector3((float)a[0], (float)a[1], (float)a[2]);
        }

        private static ScriptedPlayer Player(JObject a, out Result error)
        {
            int index = a.Value<int?>("player") ?? 0;
            ScriptedPlayer sp = ScriptedPlayers.Get(index);
            error = sp == null ? Result.Fail($"no scripted player {index} (have {ScriptedPlayers.List.Count})") : null;
            return sp;
        }

        private static JObject PlayerState(ScriptedPlayer sp)
        {
            JObject o = new JObject { ["id"] = sp.Id, ["kind"] = sp.Kind };
            if (ScriptedPlayers.TryGetPosition(sp, out Vector3 pos))
            {
                o["pos"] = Values.Vec(pos);
            }
            if (ScriptedPlayers.TryGetEntity(sp, out Entity pe))
            {
                o["held"] = Held.Describe(pe);
            }
            return o;
        }

        // ---- status and log -----------------------------------------------------------------------------------------

        private Result Status(JObject a)
        {
            JObject o = Dump.Scene();
            o["ready"] = Harness.Ready;
            o["logMark"] = _logMark;
            List<Harness.LogLine> lines = Harness.LogSince(_logMark);
            List<Harness.LogLine> errors = lines.Where(Harness.IsError).ToList();
            o["errorsSinceMark"] = errors.Count;
            o["lastErrors"] = new JArray(errors.Skip(Math.Max(0, errors.Count - 5)).Select(l => Truncate(l.Text, 600)));
            o["harnessVersion"] = Mod.MOD_VERSION;
            return Result.Success(o);
        }

        private Result LogMark(JObject a)
        {
            _logMark = Harness.LogCount;
            return Result.Success(new JObject { ["mark"] = _logMark });
        }

        private Result Log(JObject a)
        {
            int since = a.Value<int?>("since") ?? _logMark;
            string match = a.Value<string>("match");
            bool errorsOnly = a.Value<bool?>("errors") ?? false;
            int limit = a.Value<int?>("limit") ?? 200;
            Regex re = match == null ? null : new Regex(match);
            JArray arr = new JArray();
            foreach (Harness.LogLine l in Harness.LogSince(since))
            {
                if ((errorsOnly && !Harness.IsError(l)) || (re != null && !re.IsMatch(l.Text)))
                {
                    continue;
                }
                arr.Add(new JObject { ["i"] = l.Index, ["type"] = l.Type.ToString(), ["text"] = Truncate(l.Text, 2000) });
                if (arr.Count >= limit)
                {
                    break;
                }
            }
            return Result.Success(new JObject { ["count"] = arr.Count, ["lines"] = arr });
        }

        private Result WaitLog(JObject a)
        {
            string match = a.Value<string>("match");
            if (match == null)
            {
                return Result.Fail("wait_log needs 'match' (a regex)");
            }
            Regex re = new Regex(match);
            int since = a.Value<int?>("since") ?? _logMark;
            return Result.Wait(() =>
            {
                List<Harness.LogLine> lines = Harness.LogSince(since);
                foreach (Harness.LogLine l in lines)
                {
                    Match m = re.Match(l.Text);
                    if (m.Success)
                    {
                        JArray groups = new JArray(m.Groups.Cast<Group>().Skip(1).Select(g => g.Value));
                        return Result.Success(new JObject { ["i"] = l.Index, ["text"] = Truncate(l.Text, 2000), ["groups"] = groups });
                    }
                }
                since += lines.Count;
                return Result.Pending;
            });
        }

        private static string Truncate(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, n) + "...";

        // ---- waits --------------------------------------------------------------------------------------------------

        private Result WaitScene(JObject a)
        {
            string scene = a.Value<string>("scene");
            if (!Enum.TryParse(scene, true, out SceneType target))
            {
                return Result.Fail($"unknown scene '{scene}' ({string.Join(", ", Enum.GetNames(typeof(SceneType)))})");
            }
            int stable = 0;
            int needed = a.Value<int?>("stableFrames") ?? 30;
            return Result.Wait(() =>
            {
                bool there = Game.HasWorld && GameInfo.CurrentScene == target && !Game.Has<SPerformSceneTransition>();
                stable = there ? stable + 1 : 0;
                return stable >= needed ? Result.Success(Dump.Scene()) : Result.Pending;
            }, () => Dump.Scene());
        }

        private Result WaitFrames(JObject a)
        {
            int until = Harness.Frame + (a.Value<int?>("n") ?? 1);
            return Result.Wait(() => Harness.Frame >= until ? Result.Success(new JObject { ["frame"] = Harness.Frame }) : Result.Pending);
        }

        // Real time. Prefer waiting on state or log lines; this exists for "let it run a bit" steps.
        private Result WaitSeconds(JObject a)
        {
            float start = Time.realtimeSinceStartup;
            float startGame = Game.GameTotalTime();
            int startFrame = Harness.Frame;
            float until = start + (a.Value<float?>("seconds") ?? 1f);
            return Result.Wait(() => Time.realtimeSinceStartup >= until
                ? Result.Success(new JObject
                {
                    ["frames"] = Harness.Frame - startFrame,
                    ["realSeconds"] = Math.Round(Time.realtimeSinceStartup - start, 2),
                    ["gameSeconds"] = Math.Round(Game.GameTotalTime() - startGame, 2),
                })
                : Result.Pending);
        }

        private Result WaitEntities(JObject a)
        {
            // min defaults to 1, or to 0 when only max is given (so "max": 0 means "wait until none remain").
            int min = a.Value<int?>("min") ?? (a["max"] != null ? 0 : 1);
            int max = a.Value<int?>("max") ?? int.MaxValue;
            JObject last = null;
            return Result.Wait(() =>
            {
                JObject found = Dump.Entities(a, out string error);
                if (error != null && error != "no game world")
                {
                    return Result.Fail(error);
                }
                last = found;
                int count = found?.Value<int>("count") ?? 0;
                return found != null && count >= min && count <= max ? Result.Success(found) : Result.Pending;
            }, () => last);
        }

        // ---- session ------------------------------------------------------------------------------------------------

        // Same call as the main menu's Singleplayer/Multiplayer buttons, minus the menu: builds a fresh world and
        // transitions to HQ. Also works as "reset" from anywhere (disposes the current world). No players are retained;
        // add scripted players afterwards.
        private Result NewGame(JObject a)
        {
            if (!Harness.Ready)
            {
                return Result.Fail("game not ready yet (wait for status.ready)");
            }
            bool networked = a.Value<bool?>("networked") ?? false;
            ScriptedPlayers.List.Clear();
            HideMainMenuBackground();
            // New-recipe popups pause the game in the restaurant (StartNewDay won't run while paused) and cover
            // screenshots. Vanilla has an option for exactly this; the runner restores the preference file afterwards.
            if (!(a.Value<bool?>("recipePopups") ?? false))
            {
                Preferences.Set(Pref.SkipNewRecipePopups, true);
            }
            _logMark = Harness.LogCount;
            World before = Game.World;
            Session.CreateGame(allow_networking: networked, retain_players: false);
            return Result.Wait(() => Game.World != null && Game.World != before
                ? Result.Success(new JObject { ["networked"] = networked, ["logMark"] = _logMark })
                : Result.Pending);
        }

        // The menu's own Singleplayer path hides its scrolling background before starting the game. Best effort.
        private static void HideMainMenuBackground()
        {
            MainMenuView menu = UnityEngine.Object.FindObjectOfType<MainMenuView>();
            if (menu == null)
            {
                return;
            }
            FieldInfo field = typeof(MainMenuView).GetField("Background", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(menu) is Component background && background != null)
            {
                background.gameObject.SetActive(false);
            }
        }

        private Result SetPref(JObject a)
        {
            string mod = a.Value<string>("mod");
            string key = a.Value<string>("key");
            JToken value = a["value"];
            if (mod == null || key == null || value == null)
            {
                return Result.Fail("set_pref needs mod, key, value");
            }
            string error = Prefs.Set(mod, key, value);
            return error == null ? Result.Success(Prefs.List(mod)) : Result.Fail(error, new JArray(Prefs.ModIds()));
        }

        private Result Quit(JObject a)
        {
            _quitRequested = true;
            return Result.Success("quitting");
        }

        // save_slots: what the game's run slots hold (Persistence.FullWorld.All(), the list HQ's CreateLocationsRoom shows):
        // per slot its SaveState, the saved SDay (-1 if none) and entity count, plus a "signature" string to compare two
        // calls. Read-only; each slot is loaded into a temporary world.
        private Result SaveSlots(JObject a)
        {
            var slots = new JArray();
            var signature = new List<string>();
            int slot = 0;
            foreach ((World world, SaveState state) in Persistence.FullWorld.All())
            {
                slot++;
                int day = -1;
                int count = 0;
                if (state == SaveState.Loaded)
                {
                    using (EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SDay>()))
                    {
                        day = q.CalculateEntityCount() == 1 ? q.GetSingleton<SDay>().Day : -1;
                    }
                    count = world.EntityManager.Debug.EntityCount;
                }
                slots.Add(new JObject { ["slot"] = slot, ["state"] = state.ToString(), ["day"] = day, ["entities"] = count });
                signature.Add($"{slot}:{state}:{day}:{count}");
            }
            return Result.Success(new JObject { ["slots"] = slots, ["signature"] = string.Join(",", signature) });
        }

        // ---- players ------------------------------------------------------------------------------------------------

        private Result AddPlayer(JObject a)
        {
            string kind = a.Value<string>("kind") ?? "dummy";
            if (kind != "dummy" && kind != "local")
            {
                return Result.Fail("kind must be 'dummy' or 'local'");
            }
            int count = a.Value<int?>("count") ?? 1;
            int before = ScriptedPlayers.List.Count;
            for (int i = 0; i < count; i++)
            {
                string error = ScriptedPlayers.Add(kind, a.Value<int?>("playerId"));
                if (error != null)
                {
                    return Result.Fail(error);
                }
            }
            // Wait until every new player has an entity.
            return Result.Wait(() =>
            {
                for (int i = before; i < ScriptedPlayers.List.Count; i++)
                {
                    if (!ScriptedPlayers.TryGetEntity(ScriptedPlayers.List[i], out _))
                    {
                        return Result.Pending;
                    }
                }
                return Result.Success(Dump.Players());
            }, () => Dump.Players());
        }

        private Result RemovePlayer(JObject a)
        {
            string error = ScriptedPlayers.Remove(a.Value<int?>("player") ?? ScriptedPlayers.List.Count - 1);
            return error == null ? Result.Success(Dump.Players()) : Result.Fail(error);
        }

        private Result Teleport(JObject a)
        {
            ScriptedPlayer sp = Player(a, out Result error);
            if (sp == null)
            {
                return error;
            }
            if (a["pos"] == null)
            {
                return Result.Fail("teleport needs pos [x, z] or [x, y, z]");
            }
            if (!ScriptedPlayers.TryGetEntity(sp, out _))
            {
                return Result.Fail("player has no entity yet");
            }
            ScriptedPlayers.Teleport(sp, ReadPosition(a["pos"]));
            int until = Harness.Frame + 2;
            return Result.Wait(() => Harness.Frame >= until ? Result.Success(PlayerState(sp)) : Result.Pending);
        }

        // Timed move: world direction [x, z] (converted to camera-relative input every frame), or raw stick input
        // "input": [x, y]. Answers when the time is up with the distance actually travelled.
        private Result Move(JObject a)
        {
            ScriptedPlayer sp = Player(a, out Result error);
            if (sp == null)
            {
                return error;
            }
            float seconds = a.Value<float?>("seconds") ?? 1f;
            ScriptedPlayers.TryGetPosition(sp, out Vector3 start);
            if (a["dir"] is JArray dir)
            {
                sp.WorldDirection = new Vector3((float)dir[0], 0f, (float)dir[1]);
            }
            else if (a["input"] is JArray input)
            {
                sp.WorldDirection = Vector3.zero;
                sp.Movement = new Vector2((float)input[0], (float)input[1]);
            }
            else
            {
                return Result.Fail("move needs dir [x, z] or input [x, y]");
            }
            sp.WalkTarget = null;
            sp.MoveUntil = Time.realtimeSinceStartup + seconds;
            if (a.Value<bool?>("async") ?? false)
            {
                // Return now and keep moving; lets a script inspect the player while it walks.
                return Result.Success(PlayerState(sp));
            }
            float until = sp.MoveUntil + 0.2f;
            return Result.Wait(() =>
            {
                if (Time.realtimeSinceStartup < until)
                {
                    return Result.Pending;
                }
                JObject o = PlayerState(sp);
                if (ScriptedPlayers.TryGetPosition(sp, out Vector3 end))
                {
                    o["moved"] = Math.Round(Vector3.Distance(Flat(start), Flat(end)), 3);
                    o["start"] = Values.Vec(start);
                }
                return Result.Success(o);
            });
        }

        // Walks toward a world point, steering every frame. Succeeds with reached=true, or reached=false when the player
        // stops making progress (blocked) - both are answers, not errors. Times out only if neither happens.
        private Result WalkTo(JObject a)
        {
            ScriptedPlayer sp = Player(a, out Result error);
            if (sp == null)
            {
                return error;
            }
            if (a["pos"] == null)
            {
                return Result.Fail("walk_to needs pos [x, z]");
            }
            Vector3 target = ReadPosition(a["pos"]);
            float tolerance = a.Value<float?>("tolerance") ?? 0.35f;
            float stuckSeconds = a.Value<float?>("stuck") ?? 1.5f;
            if (!ScriptedPlayers.TryGetPosition(sp, out Vector3 start))
            {
                return Result.Fail("player has no position yet");
            }
            sp.WalkTarget = target;
            float bestDistance = Vector3.Distance(Flat(start), Flat(target));
            float lastProgress = Time.realtimeSinceStartup;
            // Per-frame samples (time, flat position) for the pace figures: seconds, path, avgSpeed and slowSpeed (the
            // slowest 0.3 s stretch after the first 0.3 s, which is acceleration), so a test can catch a slowdown that
            // still arrives.
            var times = new List<float> { Time.realtimeSinceStartup };
            var points = new List<Vector3> { Flat(start) };
            Result Answer(bool reached, Vector3 end)
            {
                sp.WalkTarget = null;
                JObject o = PlayerState(sp);
                float seconds = times[times.Count - 1] - times[0];
                float path = 0f;
                for (int i = 1; i < points.Count; i++)
                {
                    path += Vector3.Distance(points[i - 1], points[i]);
                }
                float slow = -1f;
                for (int i = 0, j = 0; i < times.Count; i++)
                {
                    if (times[i] - times[0] < 0.3f)
                    {
                        continue;
                    }
                    j = Math.Max(j, i);
                    while (j < times.Count && times[j] - times[i] < 0.3f)
                    {
                        j++;
                    }
                    if (j >= times.Count)
                    {
                        break;
                    }
                    float v = Vector3.Distance(points[i], points[j]) / (times[j] - times[i]);
                    slow = slow < 0f || v < slow ? v : slow;
                }
                // A walk too short for a full stretch after acceleration: the whole walk's pace.
                if (slow < 0f && seconds > 0f)
                {
                    slow = path / seconds;
                }
                o["seconds"] = Math.Round(seconds, 3);
                o["path"] = Math.Round(path, 3);
                o["avgSpeed"] = seconds > 0f ? Math.Round(path / seconds, 3) : 0.0;
                o["slowSpeed"] = Math.Round(slow, 3);
                o["reached"] = reached;
                o["start"] = Values.Vec(start);
                o["target"] = Values.Vec(target);
                o["moved"] = Math.Round(Vector3.Distance(Flat(start), Flat(end)), 3);
                o["remaining"] = Math.Round(Vector3.Distance(Flat(end), Flat(target)), 3);
                return Result.Success(o);
            }
            return Result.Wait(() =>
            {
                if (!ScriptedPlayers.TryGetPosition(sp, out Vector3 pos))
                {
                    return Result.Fail("player lost its entity");
                }
                times.Add(Time.realtimeSinceStartup);
                points.Add(Flat(pos));
                float d = Vector3.Distance(Flat(pos), Flat(target));
                if (d <= tolerance)
                {
                    return Answer(true, pos);
                }
                if (d < bestDistance - 0.05f)
                {
                    bestDistance = d;
                    lastProgress = Time.realtimeSinceStartup;
                }
                return Time.realtimeSinceStartup - lastProgress > stuckSeconds ? Answer(false, pos) : Result.Pending;
            }, () =>
            {
                sp.WalkTarget = null;
                return PlayerState(sp);
            });
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private Result Button(JObject a)
        {
            ScriptedPlayer sp = Player(a, out Result error);
            if (sp == null)
            {
                return error;
            }
            string button = a.Value<string>("button") ?? "act";
            string[] known = { "act", "grab", "secondary1", "secondary2", "stop" };
            if (!known.Contains(button))
            {
                return Result.Fail($"button must be one of {string.Join(", ", known)}");
            }
            string action = a.Value<string>("action") ?? "tap";
            float seconds = a.Value<float?>("seconds") ?? 0f;
            switch (action)
            {
                case "tap":
                    ScriptedPlayers.Press(sp, button, 0f);
                    break;
                case "hold":
                    ScriptedPlayers.Press(sp, button, seconds);
                    break;
                case "press":
                    ScriptedPlayers.Press(sp, button, -1f);
                    return Result.Success(PlayerState(sp));
                case "release":
                    ScriptedPlayers.Release(sp, button);
                    break;
                default:
                    return Result.Fail("action must be tap, hold, press or release");
            }
            float until = Time.realtimeSinceStartup + seconds + 0.1f;
            int frameUntil = Harness.Frame + 3;
            return Result.Wait(() => Time.realtimeSinceStartup >= until && Harness.Frame >= frameUntil ? Result.Success(PlayerState(sp)) : Result.Pending);
        }

        // ---- dump, screenshot, hooks --------------------------------------------------------------------------------

        private Result DumpCommand(JObject a)
        {
            string what = a.Value<string>("what") ?? "scene";
            switch (what)
            {
                case "scene":
                    return Result.Success(Dump.Scene());
                case "players":
                    return Result.Success(new JObject { ["players"] = Dump.Players() });
                case "appliances":
                    return Result.Success(new JObject { ["appliances"] = Dump.Appliances(a.Value<int?>("limit") ?? 500) });
                case "entities":
                    JObject found = Dump.Entities(a, out string error);
                    return error == null ? Result.Success(found) : Result.Fail(error);
                case "prefs":
                    return Result.Success(Prefs.List(a.Value<string>("mod")));
                default:
                    return Result.Fail("what must be scene, players, appliances, entities or prefs");
            }
        }

        private Result Screenshot(JObject a)
        {
            string name = a.Value<string>("file") ?? a.Value<string>("name") ?? $"shot-{Harness.Frame}";
            string method = a.Value<string>("method") ?? "screen";
            if (method != "screen" && method != "camera" && method != "both")
            {
                return Result.Fail("method must be screen, camera or both");
            }
            // The progress overlay stays out of screenshots unless the step asks for it.
            CaptureJob job = Capture.Start(name, method, a.Value<bool?>("overlay") ?? false);
            float fallbackAt = Time.realtimeSinceStartup + (a.Value<float?>("endOfFrameWait") ?? 5f);
            return Result.Wait(() =>
            {
                if (job.Done)
                {
                    return Result.Success(job.Result);
                }
                if (Time.realtimeSinceStartup < fallbackAt)
                {
                    return Result.Pending;
                }
                // End of frame never came. Report that, and try rendering the cameras directly.
                Overlay.Suppressed = false;
                JObject r = new JObject { ["endOfFrame"] = false, ["direct"] = Capture.CameraNow(name) };
                return Result.Success(r);
            });
        }

        // Calls a public static method by type and method name, so a mod can expose test hooks (e.g. a TestHooks class)
        // without referencing the harness. Arguments are converted from JSON to the parameter types. The return value
        // is serialized like component data.
        private Result Call(JObject a)
        {
            string typeName = a.Value<string>("type");
            string methodName = a.Value<string>("method");
            Type type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(asm => asm.GetType(typeName ?? "", false))
                .FirstOrDefault(t => t != null);
            if (type == null)
            {
                return Result.Fail($"type '{typeName}' not found");
            }
            JArray args = a["args"] as JArray ?? new JArray();
            MethodInfo method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == methodName && m.GetParameters().Length == args.Count);
            if (method == null)
            {
                return Result.Fail($"no public static {typeName}.{methodName} with {args.Count} parameters");
            }
            object[] values = method.GetParameters().Select((p, i) => args[i].ToObject(p.ParameterType)).ToArray();
            object result = method.Invoke(null, values);
            return Result.Success(result is JToken token ? token : Values.ToJson(result));
        }
    }
}
