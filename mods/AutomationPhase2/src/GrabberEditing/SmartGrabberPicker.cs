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
    // Host-side state of the picker: which player is picking for which grabber. Session goes up each time a picker opens,
    // so a stale answer from an earlier picker is ignored. One picker is open at a time.
    public struct SSmartGrabberPicker : IComponentData, IModComponent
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
        // A picker left open this long (say, by a client that disconnected) stops blocking others.
        public const float Timeout = 120f;

        public static SSmartGrabberPicker Get(EntityManager em)
        {
            EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SSmartGrabberPicker>());
            return query.CalculateEntityCount() == 1 ? query.GetSingleton<SSmartGrabberPicker>() : default;
        }

        public static void Set(EntityManager em, SSmartGrabberPicker state)
        {
            EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<SSmartGrabberPicker>());
            if (query.CalculateEntityCount() == 0)
            {
                em.CreateEntity(typeof(SSmartGrabberPicker));
            }
            query.SetSingleton(state);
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
        private const string ViewTag = "AP2SGP1";
        private const string AnswerTag = "AP2SGA1";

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

        public static string Encode(ViewState s)
        {
            string available = s.Available == null ? "" : string.Join(",", s.Available.Select(i => i.ToString(CultureInfo.InvariantCulture)));
            return string.Join("|", ViewTag, Num(s.Session), Num(s.Player), Num(s.Current), available);
        }

        public static bool TryDecode(string text, out ViewState s)
        {
            s = default;
            string[] parts = text?.Split('|');
            if (parts == null || parts.Length != 5 || parts[0] != ViewTag
                || !TryNum(parts[1], out s.Session) || !TryNum(parts[2], out s.Player) || !TryNum(parts[3], out s.Current))
            {
                return false;
            }
            List<int> available = new List<int>();
            foreach (string part in parts[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (TryNum(part, out int id))
                {
                    available.Add(id);
                }
            }
            s.Available = available.ToArray();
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
    // Host -> clients: the picker state as a string in AchievementDistributionView.ViewData (a vanilla IViewData).
    // Clients -> host: the answer as a string in NameplateView.ResponseData (a vanilla IResponseData). The host's
    // PerformCommandRouter hands that to NameplateView.UpdateView, which keeps responses per view identifier until the
    // system owning that identifier takes them, so UpdateView below takes ours out of its list.
    // The menu itself opens only on the machine whose local player pressed Act. See SmartGrabberPickerMenu.
    public class SmartGrabberPickerView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
    {
        public const string ViewTypeName = "AutomationPhase2.SmartGrabberPickerView";

        // Host side: publishes the picker state to every client and applies the answer to the grabber.
        public class UpdateView : ViewSystemBase, IModSystem
        {
            // Resend even when unchanged, so a view created late (a client joining) still catches up.
            private const float ResendEvery = 1f;

            private static readonly FieldInfo CarrierUpdates = typeof(ResponsiveViewSystemBase<NameplateView.ViewData, NameplateView.ResponseData>)
                .GetField("Updates", BindingFlags.Instance | BindingFlags.NonPublic);

            private EntityQuery Views;
            private int _availableFor = -1;
            private int[] _available = Array.Empty<int>();
            private readonly Dictionary<ViewIdentifier, (string Text, float At)> _sent = new Dictionary<ViewIdentifier, (string, float)>();
            private IHandleStateUpdates _carrier;
            private bool _warned;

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
                SSmartGrabberPicker state = PickerState.Get(EntityManager);
                if (state.Player != 0 && UnityEngine.Time.realtimeSinceStartup - state.OpenedAt > PickerState.Timeout)
                {
                    state = Close(state);
                }
                if (state.Player != 0 && _availableFor != state.Session)
                {
                    _available = PickerCatalog.AvailableInRun(EntityManager, Data);
                    _availableFor = state.Session;
                }

                using NativeArray<Entity> views = Views.ToEntityArray(Allocator.Temp);
                foreach (Entity e in views)
                {
                    ViewIdentifier id = EntityManager.GetComponentData<CLinkedView>(e).Identifier;
                    int current = Require(state.Grabber, out CConveyPushItems push) ? push.SpecificType : 0;
                    string text = PickerWire.Encode(new PickerWire.ViewState
                    {
                        Session = state.Session,
                        Player = state.Player,
                        Current = current,
                        Available = state.Player != 0 ? _available : Array.Empty<int>(),
                    });
                    float now = UnityEngine.Time.realtimeSinceStartup;
                    if (!_sent.TryGetValue(id, out (string Text, float At) last) || last.Text != text || now - last.At > ResendEvery)
                    {
                        SendUpdate(id, new AchievementDistributionView.ViewData { Achievement = text });
                        _sent[id] = (text, now);
                    }

                    foreach (PickerWire.Answer answer in TakeAnswers(id))
                    {
                        if (state.Player == 0 || answer.Session != state.Session)
                        {
                            continue;
                        }
                        if (!answer.Cancelled)
                        {
                            Apply(state.Grabber, answer.ItemID);
                        }
                        state = Close(state);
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

            private SSmartGrabberPicker Close(SSmartGrabberPicker state)
            {
                state.Player = 0;
                state.Grabber = Entity.Null;
                PickerState.Set(EntityManager, state);
                return state;
            }
        }

        private int _openSession = -1;
        private int _openPlayer;
        private int _answeredSession = -1;
        private string _pending;

        private bool IsOpen => _openSession >= 0;

        protected override void UpdateData(AchievementDistributionView.ViewData data)
        {
            if (!PickerWire.TryDecode(data.Achievement, out PickerWire.ViewState state))
            {
                return;
            }
            bool forMe = state.Player != 0 && IsLocal(state.Player);
            if (IsOpen && (!forMe || state.Session != _openSession))
            {
                // Closed by the host (timeout, or the answer was applied). Drop the menu without answering.
                CloseMenu();
            }
            if (forMe && !IsOpen && state.Session != _answeredSession)
            {
                Open(state);
            }
            else if (IsOpen && PickerSession.Current != null)
            {
                PickerSession.Current.Grabbing = state.Current;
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

        private void Open(PickerWire.ViewState state)
        {
            _openSession = state.Session;
            _openPlayer = state.Player;
            PickerSession.Current = new PickerSession(state.Session, state.Player, state.Current, state.Available, Answer);
            if (!PauseMenuBridge.Open(state.Player, typeof(SmartGrabberPickerMenu)))
            {
                Debug.LogWarning("[AP2] Smart grabber picker: couldn't open the menu (pause menu busy?)");
                Answer(0, cancelled: true);
            }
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
            _pending = PickerWire.Encode(new PickerWire.Answer { Session = _openSession, ItemID = itemId, Cancelled = cancelled });
            _answeredSession = _openSession;
            PickerSession.Current = null;
            _openSession = -1;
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

        public override bool HasStateUpdate(out IResponseData state)
        {
            state = null;
            if (_pending == null)
            {
                return false;
            }
            state = new NameplateView.ResponseData { NewName = _pending };
            _pending = null;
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
