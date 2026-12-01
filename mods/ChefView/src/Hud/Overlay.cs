using ChefView.Eye;
using ModCommon.Hud;
using UnityEngine;

namespace ChefView.Hud
{
    // The first-person HUD: the ticket rail along the top (queue at the left, one ticket per seated group sorted by
    // lowest patience, fire/burn alerts at the right) and arrows at the screen edge for urgent things out of view. Only
    // shown while first person is live (not while peeking). Drawn with vanilla's UI pieces (NativeOverlay) from
    // LateUpdate; if those can't be built, with IMGUI here (OnGUI), at the same places (RailLayout / ModCommon HudLayout).
    public class Overlay : MonoBehaviour
    {
        private const float BaseHeight = HudLayout.RefHeight;
        private const float IconSize = 30f;
        private static readonly float RailTop = HudLayout.RefFromTop(HudLayout.BandTop);
        private static readonly float TicketHeight = HudLayout.Ref(HudLayout.BandHeight);
        private static readonly float Gap = HudLayout.Ref(RailLayout.Gap);

        private static Overlay _instance;
        private readonly NativeOverlay _native = new NativeOverlay();
        private bool _nativeDrawn;

        // For tests: "native", "fallback" or "none", cards and arrows the native HUD shows, and its card width (units).
        public static string Look => _instance != null ? _instance._native.Look : "none";
        public static int NativeCards => _instance != null ? _instance._native.CardsShown : 0;
        public static int NativeArrows => _instance != null ? _instance._native.ArrowsShown : 0;
        public static float NativeCardWidth => _instance != null ? _instance._native.CardWidth : 0f;
        private static Texture2D _arrow;
        private static Texture2D _white;
        private GUIStyle _label;
        private GUIStyle _small;
        private GUIStyle _phase;
        private GUIStyle _phaseHot;

        public static void Ensure()
        {
            if (_instance != null)
            {
                return;
            }
            GameObject go = new GameObject("CV Overlay");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<Overlay>();
        }

        private static bool RailOn => CVFeatures.On(CVFeatures.TicketRail);

        private static bool MarkersOn => CVFeatures.On(CVFeatures.EdgeMarkers);

        private void LateUpdate()
        {
            if (!EyeCamera.HudVisible || (!RailOn && !MarkersOn))
            {
                _native.Hide();
                _nativeDrawn = false;
                return;
            }
            _nativeDrawn = _native.Update(RailOn, MarkersOn);
        }

        private void OnDestroy() => _native.Teardown();

        private void OnGUI()
        {
            long start = Testing.CVPerf.Now();
            DrawHud();
            Testing.CVPerf.AddGui(start);
        }

        private void DrawHud()
        {
            if (!_warmed)
            {
                Warm();
            }
            if (!EyeCamera.HudVisible || (!RailOn && !MarkersOn) || _nativeDrawn)
            {
                return;
            }
            EnsureStyles();
            float scale = Screen.height / BaseHeight;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            if (RailOn)
            {
                DrawRail(width);
            }
            if (MarkersOn)
            {
                DrawEdgeMarkers(width);
            }
            GUI.matrix = old;
        }

        private void DrawRail(float width)
        {
            int shown = Mathf.Min(ViewScan.Tickets.Count, RailLayout.MaxTickets);
            int slots = shown + (ViewScan.Queue != null ? 1 : 0) + ViewScan.Alerts.Count;
            if (slots == 0)
            {
                return;
            }
            bool more = ViewScan.Tickets.Count > shown;
            float ticketWidth = HudLayout.Ref(RailLayout.TicketWidth(slots, more, width / HudLayout.RefPerUnit));
            float total = (slots * (ticketWidth + Gap)) - Gap + (more ? HudLayout.Ref(RailLayout.MoreWidth) + Gap : 0f);
            float x = (width - total) / 2f;
            if (ViewScan.Queue != null)
            {
                DrawTicket(new Rect(x, RailTop, ticketWidth, TicketHeight), ViewScan.Queue, true);
                x += ticketWidth + Gap;
            }
            for (int i = 0; i < shown; i++)
            {
                DrawTicket(new Rect(x, RailTop, ticketWidth, TicketHeight), ViewScan.Tickets[i], false);
                x += ticketWidth + Gap;
            }
            foreach (Alert alert in ViewScan.Alerts)
            {
                Rect r = new Rect(x, RailTop, ticketWidth, TicketHeight * 0.55f);
                Fill(r, new Color(0.75f, 0.12f, 0.05f, Flash(0.75f)));
                Arrow(new Rect(r.x + 6f, r.y + 8f, 20f, 20f), Bearing(alert.Position), Color.white);
                GUI.Label(new Rect(r.x + 30f, r.y + 4f, r.width - 34f, 28f), alert.Label, _label);
                x += ticketWidth + Gap;
            }
            if (ViewScan.Tickets.Count > shown)
            {
                GUI.Label(new Rect(x, RailTop, 60f, 24f), $"+{ViewScan.Tickets.Count - shown}", _label);
            }
        }

