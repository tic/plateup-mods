using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using KitchenData;
using Unity.Entities;
using UnityEngine;

#if MODCOMMON_HUD_CHEFVIEW
using PatienceHudOverlay = ModCommon.Hud.ChefViewCopy.PatienceHudOverlay;
#elif MODCOMMON_HUD_XLR
using PatienceHudOverlay = ModCommon.Hud.XLRestaurantsCopy.PatienceHudOverlay;
#else
using PatienceHudOverlay = ModCommon.Hud.DefaultCopy.PatienceHudOverlay;
#endif

namespace ModCommon.Hud
{
    // The patience summary: a small panel on the left of the screen with one row per kind of customer patience
    // (queue, seating, ordering, food) showing the lowest current value among all groups, for cameras that don't keep
    // the whole restaurant in view (Chef View's first person, XL Restaurants' follow camera).
    //
    // Data: read from the CustomerIndicatorView views this client already has (the host sends every client each
    // group's and queue's indicator view data), so it works on non-host clients with no networking of its own, and
    // never shows more than vanilla: hidden indicators are skipped and obfuscated patience shows as "?".
    //
    // Not under ModCommon/src: it needs Kitchen views and IMGUI references that not every mod has, so only the mods
    // that use it compile it (see ModCommon/README.md).
    //
    // Several mods may compile their own copy. Each mod calls Show(priority) every frame it wants the panel; the
    // claim is kept in an AppDomain slot shared by every assembly, and only the highest priority claim of the frame
    // draws (ties: the first to claim). So with Chef View and XL Restaurants both installed, one panel is drawn.
    public static class PatienceHud
    {
        public const int PriorityFollowCamera = 1;
        public const int PriorityFirstPerson = 2;

        private const string ClaimSlot = "tic.PatienceHud.Claim";

        private static readonly string Owner = typeof(PatienceHud).Assembly.GetName().Name;

        // The frame this copy last claimed the panel and won (so far).
        private static int _claimedFrame = -1;

        public static void Ensure() => PatienceHudOverlay.Ensure();

        // Call every frame (Update/LateUpdate, before OnGUI) while this mod's camera wants the panel.
        public static void Show(int priority)
        {
            Ensure();
            int frame = Time.frameCount;
            if (AppDomain.CurrentDomain.GetData(ClaimSlot) is int[] claim && claim.Length == 2 && claim[0] == frame && claim[1] >= priority)
            {
                return;
            }
            AppDomain.CurrentDomain.SetData(ClaimSlot, new[] { frame, priority });
            _claimedFrame = frame;
            AppDomain.CurrentDomain.SetData(ClaimSlot + ".Owner", Owner);
            // Each mod compiles its own copy, so the look of the copy actually drawing is published for Report.
            AppDomain.CurrentDomain.SetData(ClaimSlot + ".Look." + Owner, PatienceHudOverlay.Look);
            // Rate-limited inside. A copy outranked later in the frame only wastes one cheap scan.
            PatienceScan.Tick();
        }

        // Test hook (MechChef `call`): who holds the panel, how many frames ago it was last claimed (0-2 = shown
        // now), and the rows from a fresh scan. Rows come from the same view data whichever copy draws.
        public static Dictionary<string, object> Report()
        {
            PatienceScan.Tick(true);
            int[] claim = AppDomain.CurrentDomain.GetData(ClaimSlot) as int[];
            string owner = AppDomain.CurrentDomain.GetData(ClaimSlot + ".Owner") as string ?? "";
            var rows = new List<string>();
            foreach (PatienceRow row in PatienceScan.Rows)
            {
                if (row.Active)
                {
                    rows.Add($"{row.Kind}:{row.Count}:{row.Lowest:F2}");
                }
            }
            return new Dictionary<string, object>
            {
                ["Owner"] = owner,
                ["Priority"] = claim != null && claim.Length == 2 ? claim[1] : 0,
                ["ClaimAge"] = claim != null && claim.Length == 2 ? Time.frameCount - claim[0] : -1,
                ["Rows"] = string.Join(" ", rows),
                ["ActiveRows"] = rows.Count,
                // The drawing copy's look (this copy may be idle).
                ["Look"] = AppDomain.CurrentDomain.GetData(ClaimSlot + ".Look." + owner) as string ?? PatienceHudOverlay.Look,
            };
        }

