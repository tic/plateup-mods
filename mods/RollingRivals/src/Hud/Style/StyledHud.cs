using System;
using System.Collections.Generic;
using UnityEngine;

namespace RollingRivals.Hud.Style
{
    // The match HUD in vanilla's own look (user request 2026-11-26: "inherit the same visual style as the native menus"),
    // on every machine, from the same HudState RrHudView draws from: TruckStrip (reputation cards), Notices (phase line,
    // countdown) and SummaryPanel (night summary, results). Everything is built once from vanilla's UI prefabs
    // (NativeUi.TryKit) under vanilla's UI container, which the UI camera draws over the game like vanilla's HUD and
    // popups; text is only rewritten when a payload changed it. If building fails, Drawing stays false and RrHudView
    // keeps drawing its plain IMGUI HUD: for good when vanilla's kit is incomplete, and until the next match or RetrySeconds
    // when the UI container wasn't found yet or something threw (logged once each). Nothing exists outside a match: the
    // root is created on the first match payload and destroyed when the match ends.
    // Hidden, like the IMGUI HUD, while a vanilla menu or popup is open on this machine (RrHudView.MenuOrPopupOpen).
    public class StyledHud : MonoBehaviour
    {
        private const float SummaryCentreY = -0.4f;
        // v0.2.1: the top of RR's notice line, under vanilla's "Start day" title and ready-up ticks (which end about 2.9
        // units up), not under the truck cards, which no longer cover the centre column (TruckStrip).
        private const float NoticeTop = 2.75f;

        // True while the styled HUD is up and RrHudView's IMGUI drawing must stay off.
        public static bool Drawing { get; private set; }

        private const float RetrySeconds = 5f;

        private static StyledHud _instance;
        // Vanilla's kit is incomplete: it won't appear later, so the plain HUD stays for the session.
        private static bool _kitMissing;
        private static string _missing = "";
        // A passing failure (no UI container yet, an exception): retried in another match or after RetrySeconds.
        private static bool _paused;
        private static int _pausedMatch;
        private static float _retryAt;
        private static bool _warnedRoot;
        private static bool _warnedThrow;

        // Test hook (SetHidden): the styled HUD stays built but hidden, so a screenshot shows what vanilla draws under it.
        private static bool _testHidden;

        private GameObject _root;
        private Camera _camera;
        private TruckStrip _strip;
        private Notices _notices;
        private SummaryPanel _summary;
        private HudTexts _texts;
        private float _laidOutWidth = -1f;

        // Coins each truck took today (night summary "Earned"), as the host counts them (HudState.Takings: CRrLine.TakenToday,
        // customer payments only, so a purchase during service does not reduce it). A payload without them shows "-".
        private IDictionary<int, int> _earned;

        // The styled HUD rides the HUD view's object (one per machine), attached from RrHudView.Awake. A copy of a view object that already carries one (KitchenLib instantiates the view from a
        // template) keeps the copied component.
        public static void Attach(RrHudView view)
        {
            if (view != null && view.GetComponent<StyledHud>() == null)
            {
                view.gameObject.AddComponent<StyledHud>();
            }
        }

        private void LateUpdate()
        {
            // One styled HUD per machine: the first live one; any other removes itself (seen in game: two built at once).
            if (_instance != this)
            {
                if (_instance != null && _instance.isActiveAndEnabled)
                {
                    Destroy(this);
                    return;
                }
                _instance = this;
            }
            HudState s = RrHudClient.State;
            HudTexts texts = RrHudClient.Texts;
            if (s == null || !s.InMatch || s.Trucks.Count == 0 || texts == null || _kitMissing)
            {
                Off();
                return;
            }
            if (_paused)
            {
                if (s.MatchId == _pausedMatch && Time.unscaledTime < _retryAt)
                {
                    return;
                }
                _paused = false;
            }
            try
            {
                if (_root == null && !Build(s.MatchId))
                {
                    return;
                }
                bool show = !RrHudView.MenuOrPopupOpen() && !_testHidden;
                if (_root.activeSelf != show)
                {
                    _root.SetActive(show);
                }
                float width = NativeUiWidth();
                if (!Mathf.Approximately(width, _laidOutWidth) || _strip.Count != s.Trucks.Count)
                {
                    _laidOutWidth = width;
                    _strip.Layout(s.Trucks.Count, width);
                    _notices.Layout(NoticeTop);
                    _texts = null;
                }
                if (!ReferenceEquals(texts, _texts))
                {
                    _texts = texts;
                    _strip.Refresh(s, texts);
                    _notices.Refresh(s, texts);
                    _summary.Refresh(s, texts, EarnedToday(s), RrHudClient.LocalTrucks, SummaryCentreY);
                }
                Drawing = true;
            }
            catch (Exception ex)
            {
                Pause(s.MatchId, ref _warnedThrow, $"building or updating it threw {ex.GetType().Name}: {ex.Message}");
            }
        }