        private void DrawTicket(Rect r, Ticket t, bool queue)
        {
            Fill(r, new Color(0.96f, 0.94f, 0.86f, 0.92f));
            if (t.Urgent)
            {
                Outline(r, new Color(0.9f, 0.2f, 0.1f, Flash(1f)), 3f);
            }
            Arrow(new Rect(r.x + 5f, r.y + 5f, 18f, 18f), Bearing(t.Position), new Color(0.2f, 0.2f, 0.25f));
            string phase = queue ? (ViewScan.Queues.Count > 1 ? "Nearest queue" : "Queue") : ViewScan.PhaseLabel(t.Reason);
            GUI.Label(new Rect(r.x + 26f, r.y + 3f, r.width - 28f, 22f), phase, t.Reason == KitchenData.PatienceReason.Service ? _phaseHot : _phase);

            float ix = r.x + 6f;
            float iy = r.y + 28f;
            int drawn = 0;
            // As many icons as the (possibly narrowed) ticket holds, at most 4.
            int fit = Mathf.Clamp(Mathf.FloorToInt((r.width - 8f) / (IconSize + 2f)), 1, 4);
            foreach (OwedDish dish in t.Owed)
            {
                if (drawn == fit - 1 && t.Owed.Count > fit)
                {
                    GUI.Label(new Rect(ix, iy + 6f, 30f, 20f), $"+{t.Owed.Count - (fit - 1)}", _small);
                    break;
                }
                Rect slot = new Rect(ix, iy, IconSize, IconSize);
                if (dish.Hidden)
                {
                    GUI.Label(slot, "?", _label);
                }
                else
                {
                    Texture2D icon = DishIcons.Get(dish.Key, dish.ItemID, dish.Components);
                    if (icon != null)
                    {
                        GUI.DrawTexture(slot, icon, ScaleMode.ScaleToFit);
                    }
                    else
                    {
                        GUI.Label(new Rect(ix, iy, IconSize + 4f, IconSize), DishIcons.Name(dish.ItemID), _small);
                    }
                }
                ix += IconSize + 2f;
                drawn++;
            }

            Rect bar = new Rect(r.x + 6f, r.yMax - 14f, r.width - 12f, 8f);
            Fill(bar, new Color(0.27f, 0.27f, 0.35f, 1f));
            if (t.HasPatience)
            {
                if (t.Obfuscated)
                {
                    GUI.Label(new Rect(bar.x, bar.y - 6f, bar.width, 16f), "? ? ?", _small);
                }
                else
                {
                    float p = Mathf.Clamp01(t.Patience * t.Patience * 1.01f - 0.01f);
                    Fill(new Rect(bar.x, bar.y, bar.width * p, bar.height), PatienceColour(t.Patience));
                }
            }
        }

        private static void DrawEdgeMarkers(float width)
        {
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam == null)
            {
                return;
            }
            float units = width / HudLayout.RefPerUnit;
            foreach (Ticket t in ViewScan.Tickets)
            {
                if (t.Urgent)
                {
                    EdgeMarker(cam, t.Position + (Vector3.up * 1.4f), units, RailLayout.TicketArrowColour(t));
                }
            }
            foreach (Ticket queue in ViewScan.Queues)
            {
                if (queue.Urgent)
                {
                    EdgeMarker(cam, queue.Position + Vector3.up, units, new Color(0.95f, 0.25f, 0.1f));
                }
            }
            foreach (Alert alert in ViewScan.Alerts)
            {
                EdgeMarker(cam, alert.Position + Vector3.up, units, new Color(1f, 0.4f, 0f));
            }
        }