        // True when this copy holds the claim for the current frame.
        internal static bool Drawing => _claimedFrame == Time.frameCount
            && AppDomain.CurrentDomain.GetData(ClaimSlot) is int[] claim && claim.Length == 2 && claim[0] == _claimedFrame
            && Owner.Equals(AppDomain.CurrentDomain.GetData(ClaimSlot + ".Owner") as string);

        // The same, allowing a claim from the previous frame: the native panel is laid out in LateUpdate, and a mod may
        // claim in LateUpdate after it.
        internal static bool DrawingRecently => _claimedFrame >= Time.frameCount - 1
            && AppDomain.CurrentDomain.GetData(ClaimSlot) is int[] claim && claim.Length == 2 && claim[0] == _claimedFrame
            && Owner.Equals(AppDomain.CurrentDomain.GetData(ClaimSlot + ".Owner") as string);

        // "native" (vanilla UI prefabs), "fallback" (IMGUI) or "none" (not built yet), for tests.
        public static string Look => PatienceHudOverlay.Look;
    }

    public enum PatienceKind
    {
        Queue,
        Seating,
        Ordering,
        Food,
    }

    public sealed class PatienceRow
    {
        public PatienceKind Kind;
        public bool Active;
        // Lowest visible value (0..1), or -1 when every active indicator of this kind is obfuscated.
        public float Lowest;
        public int Count;
        public bool Decreasing;
    }

    public static class PatienceScan
    {
        private const float Interval = 0.25f;

        private static readonly AccessTools.FieldRef<CustomerIndicatorView, CustomerIndicatorView.ViewData> DataRef =
            AccessTools.FieldRefAccess<CustomerIndicatorView, CustomerIndicatorView.ViewData>("Data");

        public static readonly PatienceRow[] Rows =
        {
            new PatienceRow { Kind = PatienceKind.Queue },
            new PatienceRow { Kind = PatienceKind.Seating },
            new PatienceRow { Kind = PatienceKind.Ordering },
            new PatienceRow { Kind = PatienceKind.Food },
        };

        private static float _next;
        private static World _world;
        private static EntityViewManager _manager;
        private static readonly List<CustomerIndicatorView> _views = new List<CustomerIndicatorView>();

        // Thinking and Eating are timers, not patience (nothing is lost when they run out), so they have no row.
        public static bool TryKind(PatienceReason reason, out PatienceKind kind)
        {
            switch (reason)
            {
                case PatienceReason.Queue:
                case PatienceReason.QueueInDarkness:
                case PatienceReason.QueueInRain:
                case PatienceReason.QueueInSnow:
                    kind = PatienceKind.Queue;
                    return true;
                case PatienceReason.Seating:
                    kind = PatienceKind.Seating;
                    return true;
                case PatienceReason.Service:
                    kind = PatienceKind.Ordering;
                    return true;
                case PatienceReason.WaitForFood:
                case PatienceReason.GetFoodDelivered:
                    kind = PatienceKind.Food;
                    return true;
                default:
                    kind = PatienceKind.Queue;
                    return false;
            }
        }

