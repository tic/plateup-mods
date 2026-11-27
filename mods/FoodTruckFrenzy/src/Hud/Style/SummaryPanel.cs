using System.Collections.Generic;
using System.Globalization;
using FoodTruckFrenzy.Lot;
using TMPro;
using UnityEngine;

namespace FoodTruckFrenzy.Hud.Style
{
    // The night's summary (phase B) and the results screen (phase R), built like vanilla's end-of-day summary (RM
    // EndOfDayPopupView.FirstUpdate: a TextElement description, a LabelElement heading, MoneyDisplayRow rows with a Line
    // divider, all on a PanelElement) but as a table with one row per truck:
    //   night:   Truck | Served | Lost | Change | Reputation | Earned (coins taken today; "-" if this machine missed the
    //            start of the day)
    //   results: Truck | Place | Reputation | Served | Lost | Money
    // The truck's name is in its colour; this machine's own truck has a band behind its row; an eliminated truck's row
    // is dimmed and says OUT. The footer is the timer ("Setup starts in 4s", "Back to HQ in 8s"). Unlike vanilla's popup
    // it takes no input and pauses nothing: it only shows while the host's flow is in that phase.
    public sealed class SummaryPanel
    {
        private const int Columns = 6;
        private const float NameWidth = 3.3f;
        private const float ColumnWidth = 1.3f;
        private const float Pad = 0.35f;
        private const float RowHeight = 0.44f;
        private const float HeaderHeight = 0.36f;
        private const float TitleHeight = 0.55f;
        private const float HeadingHeight = 0.6f;
        private const float FooterHeight = 0.5f;
        private static readonly float TableWidth = NameWidth + ((Columns - 1) * ColumnWidth);

        private static readonly string[] DayHeaders = { "Truck", "Served", "Lost", "Change", "Reputation", "Earned" };
        private static readonly string[] ResultHeaders = { "Truck", "Place", "Reputation", "Served", "Lost", "Money" };
        private static readonly Color Band = new Color(0.38f, 0.56f, 0.91f, 0.28f);

        private sealed class Row
        {
            public UiRect Band;
            public readonly UiText[] Cells = new UiText[Columns];
        }

        private readonly GameObject _root;
        private readonly UiPanel _panel;
        private readonly UiText _title;
        private readonly UiText _heading;
        private readonly UiText[] _headers = new UiText[Columns];
        private readonly Shapes.Line _divider;
        private readonly List<Row> _rows = new List<Row>();
        private readonly UiText _footer;
        private int _shownRows = -1;

