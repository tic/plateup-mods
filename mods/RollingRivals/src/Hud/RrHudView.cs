using System;
using System.Collections.Generic;
using System.Reflection;
using RollingRivals.Lot;
using HarmonyLib;
using Kitchen;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Hud
{
    // What this machine knows about the match, from the host's HUD payload (HudWire), and everything the client changes
    // in vanilla's own HUD during a match. Every machine, the host included (the host's views get the payload straight
    // from LocalViewRouter, the same UpdateData code a remote client runs; only the network serialisation is skipped).
    public static class RrHudClient
    {
        public sealed class PopupRecord
        {
            public int truck;
            public int delta;
            public bool shown;
        }

        // Test hook result (the harness's "call RollingRivals.Hud.RrHudClient.Report").
        public sealed class HudReport
        {
            public bool inMatch;
            public int matchId;
            public string phase;
            public int seconds;
            public int day;
            public int finalDay;
            public bool suddenDeath;
            public bool suddenDeathNext;
            public int winner;
            public int payloads;
            public int lastLength;
            public string lastError;
            public List<int> localTrucks = new List<int>();
            public List<HudTruck> trucks = new List<HudTruck>();
            public List<HudTruckDay> banner = new List<HudTruckDay>();
            public List<HudTruckResult> results = new List<HudTruckResult>();
            public List<PopupRecord> popups = new List<PopupRecord>();
            // Milestone F: customer payment popups this machine got (delta = amount), and whether it showed them.
            public List<PopupRecord> payments = new List<PopupRecord>();
            public string dayLabel;
            // The line under the strip (no "Day X / N": that is dayLabel, top right).
            public string info;
            // v0.2.1-D: the cards line, the reveal and the cards as received ("day:id").
            public string cardsLine;
            public string revealTitle;
            public string revealText;
            public bool cardReveal;
            public List<string> cards = new List<string>();
            public string moneyText;
            public int parametersHidden;
            public bool hiddenByMenu;
            // Sudden death's night lighting held on this machine, and the global _NightFade now (1 = dark).
            public bool suddenDeathDark;
            public float nightFade;
        }

        private const int KeepPopups = 30;

        private static readonly FieldInfo DayField = AccessTools.Field(typeof(DayDisplayView), "Day");
        private static readonly FieldInfo PreparationField = AccessTools.Field(typeof(DayDisplayView), "Preparation");
        private static readonly FieldInfo MoneyField = AccessTools.Field(typeof(MoneyDisplayView), "MoneyNumber");

        public static HudState State { get; private set; }
        public static HudTexts Texts { get; private set; }
        public static bool InMatch => State != null && State.InMatch;
        public static readonly HashSet<int> LocalTrucks = new HashSet<int>();

        private static readonly List<PopupRecord> Popups = new List<PopupRecord>();
        private static int _payloads;
        private static int _lastLength;
        private static string _lastError = "";
        private static string _dayLabel = "";
        private static string _moneyText = "";
        private static int _parametersHidden;
        private static int _loggedMatch;
        private static bool _warnedLabels;

        public static void Receive(string text)
        {
            _payloads++;
            _lastLength = text?.Length ?? 0;
            if (!HudWire.TryDecode(text, out HudState state, out string error))
            {
                if (error != _lastError)
                {
                    Debug.LogWarning($"[RR] HUD payload not understood ({error}); is RR the same version as the host's?");
                }
                _lastError = error;
                return;
            }
            _lastError = "";
            bool entering = state.InMatch && (State == null || !State.InMatch || State.MatchId != state.MatchId);
            State = state;
            Texts = HudTexts.Build(state);
            // v0.2.1-D: RR cards in vanilla's pause-menu card list.
            Cards.RrPauseCards.Sync();
            LocalTrucks.Clear();
            foreach (KeyValuePair<int, int> p in state.PlayerTruck)
            {
                if (p.Value >= 0 && IsLocal(p.Key))
                {
                    LocalTrucks.Add(p.Value);
                }
            }
            if (entering)
            {
                Popups.Clear();
                Payments.Clear();
                PopupVisibility.NewMatch();
                _parametersHidden = 0;
                if (_loggedMatch != state.MatchId)
                {
                    _loggedMatch = state.MatchId;
                    Debug.Log($"[RR] HUD: match {state.MatchId}, {state.Trucks.Count} trucks, first payload {_lastLength} characters");
                }
            }
            if (!state.InMatch)
            {
                return;
            }
            HideParameters();
            ApplyDayLabel(UnityEngine.Object.FindObjectOfType<DayDisplayView>());
            ApplyMoney(UnityEngine.Object.FindObjectOfType<MoneyDisplayView>());
        }

        // Vanilla's "Expected Groups" panel (RM ParametersDisplayView) means nothing in a match.
        public static void HideParameters()
        {
            foreach (ParametersDisplayView view in UnityEngine.Object.FindObjectsOfType<ParametersDisplayView>())
            {
                Hide(view);
            }
        }

        public static void Hide(ParametersDisplayView view)
        {
            if (view != null && view.gameObject.activeSelf)
            {
                view.gameObject.SetActive(false);
                _parametersHidden++;
            }
        }

        // Vanilla's day label (KM DayDisplayView: private TextMeshPro Day and Preparation) shows "Day X / N", or
        // "Sudden death"; the setup timer is drawn by RrHudView.
        public static void ApplyDayLabel(DayDisplayView view)
        {
            if (view == null || !InMatch)
            {
                return;
            }
            _dayLabel = State.SuddenDeath || (State.SuddenDeathNext && (State.Phase == 'S' || State.Phase == 'C')) ? "Sudden death" : $"Day {State.Day} / {State.FinalDay}";
            bool ok = HudText.Set(DayField?.GetValue(view), _dayLabel);
            ok &= HudText.Set(PreparationField?.GetValue(view), "");
            WarnLabels(ok, "day");
        }

        // Your own truck's money where vanilla shows money (RM MoneyDisplayView: private TextMeshPro MoneyNumber). A
        // spectator with no truck sees "-". Until milestone F every truck's money is the shared SMoney.
        public static void ApplyMoney(MoneyDisplayView view)
        {
            if (view == null || !InMatch)
            {
                return;
            }
            int own = -1;
            foreach (int t in LocalTrucks)
            {
                own = own < 0 ? t : Math.Min(own, t);
            }
            _moneyText = own >= 0 && State.Money.TryGetValue(own, out int money) ? money.ToString() : "-";
            WarnLabels(HudText.Set(MoneyField?.GetValue(view), _moneyText), "money");
        }

        public static void RecordPopup(int truck, int delta, bool shown)
        {
            Popups.Add(new PopupRecord { truck = truck, delta = delta, shown = shown });
            if (Popups.Count > KeepPopups)
            {
                Popups.RemoveAt(0);
            }
            Debug.Log($"[RR] Reputation popup truck {truck} {(delta > 0 ? "+" : "")}{delta}: {(shown ? "shown" : "hidden")} (this machine's trucks: {string.Join(",", LocalTrucks)})");
        }

        private static readonly List<PopupRecord> Payments = new List<PopupRecord>();

        public static void RecordPayment(int truck, int amount, bool shown)
        {
            Payments.Add(new PopupRecord { truck = truck, delta = amount, shown = shown });
            if (Payments.Count > KeepPopups)
            {
                Payments.RemoveAt(0);
            }
            Debug.Log($"[RR] Payment popup truck {truck} +{amount}: {(shown ? "shown" : "hidden")} (this machine's trucks: {string.Join(",", LocalTrucks)})");
        }

        // Test hook: what this machine's HUD knows and did.
        public static HudReport Report()
        {
            var r = new HudReport
            {
                inMatch = InMatch,
                payloads = _payloads,
                lastLength = _lastLength,
                lastError = _lastError,
                localTrucks = new List<int>(LocalTrucks),
                popups = new List<PopupRecord>(Popups),
                payments = new List<PopupRecord>(Payments),
                dayLabel = _dayLabel,
                info = Texts?.Info,
                cardsLine = Texts?.Cards,
                revealTitle = Texts?.RevealTitle,
                revealText = Texts?.RevealText,
                moneyText = _moneyText,
                parametersHidden = _parametersHidden,
                hiddenByMenu = RrHudView.HiddenByMenu,
                suddenDeathDark = SuddenDeathLighting.Active,
                nightFade = SuddenDeathLighting.CurrentFade,
            };
            if (State != null)
            {
                r.matchId = State.MatchId;
                r.phase = State.Phase.ToString();
                r.seconds = State.Seconds;
                r.day = State.Day;
                r.finalDay = State.FinalDay;
                r.suddenDeath = State.SuddenDeath;
                r.suddenDeathNext = State.SuddenDeathNext;
                r.winner = State.Winner;
                r.trucks = State.Trucks;
                r.banner = State.Banner;
                r.results = State.Results;
                r.cardReveal = State.CardReveal;
                foreach (HudCard c in State.Cards)
                {
                    r.cards.Add($"{c.Day}:{c.Card}");
                }
            }
            return r;
        }

        private static void WarnLabels(bool ok, string which)
        {
            if (!ok && !_warnedLabels)
            {
                _warnedLabels = true;
                Debug.LogWarning($"[RR] HUD: vanilla {which} label not found; it keeps vanilla's text");
            }
        }

        private static bool IsLocal(int player)
        {
            try
            {
                return Players.Main.Get(player).IsLocalUser;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    // The RR HUD view (one per machine, kept alive by KitchenLib's ViewCreator for SRrHudChannel). It receives the host's
    // payload as vanilla AchievementDistributionView.ViewData (UpdatableObjectView routes by view identifier and then by
    // data type, so the vanilla achievement view never sees it) and draws with IMGUI, like ARM's Order Display HUD:
    //  - top strip: one box per truck with its stripe colour, name, reputation bar ("?" in sudden death), line length;
    //    a truck that is out is greyed, one without crew says so;
    //  - under it: "Day X / N" (or "SUDDEN DEATH") and the setup timer;
    //  - the countdown, large in the middle;
    //  - the night banner with each truck's day, and the results screen.
    public class RrHudView : UpdatableObjectView<AchievementDistributionView.ViewData>
    {
        public const string ViewTypeName = "RollingRivals.Hud";

        private GUIStyle _label;
        private GUIStyle _small;
        private GUIStyle _centre;
        private GUIStyle _big;
        private GUIStyle _title;
        private float _styledFor = -1f;

        protected override void UpdateData(AchievementDistributionView.ViewData data)
        {
            RrHudClient.Receive(data.Achievement);
        }

        // The vanilla-looking HUD (Style/StyledHud) rides this object from its creation.
        private void Awake() => Style.StyledHud.Attach(this);

        // Sudden death's dark scene (SuddenDeathLighting).
        private void Update() => SuddenDeathLighting.Tick();

        private void OnGUI()
        {
            HudState s = RrHudClient.State;
            HudTexts texts = RrHudClient.Texts;
            if (s == null || !s.InMatch || s.Trucks.Count == 0 || texts == null)
            {
                return;
            }
            // Nothing over a vanilla menu or popup: the pause menu locks this player's input, a popup that captures input
            // takes the global lock (the same signals vanilla views and ChefView use).
            if (Event.current.type == UnityEngine.EventType.Layout)
            {
                _hidden = MenuOrPopupOpen();
                HiddenByMenu = _hidden;
            }
            // The vanilla-looking HUD (Style/StyledHud) draws instead; this plain look is its fallback.
            if (_hidden || Style.StyledHud.Drawing)
            {
                return;
            }
            float k = Mathf.Max(0.5f, Screen.height / 1080f);
            Styles(k);
            float boxW = 270f * k;
            float boxH = 74f * k;
            float gap = 10f * k;
            float x = (Screen.width - (s.Trucks.Count * (boxW + gap)) + gap) / 2f;
            // Below vanilla's own top-centre bar (the day's progress markers), which is about 60 px high at 1080p.
            float y = 84f * k;
            for (int i = 0; i < s.Trucks.Count; i++)
            {
                Truck(new Rect(x, y, boxW, boxH), s.Trucks[i], texts.Trucks[i], s, k);
                x += boxW + gap;
            }
            GUI.color = Color.white;
            Shadowed(new Rect(0f, y + boxH + (4f * k), Screen.width, 32f * k), texts.Info, _centre);
            // v0.2.1-D: the new card's reveal (the styled HUD shows it as a vanilla card).
            if (texts.RevealTitle.Length > 0)
            {
                Shadowed(new Rect(0f, Screen.height * 0.25f, Screen.width, 60f * k), texts.RevealTitle, _title);
                Shadowed(new Rect(0f, (Screen.height * 0.25f) + (60f * k), Screen.width, 40f * k), texts.RevealText, _centre);
            }
            if (s.Phase == 'C')
            {
                Shadowed(new Rect(0f, Screen.height * 0.3f, Screen.width, 200f * k), texts.Countdown, _big);
            }
            else if (s.Phase == 'B' || s.Phase == 'R')
            {
                Panel(texts.PanelTitle, texts.PanelRows, texts.PanelFooter, k);
            }
        }

        private bool _hidden;

        // What the last GUI layout decided (test hook RrHudClient.Report).
        public static bool HiddenByMenu { get; private set; }

        private static readonly FieldInfo PlayersField = AccessTools.Field(typeof(Controllers.BaseInputSource), "Players");

        // True while a vanilla menu or popup is up on this machine: the global input lock (popups capturing everyone's
        // input), or any local player's own lock (the pause menu, text input).
        // Asked by OnGUI and StyledHud every frame: worked out once per frame.
        internal static bool MenuOrPopupOpen()
        {
            if (_menuFrame != Time.frameCount)
            {
                _menuFrame = Time.frameCount;
                _menuOpen = MenuOrPopupOpenNow();
            }
            return _menuOpen;
        }

        private static int _menuFrame = -1;
        private static bool _menuOpen;

        private static bool MenuOrPopupOpenNow()
        {
            if (PopupViewOpen())
            {
                return true;
            }
            if (!(Controllers.InputSourceIdentifier.DefaultInputSource is Controllers.BaseInputSource source))
            {
                return false;
            }
            if (source.GlobalLock.IsLocked)
            {
                return true;
            }
            if (PlayersField?.GetValue(source) is System.Collections.IDictionary players)
            {
                foreach (object value in players.Values)
                {
                    if (value is Controllers.PlayerData data && data.Lock != null && data.Lock.IsLocked)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // Vanilla popups lock nothing on the client (their CCaptureInput works on the host's ECS input); they are views.
        // Checked a few times a second: an active generic choice popup (quit, abandon, recipe), the end-of-day summary,
        // a card choice or another dismissable popup.
        private static float _nextPopupScan;
        private static bool _popupOpen;

        private static bool PopupViewOpen()
        {
            if (Time.unscaledTime < _nextPopupScan)
            {
                return _popupOpen;
            }
            _nextPopupScan = Time.unscaledTime + 0.25f;
            _popupOpen = UnityEngine.Object.FindObjectOfType<GenericChoiceView>() != null || UnityEngine.Object.FindObjectOfType<EndOfDayPopupView>() != null
                || UnityEngine.Object.FindObjectOfType<UnlockSelectPopupView>() != null || UnityEngine.Object.FindObjectOfType<GenericPopupView>() != null;
            return _popupOpen;
        }

        private void Truck(Rect r, HudTruck t, HudTexts.TruckText text, HudState s, float k)
        {
            float alpha = t.State == 'o' ? 0.45f : 1f;
            Fill(r, new Color(0f, 0f, 0f, 0.65f * alpha));
            Fill(new Rect(r.x, r.y, 10f * k, r.height), WithAlpha(text.Stripe, alpha));
            GUI.color = new Color(1f, 1f, 1f, alpha);
            float inner = r.x + (18f * k);
            float width = r.width - (26f * k);
            // Milestone H's names can be long ("Hook Line and Diesel"): the name gets what the status leaves, clipped.
            float statusWidth = string.IsNullOrEmpty(text.Status) ? 0f : StatusWidth(text.Status) + (8f * k);
            GUI.Label(new Rect(inner, r.y + (4f * k), width - statusWidth, 26f * k), t.Name, _label);
            GUI.Label(new Rect(inner, r.y + (4f * k), width, 26f * k), text.Status, _small);
            var bar = new Rect(inner, r.y + (38f * k), width, 24f * k);
            Fill(bar, new Color(0.25f, 0.25f, 0.25f, 0.9f * alpha));
            if (t.Rep >= 0)
            {
                float share = Mathf.Clamp01(t.Rep / (float)Mathf.Max(1, s.MaxRep));
                Color fill = share > 0.5f ? new Color(0.35f, 0.8f, 0.35f) : share > 0.25f ? new Color(0.95f, 0.75f, 0.2f) : new Color(0.9f, 0.25f, 0.25f);
                Fill(new Rect(bar.x, bar.y, bar.width * share, bar.height), WithAlpha(fill, alpha));
            }
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(bar, text.Rep, _centre);
            GUI.color = Color.white;
        }

        private void Panel(string title, List<string> rows, string footer, float k)
        {
            float w = 760f * k;
            float line = 40f * k;
            float h = (line * (rows.Count + 2)) + (70f * k);
            var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            Fill(r, new Color(0f, 0f, 0f, 0.75f));
            GUI.Label(new Rect(r.x, r.y + (14f * k), w, 50f * k), title, _title);
            float y = r.y + (70f * k);
            foreach (string row in rows)
            {
                GUI.Label(new Rect(r.x + (30f * k), y, w - (60f * k), line), row, _label);
                y += line;
            }
            GUI.Label(new Rect(r.x, y + (10f * k), w, line), footer, _centre);
        }

        private static void Fill(Rect r, Color c)
        {
            Color before = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = before;
        }

        // The status text's width, measured once per text and font size (statuses are a handful of short strings).
        private readonly System.Collections.Generic.Dictionary<string, float> _statusWidths = new System.Collections.Generic.Dictionary<string, float>();
        private int _statusFontSize = -1;

        private float StatusWidth(string status)
        {
            if (_small.fontSize != _statusFontSize)
            {
                _statusWidths.Clear();
                _statusFontSize = _small.fontSize;
            }
            if (!_statusWidths.TryGetValue(status, out float w))
            {
                w = _small.CalcSize(new GUIContent(status)).x;
                _statusWidths[status] = w;
            }
            return w;
        }

        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

        private void Shadowed(Rect r, string text, GUIStyle style)
        {
            Color before = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
            GUI.color = before;
            GUI.Label(r, text, style);
        }

        private void Styles(float k)
        {
            if (_label != null && Mathf.Approximately(_styledFor, k))
            {
                return;
            }
            _styledFor = k;
            _label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22f * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, wordWrap = false };
            _label.normal.textColor = Color.white;
            _small = new GUIStyle(_label) { fontSize = Mathf.RoundToInt(18f * k), fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleRight };
            _centre = new GUIStyle(_label) { alignment = TextAnchor.MiddleCenter };
            _big = new GUIStyle(_label) { fontSize = Mathf.RoundToInt(160f * k), alignment = TextAnchor.MiddleCenter };
            _title = new GUIStyle(_label) { fontSize = Mathf.RoundToInt(34f * k), alignment = TextAnchor.MiddleCenter };
        }
    }

    // Client patches on vanilla HUD views during a match (RrHudClient.InMatch, from the host's payload):
    //  - ParametersDisplayView ("Expected Groups"): hidden;
    //  - DayDisplayView: "Day X / N" (or "Sudden death") instead of vanilla's day and "Preparation";
    //  - MoneyDisplayView: vanilla's update skipped; RrHudClient writes your own truck's money (the seam for milestone F).
    [HarmonyPatch(typeof(ParametersDisplayView), "UpdateData")]
    public static class HideParametersInMatch
    {
        public static void Postfix(ParametersDisplayView __instance)
        {
            if (RrHudClient.InMatch)
            {
                RrHudClient.Hide(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(DayDisplayView), "UpdateData")]
    public static class DayLabelInMatch
    {
        public static void Postfix(DayDisplayView __instance) => RrHudClient.ApplyDayLabel(__instance);
    }

    [HarmonyPatch(typeof(MoneyDisplayView), "UpdateData")]
    public static class MoneyInMatch
    {
        public static bool Prefix(MoneyDisplayView __instance)
        {
            if (!RrHudClient.InMatch)
            {
                return true;
            }
            RrHudClient.ApplyMoney(__instance);
            return false;
        }
    }

    // Test hooks (the harness's "call"; host): a real vanilla popup opened the way PopupUtilities opens every generic choice
    // popup (CPopup + CCaptureInput { AllUsers } + a GenericChoicePopup view), to check that RrMatchFlow holds its timers
    // and the HUD hides while one is open; and closing it again (CPopup.Dismiss, which vanilla DestroyDismissedPopups
    // acts on). The QuitToLobby popup is used because its view needs no extra data; nobody answers it.
    public static class HudTestHooks
    {
        public static string OpenCapturingPopup()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            Entity e = world.GetExistingSystem<PopupUtilities>().CreateGenericPopup(GenericChoiceType.AcceptOrCancel, KitchenData.PopupType.QuitToLobby, PopupLocation.Centre);
            world.EntityManager.AddComponent<CRrTestPopup>(e);
            Debug.Log($"[RR] Test hook: input-capturing popup opened ({world.EntityManager.HasComponent<CCaptureInput>(e)})");
            return "opened";
        }

        public static string CloseCapturingPopup()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using EntityQuery popups = em.CreateEntityQuery(ComponentType.ReadOnly<CRrTestPopup>(), ComponentType.ReadWrite<CPopup>());
            using Unity.Collections.NativeArray<Entity> entities = popups.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in entities)
            {
                CPopup popup = em.GetComponentData<CPopup>(e);
                popup.Dismiss = true;
                em.SetComponentData(e, popup);
            }
            Debug.Log($"[RR] Test hook: {entities.Length} input-capturing test popups closed");
            return entities.Length.ToString();
        }
    }

    // Tags HudTestHooks' popup.
    public struct CRrTestPopup : IComponentData
    {
    }
}
