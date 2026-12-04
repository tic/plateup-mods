using System.Collections.Generic;
using Unity.Entities;
using Kitchen;
using KitchenMods;
using UnityEngine;

namespace RollingRivals.Match
{
    // The dev stats panel (RrDevStats' rows), drawn with IMGUI below the HUD strip while
    // RrDevStats.Shown. Host only: clients have no match entities, so they show a one-line note instead. Rows are
    // collected twice a second. Global sections draw on the left, truck sections on the right; section headers are buttons that collapse a section.
    public class RrDevStatsPanel : MonoBehaviour
    {
        private static RrDevStatsPanel _instance;
        private List<RrStatRow> _rows = new List<RrStatRow>();
        private float _next;
        private GUIStyle _head;
        private GUIStyle _name;
        private GUIStyle _value;
        private GUIStyle _detail;
        private GUIStyle _bad;
        private int _styledFor;

        // Rows drawn in the last frame (test hook: the panel is really on screen).
        public static int DrawnRows { get; private set; }

        public static void Create()
        {
            if (_instance != null)
            {
                return;
            }
            var go = new GameObject("RR Dev Stats Panel");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<RrDevStatsPanel>();
            Debug.Log("[RR] Dev stats panel created");
        }

        private void Update()
        {
            if (!RrDevStats.Shown || Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + 0.5f;
            World world = World.DefaultGameObjectInjectionWorld;
            _rows = world != null && world.IsCreated ? RrDevStats.Collect(world.EntityManager) : new List<RrStatRow>();
        }

        private void OnGUI()
        {
            if (!RrDevStats.Shown)
            {
                DrawnRows = 0;
                return;
            }
            Styles();
            float k = Screen.height / 720f;
            float line = 15f * k;
            float x = 8f * k;
            float top = 0.17f * Screen.height;
            float width = Mathf.Min(0.43f * Screen.width, 560f * k);
            if (_rows.Count == 0)
            {
                DrawnRows = 0;
                if (Identity.ClientMatch.Active)
                {
                    Box(new Rect(x, top, width, line + (6f * k)));
                    GUI.Label(new Rect(x + (4f * k), top + (3f * k), width, line), "Dev stats: host only", _detail);
                }
                return;
            }

            // Global sections on the left below the money and truck cards, truck sections on the right below the
            // clock, so neither covers the HUD strip.
            List<RrStatRow> global = _rows.FindAll(r => r.Truck < 0);
            List<RrStatRow> trucks = _rows.FindAll(r => r.Truck >= 0);
            int drawn = DrawColumn(global, x, top, width, k, line);
            drawn += DrawColumn(trucks, Screen.width - width - x, 0.26f * Screen.height, width, k, line);
            DrawnRows = drawn;
        }

        private int DrawColumn(List<RrStatRow> rows, float x, float top, float width, float k, float line)
        {
            if (rows.Count == 0)
            {
                return 0;
            }
            // Height first, for the background.
            float height = 6f * k;
            string section = null;
            foreach (RrStatRow r in rows)
            {
                if (r.Section != section)
                {
                    section = r.Section;
                    height += line + (2f * k);
                }
                if (!IsCollapsed(r.Section))
                {
                    height += line;
                }
            }
            height = Mathf.Min(height, Screen.height - top - (4f * k));
            Box(new Rect(x, top, width, height));

            float y = top + (3f * k);
            float nameW = 0.27f * width;
            float valueW = 0.15f * width;
            float bottom = top + height - line;
            int drawn = 0;
            section = null;
            foreach (RrStatRow r in rows)
            {
                if (y > bottom)
                {
                    break;
                }
                if (r.Section != section)
                {
                    section = r.Section;
                    bool collapsed = IsCollapsed(section);
                    if (GUI.Button(new Rect(x + (2f * k), y, width - (4f * k), line + (2f * k)), (collapsed ? "+ " : "- ") + section, _head))
                    {
                        if (!RrDevStats.Collapsed.Remove(section))
                        {
                            RrDevStats.Collapsed.Add(section);
                        }
                    }
                    y += line + (2f * k);
                }
                if (IsCollapsed(r.Section))
                {
                    continue;
                }
                float cx = x + (8f * k);
                GUI.Label(new Rect(cx, y, nameW, line), r.Name, _name);
                if (r.Text != null)
                {
                    GUI.Label(new Rect(cx + nameW, y, width - nameW - (12f * k), line), r.Text, _detail);
                }
                else
                {
                    GUI.Label(new Rect(cx + nameW, y, valueW, line), r.Format(r.Effective) + (r.Mismatch ? " !" : ""), r.Mismatch ? _bad : _value);
                    string mods = r.ModsText;
                    GUI.Label(new Rect(cx + nameW + valueW, y, width - nameW - valueW - (12f * k), line),
                        $"= {r.Format(r.Base)}{(mods.Length > 0 ? "  " + mods : "")}", _detail);
                }
                y += line;
                drawn++;
            }
            return drawn;
        }

        // A section is collapsed by its exact name or, for trucks, by "Truck N" without the state suffix.
        private static bool IsCollapsed(string section)
        {
            if (RrDevStats.Collapsed.Contains(section))
            {
                return true;
            }
            int comma = section.IndexOf(',');
            return comma > 0 && RrDevStats.Collapsed.Contains(section.Substring(0, comma));
        }

        private static void Box(Rect r)
        {
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void Styles()
        {
            if (_head != null && _styledFor == Screen.height)
            {
                return;
            }
            _styledFor = Screen.height;
            float k = Screen.height / 720f;
            int size = Mathf.Max(9, Mathf.RoundToInt(12f * k));
            _name = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, wordWrap = false, padding = new RectOffset(0, 0, 0, 0) };
            _name.normal.textColor = new Color(0.85f, 0.85f, 0.85f);
            _value = new GUIStyle(_name) { fontStyle = FontStyle.Bold };
            _value.normal.textColor = Color.white;
            _bad = new GUIStyle(_value);
            _bad.normal.textColor = new Color(1f, 0.4f, 0.35f);
            _detail = new GUIStyle(_name) { fontSize = Mathf.Max(8, size - 1) };
            _detail.normal.textColor = new Color(0.65f, 0.8f, 1f);
            _head = new GUIStyle(_name) { fontStyle = FontStyle.Bold, fontSize = size };
            _head.normal.textColor = new Color(1f, 0.85f, 0.4f);
            _head.hover.textColor = Color.white;
            _head.normal.background = null;
            _head.hover.background = null;
            _head.active.background = null;
        }
    }

    // Makes sure the panel object exists (created again if a scene change destroyed it). Every machine.
    public class EnsureDevStatsPanel : GenericSystemBase, IModSystem
    {
        protected override void OnUpdate() => RrDevStatsPanel.Create();
    }
}