        public static void Tick(bool force = false)
        {
            if (!force && Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + Interval;
            foreach (PatienceRow row in Rows)
            {
                row.Active = false;
                row.Lowest = 2f;
                row.Count = 0;
                row.Decreasing = false;
            }
            FindViews();
            foreach (CustomerIndicatorView view in _views)
            {
                if (view == null || !view.gameObject.activeInHierarchy)
                {
                    continue;
                }
                CustomerIndicatorView.ViewData data = DataRef(view);
                if (data.IsHidden || !data.HasPatience || !TryKind(data.PatienceReason, out PatienceKind kind))
                {
                    continue;
                }
                PatienceRow row = Rows[(int)kind];
                row.Active = true;
                row.Count++;
                if (!data.IsObfuscated && data.Patience < row.Lowest)
                {
                    row.Lowest = data.Patience;
                    row.Decreasing = data.IsActivelyDecreasing;
                }
            }
            foreach (PatienceRow row in Rows)
            {
                if (row.Active && row.Lowest > 1.5f)
                {
                    row.Lowest = -1f;
                }
            }
        }

        // Every CustomerIndicatorView from the game's view registry (one pass over its values), or FindObjectsOfType
        // when there is no view manager.
        private static void FindViews()
        {
            _views.Clear();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated && (_world != world || _manager == null))
            {
                _world = world;
                _manager = world.GetExistingSystem<EntityViewManager>();
            }
            Dictionary<ViewIdentifier, IObjectView> views = world != null && world.IsCreated ? _manager?.EntityViews : null;
            if (views == null)
            {
                _views.AddRange(UnityEngine.Object.FindObjectsOfType<CustomerIndicatorView>());
                return;
            }
            foreach (IObjectView view in views.Values)
            {
                if (view is CustomerIndicatorView v && v != null)
                {
                    _views.Add(v);
                }
            }
        }
    }

