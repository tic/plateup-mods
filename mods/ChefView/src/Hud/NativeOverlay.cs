using System.Collections.Generic;
using ChefView.Eye;
using KitchenData;
using ModCommon.Hud;
using TMPro;
using UnityEngine;

namespace ChefView.Hud
{
    // Where things go on screen, in vanilla's UI units (ModCommon HudLayout: 10 units high, centred on 0). Shared by the
    // native HUD and the IMGUI fallback so both lay out identically.
    public static class RailLayout
    {
        public const float MaxTicketWidth = 1.9f;
        public const float Gap = 0.1f;
        public const float MoreWidth = 0.7f;
        public const int MaxTickets = 8;

        // The slot width when `slots` cards (plus a "+N" label if `more`) share the band on a screen `width` units wide.
        public static float TicketWidth(int slots, bool more, float width) =>
            HudLayout.FitSlots(slots, width - (more ? MoreWidth + Gap : 0f), MaxTicketWidth, Gap);

        // Where an edge arrow for a world point goes, or false when the point is in view (inside the arrow box). The box
        // keeps arrows clear of the top band (rail / ARM row) and, while the patience summary is up, of the left column.
        public static bool EdgeArrow(Camera cam, Vector3 world, float width, out Vector2 at, out float angle)
        {
            at = Vector2.zero;
            angle = 0f;
            Vector3 vp = cam.WorldToViewportPoint(world);
            bool behind = vp.z < 0f;
            Vector2 p = new Vector2((vp.x - 0.5f) * width, (vp.y - 0.5f) * HudLayout.ScreenUnits);
            float xMin = (-width / 2f) + (HudFlags.PatienceSummaryShown ? HudLayout.SideRightInset : 0f) + HudLayout.ArrowMargin;
            float xMax = (width / 2f) - HudLayout.ArrowMargin;
            float yMin = -HudLayout.Top + HudLayout.ArrowMargin;
            float yMax = HudLayout.BandBottom - HudLayout.ArrowMargin;
            if (!behind && p.x > xMin && p.x < xMax && p.y > yMin && p.y < yMax)
            {
                return false;
            }
            Vector2 dir = behind ? -p : p;
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = Vector2.down;
            }
            float kx = dir.x > 0f ? xMax / dir.x : dir.x < 0f ? xMin / dir.x : float.MaxValue;
            float ky = dir.y > 0f ? yMax / dir.y : dir.y < 0f ? yMin / dir.y : float.MaxValue;
            at = dir * Mathf.Min(kx, ky);
            angle = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            return true;
        }

        // Bearing of a world point from the eye, relative to the look direction (0 = ahead, 90 = right).
        public static float Bearing(Vector3 world)
        {
            Transform root = EyeCamera.Root;
            Vector3 from = root != null ? root.position : Vector3.zero;
            Vector3 d = world - from;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            return Mathf.DeltaAngle(EyeCamera.Yaw, yaw);
        }

        public static Color PatienceColour(float patience)
        {
            if (patience > 0.5f)
            {
                return new Color(0.6f, 1f, 0.4f);
            }
            return Color.Lerp(new Color(0.93f, 0.27f, 0.12f), new Color(1f, 0.85f, 0.1f), patience / 0.5f);
        }

