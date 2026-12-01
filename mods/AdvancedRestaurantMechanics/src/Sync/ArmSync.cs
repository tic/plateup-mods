using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AdvancedRestaurantMechanics.BookingDesk;
using AdvancedRestaurantMechanics.TimeMachine;
using Kitchen;
using KitchenMods;
using ModCommon;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AdvancedRestaurantMechanics.Sync
{
    // Marks the one non-persistent entity (made by KitchenLib's ViewCreator) that carries ARM's sync view.
    public struct CArmSync : IComponentData, IModComponent
    {
    }

    // Per-entity view state, as the host computed it. Keys are the entities' view identifiers (CLinkedView).
    public sealed class ArmSyncState
    {
        // Time Machine view -> (microwave closed, next fee; 0 = feature off).
        public readonly Dictionary<int, (bool Closed, int Fee)> Machines = new Dictionary<int, (bool, int)>();
        // AI Booking Desk view -> switched off.
        public readonly Dictionary<int, bool> Desks = new Dictionary<int, bool>();
        // Customer views to shade grey (booked by the AI Booking Desk).
        public readonly HashSet<int> Shaded = new HashSet<int>();
    }

    // The wire format. Mod IViewData types arrive on remote clients as null (their MessagePack union formatter is
    // pre-generated and only knows vanilla types; see AutomationPhase2's GAME_INTERNALS "Mod view/response types don't
    // cross the network"), so ARM sends one string in vanilla AchievementDistributionView.ViewData.Achievement, the same
    // carrier RollingRivals' HUD and AutomationPhase2's picker use. Records are separated by '\n':
    //   ARMS1                      version tag
    //   T;view:closed 0/1:fee      one per Time Machine
    //   D;view:off 0/1             one per AI Booking Desk
    //   S;view,view,...            shaded customers
    public static class ArmSyncWire
    {
        public const string Version = "ARMS1";

        public static string Encode(ArmSyncState s)
        {
            var sb = new StringBuilder(Version);
            foreach (KeyValuePair<int, (bool Closed, int Fee)> m in s.Machines)
            {
                sb.Append("\nT;").Append(N(m.Key)).Append(':').Append(m.Value.Closed ? '1' : '0').Append(':').Append(N(m.Value.Fee));
            }
            foreach (KeyValuePair<int, bool> d in s.Desks)
            {
                sb.Append("\nD;").Append(N(d.Key)).Append(':').Append(d.Value ? '1' : '0');
            }
            if (s.Shaded.Count > 0)
            {
                sb.Append("\nS;");
                bool first = true;
                foreach (int id in s.Shaded)
                {
                    sb.Append(first ? "" : ",").Append(N(id));
                    first = false;
                }
            }
            return sb.ToString();
        }

        public static bool TryDecode(string text, out ArmSyncState state)
        {
            state = null;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            string[] records = text.Split('\n');
            if (records[0] != Version)
            {
                return false;
            }
            var s = new ArmSyncState();
            for (int r = 1; r < records.Length; r++)
            {
                string rec = records[r];
                if (rec.StartsWith("T;"))
                {
                    string[] f = rec.Substring(2).Split(':');
                    if (f.Length == 3 && TryN(f[0], out int id) && TryN(f[2], out int fee))
                    {
                        s.Machines[id] = (f[1] == "1", fee);
                    }
                }
                else if (rec.StartsWith("D;"))
                {
                    string[] f = rec.Substring(2).Split(':');
                    if (f.Length == 2 && TryN(f[0], out int id))
                    {
                        s.Desks[id] = f[1] == "1";
                    }
                }
                else if (rec.StartsWith("S;"))
                {
                    foreach (string part in rec.Substring(2).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (TryN(part, out int id))
                        {
                            s.Shaded.Add(id);
                        }
                    }
                }
            }
            state = s;
            return true;
        }

        public static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

        public static bool TryN(string text, out int value) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    // Host: gathers every Time Machine, AI Booking Desk and booked customer view's state and sends it to every
    // machine's ArmSyncView, in a vanilla view data type so it reaches remote clients. Rebuilt at most every 0.1 s, sent
    // when it changes and again once a second so a view created late (a client joining, a customer spawning) catches up.
    public class SendArmSync : ViewSystemBase, IModSystem
    {
        private const float RebuildEvery = 0.1f;
        private const float ResendEvery = 1f;

        private readonly Dictionary<ViewIdentifier, (string Text, float At)> _sent = new Dictionary<ViewIdentifier, (string, float)>();
        private EntityQuery _views;
        private EntityQuery _machines;
        private EntityQuery _desks;
        private EntityQuery _customers;
        private string _text;
        private float _nextBuild;

        protected override void Initialise()
        {
            base.Initialise();
            _views = GetEntityQuery(ComponentType.ReadOnly<CArmSync>(), ComponentType.ReadOnly<CLinkedView>());
            _machines = GetEntityQuery(ComponentType.ReadOnly<CTimeMachine>(), ComponentType.ReadOnly<CLinkedView>());
            _desks = GetEntityQuery(ComponentType.ReadOnly<CAIBookingDesk>(), ComponentType.ReadOnly<CLinkedView>());
            _customers = GetEntityQuery(ComponentType.ReadOnly<CCustomer>(), ComponentType.ReadOnly<CBelongsToGroup>(), ComponentType.ReadOnly<CLinkedView>());
        }

        protected override void OnUpdate()
        {
            if (_views.IsEmpty)
            {
                return;
            }
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (_text == null || now >= _nextBuild)
            {
                _nextBuild = now + RebuildEvery;
                _text = ArmSyncWire.Encode(Build());
            }
            using NativeArray<Entity> views = _views.ToEntityArray(Allocator.Temp);
            foreach (Entity e in views)
            {
                ViewIdentifier id = EntityManager.GetComponentData<CLinkedView>(e).Identifier;
                if (!_sent.TryGetValue(id, out (string Text, float At) last) || last.Text != _text || now - last.At > ResendEvery)
                {
                    SendUpdate(id, new AchievementDistributionView.ViewData { Achievement = _text });
                    _sent[id] = (_text, now);
                }
            }
        }

        private ArmSyncState Build()
        {
            var s = new ArmSyncState();
            int fee = 0;
            if (ARMFeatures.TryGetLock(EntityManager, out SARMFeatures lockData) && FeatureSet.IsOn(lockData.Bits, ARMFeatures.TimeMachine))
            {
                fee = TimeMachineLedger.NextFee(lockData.RunId);
            }
            using (NativeArray<Entity> machines = _machines.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in machines)
                {
                    s.Machines[EntityManager.GetComponentData<CLinkedView>(e).Identifier.Identifier] =
                        (EntityManager.GetComponentData<CTimeMachine>(e).Running, fee);
                }
            }
            using (NativeArray<Entity> desks = _desks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in desks)
                {
                    s.Desks[EntityManager.GetComponentData<CLinkedView>(e).Identifier.Identifier] = Has<CAIBookingDeskOff>(e);
                }
            }
            if (ARMFeatures.IsOn(EntityManager, ARMFeatures.AIBookingDesk))
            {
                using NativeArray<Entity> customers = _customers.ToEntityArray(Allocator.Temp);
                foreach (Entity e in customers)
                {
                    Entity group = EntityManager.GetComponentData<CBelongsToGroup>(e).Group;
                    if (group != Entity.Null && EntityManager.Exists(group) && Has<CARMBookedGroup>(group))
                    {
                        s.Shaded.Add(EntityManager.GetComponentData<CLinkedView>(e).Identifier.Identifier);
                    }
                }
            }
            return s;
        }
    }

    // Every machine (the host's own LocalViewRouter hands it the same object a remote client deserialises). Decodes the
    // payload and pushes each entry to the GameObject of the matching entity view, found through the game's own view
    // registry (EntityViewManager.EntityViews, as ChefView and ModCommon's patience HUD do). Re-applied twice a second so
    // views created after the last payload (or after it arrived) catch up without waiting for the host.
    public class ArmSyncView : UpdatableObjectView<AchievementDistributionView.ViewData>
    {
        private const float ReapplyEvery = 0.5f;

        private static World _world;
        private static EntityViewManager _manager;
        private static bool _warnedRegistry;

        private ArmSyncState _state;
        private string _last;
        private float _nextApply;

        protected override void UpdateData(AchievementDistributionView.ViewData data)
        {
            if (data.Achievement == _last)
            {
                return;
            }
            _last = data.Achievement;
            if (!ArmSyncWire.TryDecode(data.Achievement, out ArmSyncState state))
            {
                return;
            }
            _state = state;
            Apply();
        }

        private void Update()
        {
            if (_state != null && Time.unscaledTime >= _nextApply)
            {
                Apply();
            }
        }

        private void Apply()
        {
            _nextApply = Time.unscaledTime + ReapplyEvery;
            Dictionary<ViewIdentifier, IObjectView> views = EntityViews();
            if (views == null)
            {
                if (!_warnedRegistry)
                {
                    _warnedRegistry = true;
                    Debug.LogWarning("[ARM] Sync: no entity view registry on this machine; appliance and customer visuals won't update");
                }
                return;
            }
            foreach (KeyValuePair<int, (bool Closed, int Fee)> m in _state.Machines)
            {
                GameObject go = Find(views, m.Key);
                TimeMachineView view = go != null ? go.GetComponentInChildren<TimeMachineView>(true) : null;
                if (view != null)
                {
                    view.Apply(m.Value.Closed, m.Value.Fee);
                }
            }
            foreach (KeyValuePair<int, bool> d in _state.Desks)
            {
                GameObject go = Find(views, d.Key);
                if (go != null)
                {
                    AIBookingDeskLights lights = go.GetComponent<AIBookingDeskLights>() ?? go.AddComponent<AIBookingDeskLights>();
                    lights.SetOff(d.Value);
                }
            }
            foreach (int id in _state.Shaded)
            {
                GameObject go = Find(views, id);
                if (go != null)
                {
                    CustomerShade shade = go.GetComponent<CustomerShade>() ?? go.AddComponent<CustomerShade>();
                    shade.Shade();
                }
            }
        }

        private static GameObject Find(Dictionary<ViewIdentifier, IObjectView> views, int id)
        {
            if (!views.TryGetValue(new ViewIdentifier { Identifier = id }, out IObjectView view) || view == null)
            {
                return null;
            }
            // A destroyed view's MonoBehaviour compares equal to null through Unity's operator, not through the interface.
            if (view is MonoBehaviour mb && mb == null)
            {
                return null;
            }
            return view.GameObject;
        }

        private static Dictionary<ViewIdentifier, IObjectView> EntityViews()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return null;
            }
            if (_world != world || _manager == null)
            {
                _world = world;
                _manager = world.GetExistingSystem<EntityViewManager>();
            }
            return _manager?.EntityViews;
        }
    }
}