    // Each mod compiles its own copy of this file. Unity hashes MonoBehaviour types by full name, so two copies of
    // one name clash ("conflict in the stable type hash") when both mods load: the overlay gets a namespace per
    // copy from a constant its project defines (MODCOMMON_HUD_<MOD>).
#if MODCOMMON_HUD_CHEFVIEW
    namespace ChefViewCopy
#elif MODCOMMON_HUD_XLR
    namespace XLRestaurantsCopy
#else
    namespace DefaultCopy
#endif
    {
        // Drawn with vanilla's own UI pieces (NativeHud: a PanelElement per row with the kind's colour as its stripe,
        // TextMeshPro text in the game's font, a Shapes bar like vanilla's patience bar) under vanilla's UI container,
        // in HudLayout's left column. If vanilla's kit can't be found, the same rows are drawn with IMGUI (cream cards)
        // at the same place, in a 720-high reference space.
        public class PatienceHudOverlay : MonoBehaviour
        {
            private const float BaseHeight = HudLayout.RefHeight;
            private const float Badge = 22f;
            private static readonly float Left = HudLayout.Ref(HudLayout.SideLeftInset);
            private static readonly float Top = HudLayout.RefFromTop(HudLayout.SideTop);
            private static readonly float Width = HudLayout.Ref(HudLayout.SideWidth);
            private static readonly float RowHeight = HudLayout.Ref(HudLayout.SideRowHeight);
            private static readonly float Gap = HudLayout.Ref(HudLayout.SideGap);

            private static readonly NativeRoot Native = new NativeRoot("ModCommon patience summary", "[ModCommon]");
            private readonly List<NativeRow> _rows = new List<NativeRow>();
            private GameObject _builtFor;
            private float _builtWidth = -1f;

            private sealed class NativeRow
            {
                public GameObject Root;
                public UiPanel Panel;
                public UiText Label;
                public UiText Unknown;
                public UiBar Bar;
            }

            public static string Look => Native.Look;

            private static PatienceHudOverlay _instance;
            private static Texture2D _white;
            private static Texture2D _disc;
            private GUIStyle _label;
            private GUIStyle _badge;
            private GUIStyle _value;
            private bool _warmed;

            public static void Ensure()
            {
                if (_instance != null)
                {
                    return;
                }
                GameObject go = new GameObject("ModCommon PatienceHud");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<PatienceHudOverlay>();
            }

            private void OnGUI()
            {
                if (!_warmed)
                {
                    Warm();
                }
                if (!PatienceHud.Drawing || Native.Root != null)
                {
                    return;
                }
                EnsureStyles();
                float scale = Screen.height / BaseHeight;
                Matrix4x4 old = GUI.matrix;
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
                float y = Top;
                foreach (PatienceRow row in PatienceScan.Rows)
                {
                    if (!row.Active)
                    {
                        continue;
                    }
                    DrawRow(new Rect(Left, y, Width, RowHeight), row);
                    y += RowHeight + Gap;
                }
                GUI.matrix = old;
            }

            private void LateUpdate()
            {
                if (!PatienceHud.DrawingRecently)
                {
                    Native.Show(false);
                    return;
                }
                if (!Native.Ensure())
                {
                    return;
                }
                try
                {
                    UpdateNative();
                    Native.Show(true);
                }
                catch (Exception ex)
                {
                    Native.Fail($"updating it threw {ex.GetType().Name}: {ex.Message}");
                }
            }

            private void UpdateNative()
            {
                float width = Native.Width;
                if (_builtFor == null || _builtFor != Native.Root || !Mathf.Approximately(width, _builtWidth))
                {
                    _builtFor = Native.Root;
                    _builtWidth = width;
                    foreach (NativeRow old in _rows)
                    {
                        if (old.Root != null)
                        {
                            Destroy(old.Root);
                        }
                    }
                    _rows.Clear();
                    float centreX = (-width / 2f) + HudLayout.SideLeftInset + (HudLayout.SideWidth / 2f);
                    for (int i = 0; i < PatienceScan.Rows.Length; i++)
                    {
                        _rows.Add(BuildRow(Native.Root.transform, Native.Kit, centreX));
                    }
                }
                float y = HudLayout.SideTop - (HudLayout.SideRowHeight / 2f);
                for (int i = 0; i < PatienceScan.Rows.Length; i++)
                {
                    PatienceRow row = PatienceScan.Rows[i];
                    NativeRow n = _rows[i];
                    NativeUi.Show(n.Root, row.Active);
                    if (!row.Active)
                    {
                        continue;
                    }
                    Vector3 at = n.Root.transform.localPosition;
                    n.Root.transform.localPosition = new Vector3(at.x, y, 0f);
                    y -= HudLayout.SideRowHeight + HudLayout.SideGap;
                    bool urgent = row.Lowest >= 0f && row.Lowest < 0.33f && row.Decreasing;
                    n.Panel.Colour(urgent ? Color.Lerp(KindColour(row.Kind), new Color(0.95f, 0.25f, 0.1f), Flash(1f)) : KindColour(row.Kind));
                    string label = row.Count > 1 ? $"{KindLabel(row.Kind)} ({row.Count})" : KindLabel(row.Kind);
                    n.Label.Set(urgent ? $"<color=#FF8A70>{label}</color>" : label);
                    bool unknown = row.Lowest < 0f;
                    n.Unknown.Show(unknown);
                    // Same curve as vanilla's bar and Chef View's tickets.
                    n.Bar.Set(unknown ? -1f : Mathf.Clamp01((row.Lowest * row.Lowest * 1.01f) - 0.01f), unknown ? Color.clear : PatienceColour(row.Lowest));
                }
            }

            private static NativeRow BuildRow(Transform parent, NativeUi.Kit kit, float centreX)
            {
                GameObject root = NativeUi.Group("patience row", parent);
                root.transform.localPosition = new Vector3(centreX, 0f, 0f);
                const float w = HudLayout.SideWidth;
                const float h = HudLayout.SideRowHeight;
                const float inner = w - 0.2f;
                var n = new NativeRow
                {
                    Root = root,
                    Panel = new UiPanel(NativeUi.Add<Kitchen.Modules.PanelElement>(root.transform)),
                    Label = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TMPro.TextAlignmentOptions.MidlineLeft, 1.4f),
                    Unknown = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TMPro.TextAlignmentOptions.Midline, 1.2f),
                    Bar = new UiBar(kit, root.transform),
                };
                n.Panel.Place(0f, 0f, w, h);
                n.Label.Place(0f, h * 0.2f, inner, h * 0.45f);
                n.Bar.Place(0f, -h * 0.2f, inner, h * 0.22f);
                n.Unknown.Place(0f, -h * 0.2f, inner, h * 0.3f);
                n.Unknown.Set("? ? ?");
                return n;
            }

            private void OnDestroy() => Native.Teardown();

