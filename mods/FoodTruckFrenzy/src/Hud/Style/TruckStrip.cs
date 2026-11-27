using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace FoodTruckFrenzy.Hud.Style
{
    // The truck reputation strip at the top of the screen, in vanilla's HUD look: one card per truck, each a vanilla panel
    // (the join bar's player panels: navy backing, a stripe in the player's colour at the bottom) with the truck's colour
    // as its stripe, its name, its line ("<queue icon> 3", or OUT / NO CREW) and a reputation bar built like vanilla's
    // day-progress bar (rounded Shapes rectangles: a dark track and a coloured fill) with the number on it ("?" in
    // sudden death). An eliminated truck's card is dimmed. Cards sit under vanilla's day bar and the day label, between
    // the screen's edges: 2 to 4 trucks fit at 16:9 and at 4:3 (1280x720 and 1024x768 tried in game).
    public sealed class TruckStrip
    {
        public const float Top = 3.97f;
        public const float CardHeight = 0.86f;
        private const float MaxCardWidth = 3.4f;
        private const float Gap = 0.16f;
        private const float EdgeMargin = 0.3f;

        private static readonly Color Track = new Color(0.10f, 0.11f, 0.22f, 0.95f);
        private static readonly Color Good = new Color(0.36f, 0.78f, 0.27f);
        private static readonly Color Fair = new Color(0.96f, 0.75f, 0.2f);
        private static readonly Color Poor = new Color(0.9f, 0.27f, 0.24f);

        private sealed class Card
        {
            public GameObject Root;
            public UiPanel Panel;
            public UiText Name;
            public UiText Status;
            public UiRect Track;
            public UiRect Fill;
            public UiText Rep;
            public float BarWidth;
            public float BarX;
            public float BarY;
            public float Share = -1f;
        }

        private readonly List<Card> _cards = new List<Card>();
        private readonly Transform _parent;
        private readonly NativeUi.Kit _kit;

        public TruckStrip(Transform parent, NativeUi.Kit kit)
        {
            _parent = parent;
            _kit = kit;
        }

        public int Count => _cards.Count;

        // The strip's bottom edge, for what goes under it.
        public float Bottom => Top - CardHeight;

        // Exactly `count` cards, laid out for a screen `width` units wide.
        public void Layout(int count, float width)
        {
            while (_cards.Count > count)
            {
                Object.Destroy(_cards[_cards.Count - 1].Root);
                _cards.RemoveAt(_cards.Count - 1);
            }
            while (_cards.Count < count)
            {
                _cards.Add(Build());
            }
            float cardWidth = Mathf.Min(MaxCardWidth, (width - (2f * EdgeMargin) - ((count - 1) * Gap)) / Mathf.Max(1, count));
            float x = -(((count * cardWidth) + ((count - 1) * Gap)) / 2f) + (cardWidth / 2f);
            float y = Top - (CardHeight / 2f);
            foreach (Card c in _cards)
            {
                c.Root.transform.localPosition = new Vector3(x, y, 0f);
                c.Panel.Place(0f, 0f, cardWidth, CardHeight);
                float inner = cardWidth - 0.3f;
                float left = -inner / 2f;
                // The status is short ("<queue> 12", "OUT", "NO CREW"); the name gets the rest, shrinking to fit, then "...".
                const float statusWidth = 0.75f;
                float nameWidth = inner - statusWidth - 0.05f;
                c.Name.Place(left + (nameWidth / 2f), 0.19f, nameWidth, 0.34f, -0.1f);
                c.Status.Place((inner / 2f) - (statusWidth / 2f), 0.19f, statusWidth, 0.34f, -0.1f);
                c.BarWidth = inner;
                c.BarX = 0f;
                c.BarY = -0.17f;
                c.Track.Place(0f, c.BarY, inner, 0.26f, -0.05f);
                c.Rep.Place(0f, c.BarY, inner, 0.26f, -0.1f);
                c.Share = -1f;
                x += cardWidth + Gap;
            }
        }

        private Card Build()
        {
            var root = new GameObject("FTF truck card") { layer = _parent.gameObject.layer };
            root.transform.SetParent(_parent, false);
            var c = new Card
            {
                Root = root,
                Panel = new UiPanel(NativeUi.Add<Kitchen.Modules.PanelElement>(root.transform)),
                Name = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TextAlignmentOptions.MidlineLeft, 2.0f, 1.3f),
                Status = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TextAlignmentOptions.MidlineRight, 1.5f),
                Track = new UiRect(NativeUi.Copy(_kit.Rect, root.transform), 0.08f),
                Fill = new UiRect(NativeUi.Copy(_kit.Rect, root.transform), 0.08f),
                Rep = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(root.transform)).Style(TextAlignmentOptions.Midline, 1.6f),
            };
            c.Track.Colour(Track);
            return c;
        }

        public void Refresh(HudState s, HudTexts texts)
        {
            for (int i = 0; i < _cards.Count && i < s.Trucks.Count && i < texts.Trucks.Count; i++)
            {
                Card c = _cards[i];
                HudTruck t = s.Trucks[i];
                HudTexts.TruckText text = texts.Trucks[i];
                bool isOut = t.State == 'o';
                string dim = isOut ? "<alpha=#77>" : "";
                c.Panel.Colour(isOut ? Color.gray : text.Stripe);
                c.Name.Set(dim + t.Name);
                c.Status.Set(isOut ? "<color=#FF6B6B>OUT</color>" : t.State == 'i' ? "<alpha=#AA>NO CREW" : $"<sprite name=\"queue\"> {t.Line.ToString(CultureInfo.InvariantCulture)}");
                c.Rep.Set(dim + text.Rep);
                float share = t.Rep >= 0 && !isOut ? Mathf.Clamp01(t.Rep / (float)Mathf.Max(1, s.MaxRep)) : 0f;
                if (!Mathf.Approximately(share, c.Share))
                {
                    c.Share = share;
                    float w = c.BarWidth * share;
                    c.Fill.Show(w > 0.01f);
                    c.Fill.Place(c.BarX - (c.BarWidth / 2f) + (w / 2f), c.BarY, w, 0.26f, -0.07f);
                    c.Fill.Colour(share > 0.5f ? Good : share > 0.25f ? Fair : Poor);
                }
                c.Track.Colour(isOut ? new Color(Track.r, Track.g, Track.b, 0.5f) : Track);
            }
        }

        public sealed class CardReport
        {
            public string name;
            public string status;
            public string rep;
            public float fill;
        }

        public List<CardReport> Report()
        {
            var list = new List<CardReport>();
            foreach (Card c in _cards)
            {
                list.Add(new CardReport { name = c.Name.Text, status = c.Status.Text, rep = c.Rep.Text, fill = c.Share });
            }
            return list;
        }
    }
}
