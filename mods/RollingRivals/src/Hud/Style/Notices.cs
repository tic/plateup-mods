using TMPro;
using UnityEngine;

namespace RollingRivals.Hud.Style
{
    // The phase notices, in vanilla's HUD look:
    //  - in the centre under vanilla's ready-up view (v0.2.1; was under the truck strip), a small vanilla panel with the phase line (HudTexts.Info: "Setup 1:45 · press ready to
    //    start", "Waiting for players", "Get ready"), led by a tag on the final day's setup ("Final day") and in sudden
    //    death ("Sudden death", also during service); hidden when there is nothing to say, and on the results screen,
    //    whose panel already says "Match over";
    //  - the countdown's number, large in the middle, in the HUD's large font (DayDisplayView's, looked up when the
    //    countdown first shows; the text font until it is found);
    //  - v0.2.1-D: at the start of the setup a card was drawn for, the card itself in the middle of the screen, drawn by
    //    vanilla's own card element (UnlockCardElement, what the card choice popup shows) from Cards.RrCardInfo.
    public sealed class Notices
    {
        private readonly UiPanel _panel;
        private readonly UiText _line;
        private readonly UiText _countdown;
        private readonly Kitchen.UnlockCardElement _card;
        private string _cardShown;
        private string _measured;
        private bool _largeFont;

        public Notices(Transform parent)
        {
            _panel = new UiPanel(NativeUi.Add<Kitchen.Modules.PanelElement>(parent));
            _line = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(parent)).Style(TextAlignmentOptions.Midline, 1.9f);
            _countdown = new UiText(NativeUi.Add<Kitchen.Modules.TextElement>(parent)).Style(TextAlignmentOptions.Midline, 30f, 10f);
            _panel.Colour(new Color(0.38f, 0.56f, 0.91f));
            _card = NativeUi.Add<Kitchen.UnlockCardElement>(parent);
            _card.gameObject.SetActive(false);
        }

        // The card shown now ("title | description"), or "".
        public string Reveal => _card != null && _card.gameObject.activeSelf && _card.CurrentCard != null
            ? _card.CurrentCard.Name + " | " + _card.CurrentCard.Description : "";

        public string Line => _line.Go.activeSelf ? _line.Text : "";

        public string Countdown => _countdown.Go.activeSelf ? _countdown.Text : "";

        public void Layout(float top)
        {
            _measured = null;
            _line.Place(0f, top - 0.3f, 8f, 0.42f, -0.6f);
            // Where the card choice popup puts its card (UnlockSelectPopupView: y -1.65 from its centre).
            _card.transform.localPosition = new Vector3(0f, -1.65f, -1f);
            _countdown.Place(0f, 1.3f, 6f, 3f, -0.6f);
        }

        public void Refresh(HudState s, HudTexts texts)
        {
            string tag = "";
            if ((s.SuddenDeath || s.SuddenDeathNext) && (s.Phase == 'S' || s.Phase == 'C' || s.Phase == 'V'))
            {
                tag = "<color=#FF6B6B>Sudden death</color>";
            }
            else if (s.Day == s.FinalDay && (s.Phase == 'S' || s.Phase == 'C'))
            {
                tag = "<color=#FFC814>Final day</color>";
            }
            string info = s.Phase == 'R' ? "" : texts.Info ?? "";
            string line = tag.Length > 0 && info.Length > 0 ? tag + "   ·   " + info : tag + info;
            bool on = line.Length > 0;
            _line.Show(on);
            _panel.Show(on);
            if (on && line != _measured)
            {
                _measured = line;
                _line.Set(line);
                // The panel hugs the text.
                float width = Mathf.Min(_line.Tmp.GetPreferredValues(line, 30f, 0.42f).x, 8f) + 0.6f;
                Vector3 p = _line.Go.transform.localPosition;
                _panel.Place(0f, p.y, width, 0.5f, p.z + 0.1f);
            }
            Cards.RrCardInfo card = string.IsNullOrEmpty(texts.RevealTitle) || s.Cards.Count == 0 ? null
                : Cards.RrCardInfo.For((Cards.RrCard)s.Cards[s.Cards.Count - 1].Card);
            if (_card.gameObject.activeSelf != (card != null))
            {
                _card.gameObject.SetActive(card != null);
            }
            if (card != null && _cardShown != card.Name)
            {
                _cardShown = card.Name;
                _card.SetUnlock(card);
                Debug.Log($"[RR] Card shown on this machine: {card.Name} (vanilla card element)");
            }
            if (card == null)
            {
                _cardShown = null;
            }
            bool counting = s.Phase == 'C';
            _countdown.Show(counting);
            if (counting)
            {
                if (!_largeFont && NativeUi.LargeFont() is TMP_FontAsset font)
                {
                    _largeFont = true;
                    _countdown.Tmp.font = font;
                }
                _countdown.Set(texts.Countdown);
            }
        }
    }
}