        private bool Build(int matchId)
        {
            if (!NativeUi.TryRoot(out Transform container, out Camera camera))
            {
                Pause(matchId, ref _warnedRoot, "vanilla's UI container was not found");
                return false;
            }
            if (!NativeUi.TryKit(out NativeUi.Kit kit, out string missing))
            {
                _missing = missing;
                _kitMissing = true;
                Debug.LogWarning($"[RR] HUD style: vanilla UI pieces missing: {missing}; the HUD keeps its plain look");
                Teardown();
                return false;
            }
            _camera = camera;
            _root = new GameObject("RR HUD (vanilla style)") { layer = container.gameObject.layer };
            _root.transform.SetParent(container, false);
            _strip = new TruckStrip(_root.transform, kit);
            _notices = new Notices(_root.transform);
            _summary = new SummaryPanel(_root.transform, kit);
            _laidOutWidth = -1f;
            _texts = null;
            Debug.Log("[RR] HUD style: built from vanilla's UI prefabs (panel, text, heading, Shapes rectangle and line)");
            return true;
        }

        private IDictionary<int, int> EarnedToday(HudState s)
        {
            _earned = s.Takings.Count > 0 ? s.Takings : null;
            return _earned;
        }

        // The screen's width in UI units (vanilla's own bounds for screen-space views, ViewHelpers.GetOrthoCameraBounds).
        private float NativeUiWidth() => _camera != null ? Kitchen.ViewHelpers.GetOrthoCameraBounds(_camera).size.x : 17.8f;

        // Outside a match: nothing of the styled HUD is left under vanilla's UI container.
        private void Off()
        {
            Drawing = false;
            if (_root != null)
            {
                Teardown();
            }
        }

        private void Pause(int matchId, ref bool warned, string why)
        {
            _paused = true;
            _pausedMatch = matchId;
            _retryAt = Time.unscaledTime + RetrySeconds;
            if (!warned)
            {
                warned = true;
                Debug.LogWarning($"[RR] HUD style: {why}; the HUD keeps its plain look for now and retries");
            }
            Teardown();
        }

        private void Teardown()
        {
            Drawing = false;
            if (_root != null)
            {
                Destroy(_root);
            }
            _root = null;
            _strip = null;
            _notices = null;
            _summary = null;
            _texts = null;
            _laidOutWidth = -1f;
        }

        private void OnDestroy()
        {
            if (_root != null)
            {
                Teardown();
            }
            if (_instance == this)
            {
                _instance = null;
            }
        }

        public sealed class StyleReport
        {
            // "vanilla" when the styled HUD is up, built from vanilla's prefabs; "fallback" when RrHudView draws its plain
            // look; "none" before the first match payload.
            public string look;
            public string missing;
            public bool rootActive;
            public float screenWidth;
            public List<TruckStrip.CardReport> cards;
            public string notice;
            public string countdown;
            // v0.2.1-D: the new card shown in vanilla's card element ("name | description"), or "".
            public string reveal;
            public SummaryPanel.PanelReport summary;
            // "truck:coins" for each truck whose takings today this machine knows.
            public List<string> earned;
        }

        // Test hook: hides (true) or shows (false) the styled HUD on this machine, to see vanilla's UI under it.
        public static string SetHidden(bool hidden)
        {
            _testHidden = hidden;
            return hidden ? "hidden" : "shown";
        }

        // Test hook (the harness's "call RollingRivals.Hud.Style.StyledHud.Report"): what this machine's styled HUD
        // shows, read back from its TextMeshPro texts (rich-text tags removed in the summary).
        public static StyleReport Report()
        {
            StyledHud h = _instance;
            var r = new StyleReport { look = _kitMissing || _paused ? "fallback" : Drawing ? "vanilla" : "none", missing = _missing };
            if (h == null || h._root == null)
            {
                return r;
            }
            r.rootActive = h._root.activeInHierarchy;
            r.screenWidth = h._laidOutWidth;
            r.cards = h._strip.Report();
            r.notice = SummaryPanel.Plain(h._notices.Line);
            r.countdown = h._notices.Countdown;
            r.reveal = SummaryPanel.Plain(h._notices.Reveal);
            r.summary = h._summary.Report();
            r.earned = new List<string>();
            foreach (KeyValuePair<int, int> e in h._earned ?? new Dictionary<int, int>())
            {
                r.earned.Add($"{e.Key}:{e.Value}");
            }
            return r;
        }
    }
}