        // An arrow at the screen edge pointing toward a world point that is off screen or behind the camera, placed by
        // RailLayout.EdgeArrow (UI units) and converted to the 720-high reference space.
        private static void EdgeMarker(UnityEngine.Camera cam, Vector3 world, float units, Color colour)
        {
            if (!RailLayout.EdgeArrow(cam, world, units, out Vector2 at, out float angle))
            {
                return;
            }
            float x = HudLayout.Ref(at.x + (units / 2f));
            float y = HudLayout.RefFromTop(at.y);
            float size = HudLayout.Ref(HudLayout.ArrowSize);
            Arrow(new Rect(x - (size / 2f), y - (size / 2f), size, size), angle, new Color(colour.r, colour.g, colour.b, Flash(1f)));
        }

        private static float Bearing(Vector3 world) => RailLayout.Bearing(world);

        private static Color PatienceColour(float patience) => RailLayout.PatienceColour(patience);

        private static float Flash(float max) => RailLayout.Flash(max);

        private static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White());
            GUI.color = old;
        }

        private static void Outline(Rect r, Color c, float t)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        private static void Arrow(Rect r, float angle, Color c)
        {
            Matrix4x4 old = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, r.center);
            Color oldColour = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, ArrowTexture());
            GUI.color = oldColour;
            GUI.matrix = old;
        }

        private static Texture2D White()
        {
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            return _white;
        }

        // An upward-pointing white triangle, tinted when drawn.
        private static Texture2D ArrowTexture()
        {
            if (_arrow != null)
            {
                return _arrow;
            }
            const int n = 32;
            _arrow = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    // Texture y runs bottom-up; the tip is at the top.
                    float row = (float)y / (n - 1);
                    float halfWidth = (1f - row) * 0.5f;
                    bool inside = Mathf.Abs(((float)x / (n - 1)) - 0.5f) <= halfWidth;
                    _arrow.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }
            _arrow.Apply();
            return _arrow;
        }

        // The first IMGUI text drawn in the process loads the default font and rasterises its glyphs: one frame of
        // 30-300 ms, measured in fp-smooth (all in OnGUI, the moment the first ticket appeared, mid-service). The game
        // itself draws no IMGUI text, so the rail paid it. Done here instead, on the overlay's first OnGUI, which runs
        // as soon as the overlay exists (HQ or the first prep, with the first-person preference on), not in service.
        private const string WarmText = "ABCDEFGHIJKLMNOPQRSTUVWXYZ abcdefghijklmnopqrstuvwxyz 0123456789 +-?!#'(),.:";
        private bool _warmed;

        private void Warm()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint)
            {
                return;
            }
            _warmed = true;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            EnsureStyles();
            GUIContent content = new GUIContent(WarmText);
            // Measured and drawn off screen, so the glyphs are both generated and uploaded.
            Rect offscreen = new Rect(-4000f, -4000f, 1200f, 40f);
            foreach (GUIStyle style in new[] { _label, _small, _phase, _phaseHot })
            {
                style.CalcSize(content);
                GUI.Label(offscreen, content, style);
            }
            Debug.Log($"{Mod.LogPrefix} HUD font warmed in {watch.Elapsed.TotalMilliseconds:0} ms");
        }

        private void EnsureStyles()
        {
            if (_label != null)
            {
                return;
            }
            _label = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            _label.normal.textColor = new Color(0.15f, 0.12f, 0.1f);
            _small = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            _small.normal.textColor = new Color(0.2f, 0.18f, 0.15f);
            _phase = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow };
            _phase.normal.textColor = new Color(0.2f, 0.18f, 0.15f);
            _phaseHot = new GUIStyle(_phase);
            _phaseHot.normal.textColor = new Color(0.75f, 0.15f, 0.05f);
        }
    }
}
