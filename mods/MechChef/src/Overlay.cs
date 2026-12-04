using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MechChef
{
    // On-screen progress panel (IMGUI, top left) so whoever watches the window can see what the harness is testing.
    // The runner fills it with the "overlay" command before each step; the game adds the elapsed times. Nothing is
    // drawn until the first overlay command, so a client that never sends one sees the game exactly as before.
    // Screenshots hide it (Suppressed) unless the screenshot asks for it with "overlay": true.
    internal static class Overlay
    {
        private static bool _visible;
        private static string _scenario = "";
        private static int _index;
        private static int _count;
        private static int _step;
        private static int _steps;
        private static string _stepName = "";
        private static string _stepCmd = "";
        private static int _pass;
        private static int _fail;
        private static int _skip;
        private static string _lastFail = "";
        private static string _state = "";
        private static float _scenarioStart;
        private static float _stepStart;

        private static GUIStyle _text;
        private static GUIStyle _head;
        private static Texture2D _bg;

        // Set by a screenshot for the frame it captures.
        public static bool Suppressed { get; set; }

        public static Result Command(JObject a)
        {
            float now = Time.realtimeSinceStartup;
            _visible = a.Value<bool?>("show") ?? true;
            string scenario = a.Value<string>("scenario") ?? _scenario;
            int index = a.Value<int?>("index") ?? _index;
            if (scenario != _scenario || index != _index)
            {
                _scenarioStart = now;
                _lastFail = "";
            }
            _scenario = scenario;
            _index = index;
            _count = a.Value<int?>("count") ?? _count;
            int step = a.Value<int?>("step") ?? _step;
            if (step != _step)
            {
                _stepStart = now;
            }
            _step = step;
            _steps = a.Value<int?>("steps") ?? _steps;
            _stepName = a.Value<string>("name") ?? _stepName;
            _stepCmd = a.Value<string>("stepCmd") ?? _stepCmd;
            _pass = a.Value<int?>("pass") ?? _pass;
            _fail = a.Value<int?>("fail") ?? _fail;
            _skip = a.Value<int?>("skip") ?? _skip;
            _lastFail = a.Value<string>("lastFail") ?? _lastFail;
            _state = a.Value<string>("state") ?? "running";
            return Result.Success(new JObject { ["visible"] = _visible });
        }

        public static void Draw()
        {
            if (!_visible || Suppressed || Event.current.type != EventType.Repaint)
            {
                return;
            }
            float now = Time.realtimeSinceStartup;
            EnsureStyles();
            float scale = Mathf.Clamp(Screen.height / 720f, 0.75f, 2f);
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            try
            {
                string head = _count > 1
                    ? string.Format(CultureInfo.InvariantCulture, "MechChef  {0}  ({1}/{2})", _scenario, _index, _count)
                    : "MechChef  " + _scenario;
                string tally = string.Format(CultureInfo.InvariantCulture, "PASS {0}   FAIL {1}{2}   {3}  (step {4})",
                    _pass, _fail, _skip > 0 ? "   SKIP " + _skip.ToString(CultureInfo.InvariantCulture) : "",
                    Clock(now - _scenarioStart), Clock(now - _stepStart));
                string step = _state == "running"
                    ? string.Format(CultureInfo.InvariantCulture, "Step {0}/{1}: {2}", _step, _steps, _stepName)
                    : string.Format(CultureInfo.InvariantCulture, "Scenario {0}", _state);
                string cmd = _state == "running" ? "cmd: " + _stepCmd : "";
                string fail = string.IsNullOrEmpty(_lastFail) ? "" : "Last fail: " + _lastFail;

                float width = 440f;
                float line = 20f;
                int lines = 3 + (cmd.Length > 0 ? 1 : 0) + (fail.Length > 0 ? 1 : 0);
                Rect box = new Rect(8f, 8f, width, 10f + (lines * line));
                GUI.DrawTexture(box, _bg);
                float y = box.y + 5f;
                Row(head, _head, ref y, line);
                Row(step, _text, ref y, line);
                if (cmd.Length > 0)
                {
                    Row(cmd, _text, ref y, line);
                }
                Color old = GUI.contentColor;
                GUI.contentColor = _fail > 0 ? new Color(1f, 0.55f, 0.5f) : new Color(0.6f, 1f, 0.6f);
                Row(tally, _text, ref y, line);
                GUI.contentColor = new Color(1f, 0.55f, 0.5f);
                if (fail.Length > 0)
                {
                    Row(fail, _text, ref y, line);
                }
                GUI.contentColor = old;
            }
            finally
            {
                GUI.matrix = oldMatrix;
            }
        }

        private static void Row(string text, GUIStyle style, ref float y, float line)
        {
            GUI.Label(new Rect(16f, y, 424f, line + 4f), text, style);
            y += line;
        }

        private static string Clock(float seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(Math.Max(0, seconds));
            return t.TotalHours >= 1
                ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
                : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
        }

        private static void EnsureStyles()
        {
            if (_bg == null)
            {
                _bg = new Texture2D(1, 1);
                _bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.65f));
                _bg.Apply();
                UnityEngine.Object.DontDestroyOnLoad(_bg);
            }
            _text ??= new GUIStyle(GUI.skin.label) { fontSize = 14, clipping = TextClipping.Clip, wordWrap = false, normal = { textColor = Color.white } };
            _head ??= new GUIStyle(_text) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.85f, 0.4f) } };
        }
    }
}