        public static float Flash(float max) => Mathf.Lerp(0.45f, max, Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)));

        public static Color TicketArrowColour(Ticket t) =>
            t.Reason == PatienceReason.Service ? new Color(1f, 0.85f, 0.1f) : new Color(0.95f, 0.25f, 0.1f);
    }

    // The ticket rail and edge arrows built from vanilla's UI pieces (ModCommon NativeHud) under vanilla's UI container,
    // so they look like the game's own HUD: each ticket is a vanilla panel whose bottom stripe shows the patience colour,
    // with TextMeshPro text in the game's font, the dish snapshots as sprites, a Shapes patience bar and a Shapes chevron
    // pointing at the table. Driven from Overlay.LateUpdate; when it can't be built, Overlay draws the IMGUI fallback.
    public sealed class NativeOverlay
    {
        private const int IconSlots = 4;

        private static readonly Color Neutral = new Color(0.45f, 0.45f, 0.55f);
        private static readonly Color Hot = new Color(0.95f, 0.25f, 0.1f);

        private sealed class Card
        {
            public GameObject Root;
            public UiPanel Panel;
            public UiArrow Arrow;
            public UiText Phase;
            public UiImage[] Icons;
            public UiText[] IconTexts;
            public UiBar Bar;
            public UiText Unknown;
            public float LaidOutWidth = -1f;
        }

        private readonly NativeRoot _native = new NativeRoot("CV HUD", Mod.LogPrefix);
        private readonly List<Card> _cards = new List<Card>();
        private readonly List<UiArrow> _arrows = new List<UiArrow>();
        private GameObject _builtFor;
        private UiText _more;

        public string Look => _native.Look;
        public bool Built => _native.Root != null;
        public int CardsShown { get; private set; }
        public int ArrowsShown { get; private set; }
        public float CardWidth { get; private set; }

        public void Hide()
        {
            _native.Show(false);
            CardsShown = 0;
            ArrowsShown = 0;
        }

        // False: draw the IMGUI fallback this frame.
        public bool Update(bool rail, bool markers)
        {
            if (!_native.Ensure())
            {
                return false;
            }
            try
            {
                if (_builtFor == null || _builtFor != _native.Root)
                {
                    _builtFor = _native.Root;
                    _cards.Clear();
                    _arrows.Clear();
                    _more = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(_native.Root.transform)).Style(TextAlignmentOptions.Midline, 2f);
                }
                float width = _native.Width;
                CardsShown = rail ? LayoutRail(width) : HideCards(0);
                if (!rail)
                {
                    _more.Show(false);
                }
                ArrowsShown = markers ? LayoutArrows(width) : HideArrows(0);
                _native.Show(true);
                return true;
            }
            catch (System.Exception ex)
            {
                _native.Fail($"updating it threw {ex.GetType().Name}: {ex.Message}");
                _builtFor = null;
                return false;
            }
        }

        public void Teardown() => _native.Teardown();

        private int LayoutRail(float width)
        {
            int shown = Mathf.Min(ViewScan.Tickets.Count, RailLayout.MaxTickets);
            bool queue = ViewScan.Queue != null;
            int slots = shown + (queue ? 1 : 0) + ViewScan.Alerts.Count;
            int hidden = ViewScan.Tickets.Count - shown;
            if (slots == 0)
            {
                _more.Show(false);
                return HideCards(0);
            }
            float cw = RailLayout.TicketWidth(slots, hidden > 0, width);
            CardWidth = cw;
            float total = (slots * (cw + RailLayout.Gap)) - RailLayout.Gap + (hidden > 0 ? RailLayout.MoreWidth + RailLayout.Gap : 0f);
            float x = (-total / 2f) + (cw / 2f);
            float y = HudLayout.BandTop - (HudLayout.BandHeight / 2f);
            int used = 0;
            if (queue)
            {
                Ticket(CardAt(used++, cw), ViewScan.Queue, true, x, y);
                x += cw + RailLayout.Gap;
            }
            for (int i = 0; i < shown; i++)
            {
                Ticket(CardAt(used++, cw), ViewScan.Tickets[i], false, x, y);
                x += cw + RailLayout.Gap;
            }
            foreach (Alert alert in ViewScan.Alerts)
            {
                AlertCard(CardAt(used++, cw), alert, x, y);
                x += cw + RailLayout.Gap;
            }
            _more.Show(hidden > 0);
            if (hidden > 0)
            {
                _more.Place(x - (cw / 2f) + (RailLayout.MoreWidth / 2f), y, RailLayout.MoreWidth, 0.5f);
                _more.Set($"+{hidden}");
            }
            return HideCards(used);
        }

        private Card CardAt(int i, float cw)
        {
            while (_cards.Count <= i)
            {
                _cards.Add(BuildCard());
            }
            Card c = _cards[i];
            NativeUi.Show(c.Root, true);
            if (!Mathf.Approximately(c.LaidOutWidth, cw))
            {
                c.LaidOutWidth = cw;
                LayoutCard(c, cw);
            }
            return c;
        }

        private int HideCards(int from)
        {
            for (int i = from; i < _cards.Count; i++)
            {
                NativeUi.Show(_cards[i].Root, false);
            }
            return from;
        }

        private Card BuildCard()
        {
            Transform parent = _native.Root.transform;
            NativeUi.Kit kit = _native.Kit;
            GameObject root = NativeUi.Group("CV ticket", parent);
            var c = new Card
            {
                Root = root,
                Panel = new UiPanel(NativeUi.Add<Kitchen.Modules.PanelElement>(root.transform)),
                Arrow = new UiArrow(kit, root.transform),
                Phase = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TextAlignmentOptions.MidlineLeft, 1.5f),
                Icons = new UiImage[IconSlots],
                IconTexts = new UiText[IconSlots],
                Bar = new UiBar(kit, root.transform),
                Unknown = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TextAlignmentOptions.Midline, 1.2f),
            };
            for (int i = 0; i < IconSlots; i++)
            {
                c.Icons[i] = new UiImage(root.transform);
                c.IconTexts[i] = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TextAlignmentOptions.Midline, 1.2f, 0.4f);
            }
            c.Unknown.Set("? ? ?");
            return c;
        }

        private static float IconSize(float cw) => Mathf.Min(0.44f, ((cw - 0.16f) / IconSlots) - 0.04f);

        private static void LayoutCard(Card c, float cw)
        {
            const float h = HudLayout.BandHeight;
            c.Panel.Place(0f, 0f, cw, h);
            float top = (h / 2f) - 0.2f;
            c.Phase.Place(0.12f, top, cw - 0.44f, 0.3f);
            float s = IconSize(cw);
            float left = (-cw / 2f) + 0.08f + (s / 2f);
            for (int i = 0; i < IconSlots; i++)
            {
                float ix = left + (i * (s + 0.04f));
                c.Icons[i].Place(ix, 0.03f, s);
                c.IconTexts[i].Place(ix, 0.03f, s + 0.04f, s);
            }
            float barY = (-h / 2f) + 0.24f;
            c.Bar.Place(0f, barY, cw - 0.2f, 0.12f);
            c.Unknown.Place(0f, barY, cw - 0.2f, 0.26f);
        }

        private static void Ticket(Card c, Ticket t, bool queue, float x, float y)
        {
            float cw = c.LaidOutWidth;
            c.Root.transform.localPosition = new Vector3(x, y, 0f);
            Color stripe = !t.HasPatience || t.Obfuscated ? Neutral : RailLayout.PatienceColour(t.Patience);
            c.Panel.Colour(t.Urgent ? Color.Lerp(stripe, Hot, RailLayout.Flash(1f)) : stripe);
            c.Arrow.Show(true);
            c.Arrow.Place((-cw / 2f) + 0.2f, (HudLayout.BandHeight / 2f) - 0.2f, 0.24f, RailLayout.Bearing(t.Position));
            c.Arrow.Colour(Color.white);
            string phase = queue ? (ViewScan.Queues.Count > 1 ? "Nearest queue" : "Queue") : ViewScan.PhaseLabel(t.Reason);
            c.Phase.Set(t.Reason == PatienceReason.Service ? $"<color=#FFD940>{phase}</color>" : phase);

            int n = t.Owed.Count;
            for (int i = 0; i < IconSlots; i++)
            {
                UiImage image = c.Icons[i];
                UiText text = c.IconTexts[i];
                if (i >= n)
                {
                    image.Show(false);
                    text.Show(false);
                    continue;
                }
                if (i == IconSlots - 1 && n > IconSlots)
                {
                    image.Show(false);
                    text.Show(true);
                    text.Set($"+{n - (IconSlots - 1)}");
                    continue;
                }
                OwedDish dish = t.Owed[i];
                Texture2D icon = dish.Hidden ? null : DishIcons.Get(dish.Key, dish.ItemID, dish.Components);
                image.Show(icon != null);
                image.Set(icon);
                text.Show(icon == null);
                if (icon == null)
                {
                    text.Set(dish.Hidden ? "?" : DishIcons.Name(dish.ItemID));
                }
            }

            bool unknown = t.HasPatience && t.Obfuscated;
            c.Bar.Show(true);
            c.Unknown.Show(unknown);
            c.Bar.Set(t.HasPatience && !unknown ? Mathf.Clamp01((t.Patience * t.Patience * 1.01f) - 0.01f) : -1f,
                t.HasPatience ? RailLayout.PatienceColour(t.Patience) : Color.clear);
        }

        private static void AlertCard(Card c, Alert alert, float x, float y)
        {
            float cw = c.LaidOutWidth;
            c.Root.transform.localPosition = new Vector3(x, y, 0f);
            c.Panel.Colour(Color.Lerp(new Color(0.75f, 0.12f, 0.05f), Hot, RailLayout.Flash(1f)));
            c.Arrow.Show(true);
            c.Arrow.Place((-cw / 2f) + 0.2f, (HudLayout.BandHeight / 2f) - 0.2f, 0.24f, RailLayout.Bearing(alert.Position));
            c.Arrow.Colour(new Color(1f, 0.55f, 0.3f));
            c.Phase.Set($"<color=#FF8A70>{alert.Label}</color>");
            for (int i = 0; i < IconSlots; i++)
            {
                c.Icons[i].Show(false);
                c.IconTexts[i].Show(false);
            }
            c.Bar.Show(false);
            c.Unknown.Show(false);
        }

        private int LayoutArrows(float width)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return HideArrows(0);
            }
            int used = 0;
            foreach (Ticket t in ViewScan.Tickets)
            {
                if (t.Urgent)
                {
                    used = Arrow(used, cam, t.Position + (Vector3.up * 1.4f), width, RailLayout.TicketArrowColour(t));
                }
            }
            foreach (Ticket queue in ViewScan.Queues)
            {
                if (queue.Urgent)
                {
                    used = Arrow(used, cam, queue.Position + Vector3.up, width, Hot);
                }
            }
            foreach (Alert alert in ViewScan.Alerts)
            {
                used = Arrow(used, cam, alert.Position + Vector3.up, width, new Color(1f, 0.4f, 0f));
            }
            return HideArrows(used);
        }

        private int Arrow(int used, Camera cam, Vector3 world, float width, Color colour)
        {
            if (!RailLayout.EdgeArrow(cam, world, width, out Vector2 at, out float angle))
            {
                return used;
            }
            while (_arrows.Count <= used)
            {
                _arrows.Add(new UiArrow(_native.Kit, _native.Root.transform));
            }
            UiArrow a = _arrows[used];
            a.Show(true);
            a.Place(at.x, at.y, HudLayout.ArrowSize, angle);
            a.Colour(new Color(colour.r, colour.g, colour.b, RailLayout.Flash(1f)));
            return used + 1;
        }

        private int HideArrows(int from)
        {
            for (int i = from; i < _arrows.Count; i++)
            {
                _arrows[i].Show(false);
            }
            return from;
        }
    }
}
