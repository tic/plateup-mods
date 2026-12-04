using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.GrabberEditing
{
    // Host-side state of one open picker: which player is picking for which grabber. One entity per open picker, so
    // several players can pick at once (one picker per player, one per grabber). Session is unique for the whole
    // process (PickerState.NextSession), so an answer or a cached item list from an earlier picker, an earlier
    // restaurant or an earlier run can never be taken for this one.
    public struct CSmartGrabberPicker : IComponentData, IModComponent
    {
        public int Session;
        public int Player;
        public Entity Grabber;
        public float OpenedAt;
    }

    // The singleton KitchenLib's ViewCreator keeps alive (with CRequiresView) so every client has a picker view.
    public struct SAP2PickerChannel : IComponentData, IModComponent
    {
    }

    // Opened by GrabberHoldAct (hold Act on a smart grabber during prep).
    public static class PickerState
    {
        // A picker left open this long (say, by a client that disconnected) is closed by the host.
        public const float Timeout = 120f;

        // Never reset, so sessions stay unique across restaurants and runs in one process. Seeded from the clock so a
        // restarted host is unlikely to reuse a session a client still remembers answering.
        private static int _nextSession = (Environment.TickCount & 0x3FFFFFFF) + 1;

        public static int NextSession() => _nextSession++;

        public static List<(Entity Entity, CSmartGrabberPicker State)> All(EntityManager em)
        {
            List<(Entity, CSmartGrabberPicker)> all = new List<(Entity, CSmartGrabberPicker)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CSmartGrabberPicker>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                all.Add((e, em.GetComponentData<CSmartGrabberPicker>(e)));
            }
            return all;
        }

        // The player entity with this CPlayer.ID, or Entity.Null.
        public static Entity PlayerEntity(EntityManager em, int playerId)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>());
            using NativeArray<Entity> players = query.ToEntityArray(Allocator.Temp);
            foreach (Entity p in players)
            {
                if (em.GetComponentData<CPlayer>(p).ID == playerId)
                {
                    return p;
                }
            }
            return Entity.Null;
        }

        // Opens a picker for the player on the grabber, unless the player already has one open or another player is
        // editing this grabber (the second player is refused; see docs/DEVELOPMENT.md). Returns the session, or 0.
        public static int TryOpen(EntityManager em, int player, Entity grabber, float now)
        {
            foreach ((Entity _, CSmartGrabberPicker open) in All(em))
            {
                if (open.Player == player || open.Grabber == grabber)
                {
                    return 0;
                }
            }
            int session = NextSession();
            Entity e = em.CreateEntity(typeof(CSmartGrabberPicker));
            em.SetComponentData(e, new CSmartGrabberPicker { Session = session, Player = player, Grabber = grabber, OpenedAt = now });
            return session;
        }
    }

    // Vanilla's "no filter" is CConveyPushItems.SpecificType == 0 (what a new smart grabber has; GrabItems skips the
    // filter check for 0). But vanilla never clears a filter on a live grabber, so ConveyItemsView.UpdateData, seeing
    // SmartFilter change to 0, calls GameData.Main.GetPrefab(0) -> Prefabs[0] -> KeyNotFoundException, and the grabber
    // keeps showing the old item. Giving Prefabs an empty object at key 0 makes that swap the icon for nothing. Runs on
    // every machine (from the picker view, which every client has), since the grabber's view is client side.
    public static class EmptyFilterPrefab
    {
        private static GameObject _empty;

        public static void Ensure()
        {
            Dictionary<int, GameObject> prefabs = KitchenData.GameData.Main?.Prefabs;
            if (prefabs == null || prefabs.ContainsKey(0))
            {
                return;
            }
            if (_empty == null)
            {
                _empty = new GameObject("AP2 empty smart grabber filter");
                _empty.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(_empty);
            }
            prefabs[0] = _empty;
        }
    }

    // The picker's messages, packed into strings so they can ride on vanilla MessagePack types. The game's IViewData and
    // IResponseData unions are pre-generated and only know vanilla structs: a mod struct is written as nil and never
    // reaches the other machine. See docs/GAME_INTERNALS.md "Views and client -> host answers".
    public static class PickerWire
    {
        private const string ViewTag = "AP2SGP2";
        private const string AnswerTag = "AP2SGA1";

        // One open picker. The view carries every open picker; each machine opens the ones for its local players.
        public struct ViewState
        {
            public int Session;
            public int Player;
            public int Current;
            public int[] Available;
        }

        public struct Answer
        {
            public int Session;
            // 0 clears the filter.
            public int ItemID;
            public bool Cancelled;
        }

        // AP2SGP2|session:player:current:id.id.id|session:player:current:id.id...
        public static string Encode(List<ViewState> states)
        {
            IEnumerable<string> entries = states.Select(s => string.Join(":", Num(s.Session), Num(s.Player), Num(s.Current),
                string.Join(".", (s.Available ?? Array.Empty<int>()).Select(Num))));
            return string.Join("|", new[] { ViewTag }.Concat(entries));
        }

        public static bool TryDecode(string text, out List<ViewState> states)
        {
            states = null;
            string[] parts = text?.Split('|');
            if (parts == null || parts.Length < 1 || parts[0] != ViewTag)
            {
                return false;
            }
            states = new List<ViewState>();
            for (int p = 1; p < parts.Length; p++)
            {
                string[] f = parts[p].Split(':');
                ViewState s = default;
                if (f.Length != 4 || !TryNum(f[0], out s.Session) || !TryNum(f[1], out s.Player) || !TryNum(f[2], out s.Current))
                {
                    return false;
                }
                List<int> available = new List<int>();
                foreach (string part in f[3].Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (TryNum(part, out int id))
                    {
                        available.Add(id);
                    }
                }
                s.Available = available.ToArray();
                states.Add(s);
            }
            return true;
        }

        public static string Encode(Answer a) => string.Join("|", AnswerTag, Num(a.Session), Num(a.ItemID), a.Cancelled ? "1" : "0");

        public static bool TryDecode(string text, out Answer a)
        {
            a = default;
            string[] parts = text?.Split('|');
            if (parts == null || parts.Length != 4 || parts[0] != AnswerTag || !TryNum(parts[1], out a.Session) || !TryNum(parts[2], out a.ItemID))
            {
                return false;
            }
            a.Cancelled = parts[3] == "1";
            return true;
        }

        private static string Num(int i) => i.ToString(CultureInfo.InvariantCulture);

        private static bool TryNum(string s, out int i) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out i);
    }

    // The picker's view. Every client (the host included) has one, attached to the SAP2PickerChannel view.
    // Host -> clients: every open picker as a string in AchievementDistributionView.ViewData (a vanilla IViewData).
    // Clients -> host: answers as strings in NameplateView.ResponseData (a vanilla IResponseData). The host's
    // PerformCommandRouter hands that to NameplateView.UpdateView, which keeps responses per view identifier until the
    // system owning that identifier takes them, so UpdateView below takes ours out of its list.
    // A menu opens only on the machine whose local player held Act, inside that machine's pause view (see
    // SmartGrabberPickerMenu). A machine has one pause view, so two local players on one machine can't pick at once.
    public class SmartGrabberPickerView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
    {
        public const string ViewTypeName = "AutomationPhase2.SmartGrabberPickerView";

        // Host side: publishes the open pickers to every client and applies answers to the grabbers.
        public class UpdateView : ViewSystemBase, IModSystem
        {
            // Resend even when unchanged, so a view created late (a client joining) still catches up.
            private const float ResendEvery = 1f;

            private static readonly FieldInfo CarrierUpdates = typeof(ResponsiveViewSystemBase<NameplateView.ViewData, NameplateView.ResponseData>)
                .GetField("Updates", BindingFlags.Instance | BindingFlags.NonPublic);

            private EntityQuery Views;
            // Item list per open session, computed when the session is first seen and dropped when it closes. Keyed by
            // session (unique per process), so nothing carries over to another restaurant or run.
            private readonly Dictionary<int, int[]> _available = new Dictionary<int, int[]>();
            private readonly Dictionary<ViewIdentifier, (string Text, float At)> _sent = new Dictionary<ViewIdentifier, (string, float)>();
            private IHandleStateUpdates _carrier;
            private bool _warned;

            // For tests: the item list the host sends for a session, or null.
            public int[] AvailableFor(int session) => _available.TryGetValue(session, out int[] a) ? a : null;

            protected override void Initialise()
            {
                base.Initialise();
                Views = GetEntityQuery(ComponentType.ReadOnly<SAP2PickerChannel>(), ComponentType.ReadOnly<CLinkedView>());
            }

            protected override void OnUpdate()
            {
                if (!AP2Features.IsOn(EntityManager, AP2Features.SmartGrabberPicker))
                {
                    return;
                }
                float now = UnityEngine.Time.realtimeSinceStartup;
                List<(Entity Entity, CSmartGrabberPicker State)> open = new List<(Entity, CSmartGrabberPicker)>();
                foreach ((Entity e, CSmartGrabberPicker state) in PickerState.All(EntityManager))
                {
                    if (now - state.OpenedAt > PickerState.Timeout || !EntityManager.Exists(state.Grabber))
                    {
                        EntityManager.DestroyEntity(e);
                        continue;
                    }
                    open.Add((e, state));
                }
                HashSet<int> sessions = new HashSet<int>(open.Select(o => o.State.Session));
                foreach (int stale in _available.Keys.Where(k => !sessions.Contains(k)).ToList())
                {
                    _available.Remove(stale);
                }
                List<PickerWire.ViewState> states = new List<PickerWire.ViewState>();
                foreach ((Entity _, CSmartGrabberPicker state) in open)
                {
                    if (!_available.TryGetValue(state.Session, out int[] available))
                    {
                        available = PickerCatalog.AvailableFor(EntityManager, Data, state.Grabber, PickerState.PlayerEntity(EntityManager, state.Player));
                        _available[state.Session] = available;
                    }
                    states.Add(new PickerWire.ViewState
                    {
                        Session = state.Session,
                        Player = state.Player,
                        Current = Require(state.Grabber, out CConveyPushItems push) ? push.SpecificType : 0,
                        Available = available,
                    });
                }
                string text = PickerWire.Encode(states);

                using NativeArray<Entity> views = Views.ToEntityArray(Allocator.Temp);
                foreach (Entity v in views)
                {
                    ViewIdentifier id = EntityManager.GetComponentData<CLinkedView>(v).Identifier;
                    if (!_sent.TryGetValue(id, out (string Text, float At) last) || last.Text != text || now - last.At > ResendEvery)
                    {
                        SendUpdate(id, new AchievementDistributionView.ViewData { Achievement = text });
                        _sent[id] = (text, now);
                    }

                    foreach (PickerWire.Answer answer in TakeAnswers(id))
                    {
                        int i = open.FindIndex(o => o.State.Session == answer.Session);
                        if (i < 0)
                        {
                            continue;
                        }
                        if (!answer.Cancelled)
                        {
                            Apply(open[i].State.Grabber, answer.ItemID);
                        }
                        EntityManager.DestroyEntity(open[i].Entity);
                        open.RemoveAt(i);
                    }
                }
            }

            // Takes this view's answers out of NameplateView.UpdateView's response list. PerformCommandRouter keeps one
            // handler per response type, the last system in World.Systems with that HandleType, so look it up the same way.
            private List<PickerWire.Answer> TakeAnswers(ViewIdentifier id)
            {
                List<PickerWire.Answer> answers = new List<PickerWire.Answer>();
                if (_carrier == null)
                {
                    foreach (ComponentSystemBase system in World.Systems)
                    {
                        if (system is IHandleStateUpdates handler && handler.HandleType == typeof(NameplateView.ResponseData))
                        {
                            _carrier = handler;
                        }
                    }
                }
                if (_carrier == null || CarrierUpdates == null
                    || !(CarrierUpdates.GetValue(_carrier) is List<KeyValuePair<ViewIdentifier, NameplateView.ResponseData>> updates))
                {
                    if (!_warned)
                    {
                        Debug.LogError("[AP2] Smart grabber picker: no NameplateView response handler found; picks can't be applied");
                        _warned = true;
                    }
                    return answers;
                }
                for (int i = 0; i < updates.Count; i++)
                {
                    if (updates[i].Key == id && PickerWire.TryDecode(updates[i].Value.NewName, out PickerWire.Answer answer))
                    {
                        answers.Add(answer);
                        updates.RemoveAt(i);
                        i--;
                    }
                }
                return answers;
            }

            private void Apply(Entity grabber, int itemId)
            {
                if (!Require(grabber, out CConveyPushItems push) || !push.GrabSpecificType)
                {
                    return;
                }
                push.SpecificType = itemId;
                // Equivalent to what ConfigureGrabbers stores for a single (non-group) item.
                push.SpecificComponents = itemId != 0 ? new KitchenData.ItemList(itemId) : default;
                EntityManager.SetComponentData(grabber, push);
            }
        }

        // The one session this machine's pause view shows (-1: none).
        private int _openSession = -1;
        private int _openPlayer;
        // Sessions this machine has answered; the host may still list them for a frame or two.
        private readonly HashSet<int> _answered = new HashSet<int>();
        private readonly Queue<string> _pending = new Queue<string>();

        private bool IsOpen => _openSession >= 0;

        protected override void UpdateData(AchievementDistributionView.ViewData data)
        {
            if (!PickerWire.TryDecode(data.Achievement, out List<PickerWire.ViewState> states))
            {
                return;
            }
            _answered.IntersectWith(states.Select(s => s.Session));
            int mine = IsOpen ? states.FindIndex(s => s.Session == _openSession) : -1;
            if (IsOpen && mine < 0)
            {
                // Closed by the host (timeout, the grabber is gone, or the answer was applied). Drop it without answering.
                CloseMenu();
            }
            if (IsOpen && PickerSession.Current != null)
            {
                PickerSession.Current.Grabbing = states[mine].Current;
            }
            foreach (PickerWire.ViewState state in states)
            {
                if (state.Session == _openSession || _answered.Contains(state.Session) || !IsLocal(state.Player))
                {
                    continue;
                }
                if (IsOpen || !Open(state))
                {
                    // This machine's pause view is busy with another local player's picker (or can't open): cancel, so
                    // the host frees the grabber.
                    Queue(state.Session, 0, cancelled: true);
                }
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

        private bool Open(PickerWire.ViewState state)
        {
            _openSession = state.Session;
            _openPlayer = state.Player;
            PickerSession.Current = new PickerSession(state.Session, state.Player, state.Current, state.Available, Answer);
            if (!PauseMenuBridge.Open(state.Player, typeof(SmartGrabberPickerMenu)))
            {
                Debug.LogWarning("[AP2] Smart grabber picker: couldn't open the menu (pause menu busy?)");
                PickerSession.Current = null;
                _openSession = -1;
                return false;
            }
            return true;
        }

        private void CloseMenu()
        {
            if (PauseMenuBridge.IsShowing(_openPlayer, typeof(SmartGrabberPickerMenu)))
            {
                PauseMenuBridge.Hide();
            }
            PickerSession.Current = null;
            _openSession = -1;
        }

        // Called by the menu (or by Update when the menu was dismissed some other way).
        private void Answer(int itemId, bool cancelled)
        {
            if (!IsOpen)
            {
                return;
            }
            Queue(_openSession, itemId, cancelled);
            PickerSession.Current = null;
            _openSession = -1;
        }

        private void Queue(int session, int itemId, bool cancelled)
        {
            _pending.Enqueue(PickerWire.Encode(new PickerWire.Answer { Session = session, ItemID = itemId, Cancelled = cancelled }));
            _answered.Add(session);
        }

        private void Update()
        {
            EmptyFilterPrefab.Ensure();

            // Back / the pause button close the pause view without going through the menu's buttons: treat as cancel.
            if (IsOpen && !PauseMenuBridge.IsShowing(_openPlayer, typeof(SmartGrabberPickerMenu)))
            {
                Answer(0, cancelled: true);
            }
        }

        // One answer per call; the view system asks every frame.
        public override bool HasStateUpdate(out IResponseData state)
        {
            state = null;
            if (_pending.Count == 0)
            {
                return false;
            }
            state = new NameplateView.ResponseData { NewName = _pending.Dequeue() };
            return true;
        }

        public override void Remove()
        {
            if (IsOpen)
            {
                CloseMenu();
            }
            base.Remove();
        }
    }
}
