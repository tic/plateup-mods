using ChefsEyeView.Eye;
using UnityEngine;

namespace ChefsEyeView.Hud
{
    // The first-person HUD, drawn with IMGUI (like ARM's Order Display HUD): the ticket rail along the top (queue at
    // the left, one ticket per seated group sorted by lowest patience, fire/burn alerts at the right) and arrows at
    // the screen edge for urgent things out of view. Only drawn while first person is live (not while peeking).
    public class Overlay : MonoBehaviour
    {
        private const float BaseHeight = 720f;
        private const float RailTop = 58f;
        private const float TicketWidth = 138f;
        private const float TicketHeight = 92f;
        private const float Gap = 6f;
        private const int MaxTickets = 8;
        private const float IconSize = 30f;

        private static Overlay _instance;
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
            GameObject go = new GameObject("CEV Overlay");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<Overlay>();
        }

        private static bool RailOn => CEVFeatures.On(CEVFeatures.TicketRail);

        private static bool MarkersOn => CEVFeatures.On(CEVFeatures.EdgeMarkers);

        private void OnGUI()
        {
            long start = Testing.CEVPerf.Now();
            DrawHud();
            Testing.CEVPerf.AddGui(start);
        }

        private void DrawHud()
        {
            if (!_warmed)
            {
                Warm();
            }
            if (!EyeCamera.HudVisible || (!RailOn && !MarkersOn))
            {
                return;
            }
            EnsureStyles();
            float scale = Screen.height / BaseHeight;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            if (RailOn)
            {
                DrawRail(width);
            }
            if (MarkersOn)
            {
                DrawEdgeMarkers(width, height, scale);
            }
            GUI.matrix = old;
        }

        private void DrawRail(float width)
        {
            int shown = Mathf.Min(ViewScan.Tickets.Count, MaxTickets);
            int slots = shown + (ViewScan.Queue != null ? 1 : 0) + ViewScan.Alerts.Count;
            if (slots == 0)
            {
                return;
            }
            float total = (slots * (TicketWidth + Gap)) - Gap;
            float x = Mathf.Max(8f, (width - total) / 2f);
            if (ViewScan.Queue != null)
            {
                DrawTicket(new Rect(x, RailTop, TicketWidth, TicketHeight), ViewScan.Queue, true);
                x += TicketWidth + Gap;
            }
            for (int i = 0; i < shown; i++)
            {
                DrawTicket(new Rect(x, RailTop, TicketWidth, TicketHeight), ViewScan.Tickets[i], false);
                x += TicketWidth + Gap;
            }
            foreach (Alert alert in ViewScan.Alerts)
            {
                Rect r = new Rect(x, RailTop, TicketWidth, TicketHeight * 0.55f);
                Fill(r, new Color(0.75f, 0.12f, 0.05f, Flash(0.75f)));
                Arrow(new Rect(r.x + 6f, r.y + 8f, 20f, 20f), Bearing(alert.Position), Color.white);
                GUI.Label(new Rect(r.x + 30f, r.y + 4f, r.width - 34f, 28f), alert.Label, _label);
                x += TicketWidth + Gap;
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
            foreach (OwedDish dish in t.Owed)
            {
                if (drawn == 3 && t.Owed.Count > 4)
                {
                    GUI.Label(new Rect(ix, iy + 6f, 30f, 20f), $"+{t.Owed.Count - 3}", _small);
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

        private void DrawEdgeMarkers(float width, float height, float scale)
        {
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam == null)
            {
                return;
            }
            foreach (Ticket t in ViewScan.Tickets)
            {
                if (t.Urgent)
                {
                    EdgeMarker(cam, t.Position + (Vector3.up * 1.4f), width, height, scale,
                        t.Reason == KitchenData.PatienceReason.Service ? new Color(1f, 0.85f, 0.1f) : new Color(0.95f, 0.25f, 0.1f));
                }
            }
            foreach (Ticket queue in ViewScan.Queues)
            {
                if (queue.Urgent)
                {
                    EdgeMarker(cam, queue.Position + Vector3.up, width, height, scale, new Color(0.95f, 0.25f, 0.1f));
                }
            }
            foreach (Alert alert in ViewScan.Alerts)
            {
                EdgeMarker(cam, alert.Position + Vector3.up, width, height, scale, new Color(1f, 0.4f, 0f));
            }
        }

        // An arrow at the screen edge pointing toward a world point that is off screen or behind the camera.
        private static void EdgeMarker(UnityEngine.Camera cam, Vector3 world, float width, float height, float scale, Color colour)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            bool behind = sp.z < 0f;
            Vector2 p = new Vector2(sp.x / scale, height - (sp.y / scale));
            const float margin = 36f;
            if (!behind && p.x > margin && p.x < width - margin && p.y > margin && p.y < height - margin)
            {
                return;
            }
            Vector2 centre = new Vector2(width / 2f, height / 2f);
            Vector2 dir = p - centre;
            if (behind)
            {
                dir = -dir;
                if (dir.sqrMagnitude < 1f)
                {
                    dir = Vector2.down;
                }
            }
            float halfW = (width / 2f) - margin;
            float halfH = (height / 2f) - margin;
            float k = Mathf.Min(halfW / Mathf.Max(0.001f, Mathf.Abs(dir.x)), halfH / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
            Vector2 at = centre + (dir * k);
            float angle = Mathf.Atan2(dir.x, -dir.y) * Mathf.Rad2Deg;
            Arrow(new Rect(at.x - 14f, at.y - 14f, 28f, 28f), angle, new Color(colour.r, colour.g, colour.b, Flash(1f)));
        }

        // Bearing of a world point from the eye, relative to the look direction (0 = ahead, 90 = right).
        private static float Bearing(Vector3 world)
        {
            Transform root = EyeCamera.Root;
            Vector3 from = root != null ? root.position : Vector3.zero;
            Vector3 d = world - from;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            return Mathf.DeltaAngle(EyeCamera.Yaw, yaw);
        }

        private static Color PatienceColour(float patience)
        {
            if (patience > 0.5f)
            {
                return new Color(0.6f, 1f, 0.4f);
            }
            return Color.Lerp(new Color(0.93f, 0.27f, 0.12f), new Color(1f, 0.85f, 0.1f), patience / 0.5f);
        }

        private static float Flash(float max) => Mathf.Lerp(0.45f, max, Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)));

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