            private void DrawRow(Rect r, PatienceRow row)
            {
                Fill(r, new Color(0.96f, 0.94f, 0.86f, 0.92f));
                bool urgent = row.Lowest >= 0f && row.Lowest < 0.33f && row.Decreasing;
                if (urgent)
                {
                    Outline(r, new Color(0.9f, 0.2f, 0.1f, Flash(1f)), 2f);
                }
                Rect badge = new Rect(r.x + 5f, r.y + ((r.height - Badge) / 2f), Badge, Badge);
                Color oldColour = GUI.color;
                GUI.color = KindColour(row.Kind);
                GUI.DrawTexture(badge, Disc());
                GUI.color = oldColour;
                GUI.Label(badge, KindLetter(row.Kind), _badge);

                float tx = badge.xMax + 5f;
                GUI.Label(new Rect(tx, r.y + 2f, r.xMax - tx - 4f, 16f), row.Count > 1 ? $"{KindLabel(row.Kind)} ({row.Count})" : KindLabel(row.Kind), _label);
                Rect bar = new Rect(tx, r.yMax - 12f, r.xMax - tx - 6f, 7f);
                Fill(bar, new Color(0.27f, 0.27f, 0.35f, 1f));
                if (row.Lowest < 0f)
                {
                    GUI.Label(new Rect(bar.x, bar.y - 5f, bar.width, 16f), "? ? ?", _value);
                }
                else
                {
                    // Same curve as vanilla's bar and Chef View's tickets.
                    float p = Mathf.Clamp01((row.Lowest * row.Lowest * 1.01f) - 0.01f);
                    Fill(new Rect(bar.x, bar.y, bar.width * p, bar.height), PatienceColour(row.Lowest));
                }
            }

            public static string KindLabel(PatienceKind kind)
            {
                switch (kind)
                {
                    case PatienceKind.Queue:
                        return "Queue";
                    case PatienceKind.Seating:
                        return "Seating";
                    case PatienceKind.Ordering:
                        return "Ordering";
                    default:
                        return "Food";
                }
            }

            private static string KindLetter(PatienceKind kind)
            {
                switch (kind)
                {
                    case PatienceKind.Queue:
                        return "Q";
                    case PatienceKind.Seating:
                        return "S";
                    case PatienceKind.Ordering:
                        return "O";
                    default:
                        return "F";
                }
            }

            private static Color KindColour(PatienceKind kind)
            {
                switch (kind)
                {
                    case PatienceKind.Queue:
                        return new Color(0.35f, 0.45f, 0.75f);
                    case PatienceKind.Seating:
                        return new Color(0.55f, 0.4f, 0.25f);
                    case PatienceKind.Ordering:
                        return new Color(0.85f, 0.6f, 0.1f);
                    default:
                        return new Color(0.3f, 0.6f, 0.35f);
                }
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

            // A white disc, tinted when drawn (the kind badge).
            private static Texture2D Disc()
            {
                if (_disc != null)
                {
                    return _disc;
                }
                const int n = 32;
                _disc = new Texture2D(n, n, TextureFormat.RGBA32, false);
                float c = (n - 1) / 2f;
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float d = Mathf.Sqrt(((x - c) * (x - c)) + ((y - c) * (y - c)));
                        _disc.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(c + 0.5f - d)));
                    }
                }
                _disc.Apply();
                return _disc;
            }

            // The first IMGUI text in the process loads and rasterises the default font (a long frame; see Chef View's
            // GAME_INTERNALS "Frame pacing"). Done on the first repaint after the overlay is created, which the mods do
            // outside service.
            private void Warm()
            {
                if (Event.current == null || Event.current.type != UnityEngine.EventType.Repaint)
                {
                    return;
                }
                _warmed = true;
                EnsureStyles();
                GUIContent content = new GUIContent("QSOF QueueSeatingOrderingFood ()0123456789 ?");
                Rect offscreen = new Rect(-4000f, -4000f, 1200f, 40f);
                foreach (GUIStyle style in new[] { _label, _badge, _value })
                {
                    style.CalcSize(content);
                    GUI.Label(offscreen, content, style);
                }
            }

            private void EnsureStyles()
            {
                if (_label != null)
                {
                    return;
                }
                _label = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Overflow };
                _label.normal.textColor = new Color(0.2f, 0.18f, 0.15f);
                _badge = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                _badge.normal.textColor = Color.white;
                _value = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
                _value.normal.textColor = new Color(0.2f, 0.18f, 0.15f);
            }
        }
    }
}