        public SummaryPanel(Transform parent, NativeUi.Kit kit)
        {
            _root = new GameObject("FTF summary") { layer = parent.gameObject.layer };
            _root.transform.SetParent(parent, false);
            Transform t = _root.transform;
            _panel = new UiPanel(NativeUi.Add<Kitchen.Modules.PanelElement>(t));
            _title = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(t)).Style(TextAlignmentOptions.Midline, 2.0f);
            _heading = new UiText(NativeUi.Add<Kitchen.Modules.LabelElement>(t)).Style(TextAlignmentOptions.MidlineLeft, 2.8f);
            for (int c = 0; c < Columns; c++)
            {
                _headers[c] = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(t)).Style(c == 0 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline, 1.4f);
            }
            _divider = NativeUi.Copy(kit.Line, t);
            for (int r = 0; r < FtfLot.MaxTrucks; r++)
            {
                var row = new Row { Band = new UiRect(NativeUi.Copy(kit.Rect, t), 0.08f) };
                row.Band.Colour(Band);
                for (int c = 0; c < Columns; c++)
                {
                    row.Cells[c] = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(t)).Style(c == 0 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline, 1.9f);
                }
                _rows.Add(row);
            }
            _footer = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(t)).Style(TextAlignmentOptions.Midline, 1.8f);
        }

        public bool Visible => _root.activeSelf;

        public void Show(bool on)
        {
            if (_root.activeSelf != on)
            {
                _root.SetActive(on);
            }
        }

        // Centred on (0, centreY) in front of the HUD, sized for `rows` trucks.
        private void Layout(int rows, float centreY)
        {
            _shownRows = rows;
            float height = Pad + TitleHeight + HeadingHeight + HeaderHeight + 0.1f + (rows * RowHeight) + 0.15f + FooterHeight + Pad;
            float width = TableWidth + (2f * Pad);
            _root.transform.localPosition = new Vector3(0f, centreY, -2f);
            _panel.Place(0f, 0f, width, height);
            float left = -TableWidth / 2f;
            float y = (height / 2f) - Pad - (TitleHeight / 2f);
            _title.Place(0f, y, TableWidth, TitleHeight, -0.1f);
            y -= (TitleHeight / 2f) + (HeadingHeight / 2f);
            _heading.Place(0f, y, TableWidth, HeadingHeight, -0.1f);
            y -= (HeadingHeight / 2f) + (HeaderHeight / 2f);
            PlaceRow(_headers, left, y, HeaderHeight);
            y -= HeaderHeight / 2f;
            _divider.transform.localPosition = new Vector3(0f, y - 0.02f, -0.1f);
            _divider.Start = new Vector3(left, 0f, 0f);
            _divider.End = new Vector3(-left, 0f, 0f);
            y -= 0.1f + (RowHeight / 2f);
            for (int r = 0; r < _rows.Count; r++)
            {
                Row row = _rows[r];
                bool on = r < rows;
                row.Band.Show(false);
                foreach (UiText cell in row.Cells)
                {
                    cell.Show(on);
                }
                if (on)
                {
                    row.Band.Place(0f, y, TableWidth + 0.2f, RowHeight - 0.04f, -0.05f);
                    PlaceRow(row.Cells, left, y, RowHeight);
                    y -= RowHeight;
                }
            }
            y += RowHeight / 2f;
            _footer.Place(0f, y - 0.15f - (FooterHeight / 2f), TableWidth, FooterHeight, -0.1f);
        }

        private static void PlaceRow(UiText[] cells, float left, float y, float height)
        {
            float x = left;
            for (int c = 0; c < cells.Length; c++)
            {
                float w = c == 0 ? NameWidth : ColumnWidth;
                cells[c].Place(x + (w / 2f), y, w - 0.08f, height, -0.1f);
                x += w;
            }
        }

        // Phase B or R; anything else hides the panel. `earned`: coins each truck took today, if known.
        public void Refresh(HudState s, HudTexts texts, IDictionary<int, int> earned, ICollection<int> localTrucks, float centreY)
        {
            bool night = s.Phase == 'B';
            bool results = s.Phase == 'R';
            int count = night ? s.Banner.Count : results ? s.Results.Count : 0;
            Show(count > 0);
            if (count == 0)
            {
                return;
            }
            count = Mathf.Min(count, _rows.Count);
            if (count != _shownRows)
            {
                Layout(count, centreY);
            }
            string[] headers = night ? DayHeaders : ResultHeaders;
            for (int c = 0; c < Columns; c++)
            {
                _headers[c].Set("<color=#9FB4E6>" + headers[c] + (c == Columns - 1 ? " <sprite name=\"coin\" color=#FF9800>" : ""));
            }
            if (night)
            {
                _title.Set(texts.PanelTitle);
                _heading.Set("Trucks");
                for (int r = 0; r < count; r++)
                {
                    HudTruckDay d = s.Banner[r];
                    HudTruck t = Truck(s, d.Index);
                    string dim = d.Out ? "<alpha=#80>" : "";
                    string change = s.SuddenDeath ? "?" : Signed(d.RepChange);
                    string rep = t == null || t.Rep < 0 ? "?" : N(t.Rep);
                    string coins = earned != null && earned.TryGetValue(d.Index, out int e) ? N(e) : "-";
                    SetRow(_rows[r], localTrucks.Contains(d.Index), dim + NameText(t, d.Index), dim + N(d.Served), dim + N(d.Lost),
                        d.Out ? "<color=#FF6B6B>OUT</color>" : dim + change, dim + rep, dim + coins);
                }
            }
            else
            {
                _title.Set("Match over");
                _heading.Set(texts.PanelTitle);
                for (int r = 0; r < count; r++)
                {
                    HudTruckResult res = s.Results[r];
                    HudTruck t = Truck(s, res.Index);
                    string coins = s.Money.TryGetValue(res.Index, out int m) ? N(m) : "-";
                    SetRow(_rows[r], localTrucks.Contains(res.Index), NameText(t, res.Index), Place(res.Place), N(res.Rep), N(res.Served), N(res.Lost), coins);
                }
            }
            _footer.Set(texts.PanelFooter);
        }

        private static void SetRow(Row row, bool own, params string[] cells)
        {
            row.Band.Show(own);
            for (int c = 0; c < Columns; c++)
            {
                row.Cells[c].Set(cells[c]);
            }
        }

        private static HudTruck Truck(HudState s, int index)
        {
            foreach (HudTruck t in s.Trucks)
            {
                if (t.Index == index)
                {
                    return t;
                }
            }
            return null;
        }

        private static string NameText(HudTruck t, int index)
        {
            string name = t != null ? t.Name : $"Truck {index + 1}";
            Color c = t != null ? Color.HSVToRGB(0.05f * t.Hue, 0.75f, 0.75f) : Color.white;
            // Brighter than the stripe, so the name reads on the navy panel.
            Color.RGBToHSV(c, out float h, out float sat, out float v);
            return $"<color=#{ColorUtility.ToHtmlStringRGB(Color.HSVToRGB(h, sat * 0.8f, Mathf.Max(v, 0.95f)))}>{name}</color>";
        }

        private static string Signed(int v) => v > 0 ? $"<color=#6BD66B>+{N(v)}</color>" : v < 0 ? $"<color=#FF6B6B>{N(v)}</color>" : "0";

        private static string Place(int p)
        {
            string suffix = p % 100 >= 11 && p % 100 <= 13 ? "th" : (p % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
            return N(p) + suffix;
        }

        private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);

        public sealed class PanelReport
        {
            public bool visible;
            public string title;
            public string heading;
            public string footer;
            public List<string> headers = new List<string>();
            public List<RowReport> rows = new List<RowReport>();
        }

        public sealed class RowReport
        {
            // The row's cells left to right (fields, not a list: the harness serialises only so deep).
            public string c0;
            public string c1;
            public string c2;
            public string c3;
            public string c4;
            public string c5;
            public bool own;
        }

        public PanelReport Report()
        {
            var r = new PanelReport { visible = _root.activeInHierarchy, title = _title.Text, heading = _heading.Text, footer = _footer.Text };
            foreach (UiText h in _headers)
            {
                r.headers.Add(Plain(h.Text));
            }
            for (int i = 0; i < _shownRows && i < _rows.Count; i++)
            {
                UiText[] c = _rows[i].Cells;
                r.rows.Add(new RowReport
                {
                    own = _rows[i].Band.Shape.gameObject.activeSelf,
                    c0 = Plain(c[0].Text),
                    c1 = Plain(c[1].Text),
                    c2 = Plain(c[2].Text),
                    c3 = Plain(c[3].Text),
                    c4 = Plain(c[4].Text),
                    c5 = Plain(c[5].Text),
                });
            }
            return r;
        }

        // Text without rich-text tags, for test assertions.
        public static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            var sb = new System.Text.StringBuilder(text.Length);
            bool tag = false;
            foreach (char ch in text)
            {
                if (ch == '<')
                {
                    tag = true;
                }
                else if (ch == '>')
                {
                    tag = false;
                }
                else if (!tag)
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString().Trim();
        }
    }
}
