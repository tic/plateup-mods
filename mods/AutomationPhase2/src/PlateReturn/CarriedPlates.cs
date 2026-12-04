using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    // Marks the one entity (made by KitchenLib's ViewCreator) that carries the carried-plates view to every machine.
    public struct SAP2CarryChannel : IComponentData, IModComponent
    {
    }

    // Couriers carry their plates visibly. An item entity can't do this: ItemView.SetPosition is empty (an item view only
    // moves when a holder's view parents it to its HeldItemPosition) and customer views have no hold point. So the
    // host sends "customer view -> plate item IDs" pairs, and every machine (host included) attaches the plates'
    // prefabs to that customer's GameObject. The text rides in vanilla AchievementDistributionView.ViewData because mod
    // view data types don't cross the network (docs/GAME_INTERNALS.md).
    // Format: "AP2C2" then ";view:item" or ";view:item+item" per courier (bottom plate first).
    public static class CarriedPlatesWire
    {
        public const string Version = "AP2C2";

        public static string Encode(SortedDictionary<int, int[]> plates)
        {
            StringBuilder sb = new StringBuilder(Version);
            foreach (KeyValuePair<int, int[]> p in plates)
            {
                sb.Append(';').Append(p.Key.ToString(CultureInfo.InvariantCulture)).Append(':');
                for (int i = 0; i < p.Value.Length; i++)
                {
                    if (i > 0)
                    {
                        sb.Append('+');
                    }
                    sb.Append(p.Value[i].ToString(CultureInfo.InvariantCulture));
                }
            }
            return sb.ToString();
        }

        public static bool TryDecode(string text, out Dictionary<int, int[]> plates)
        {
            plates = new Dictionary<int, int[]>();
            if (string.IsNullOrEmpty(text) || !text.StartsWith(Version))
            {
                return false;
            }
            foreach (string part in text.Substring(Version.Length).Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split(':');
                if (kv.Length != 2 || !int.TryParse(kv[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int view))
                {
                    continue;
                }
                List<int> items = new List<int>();
                foreach (string s in kv[1].Split('+'))
                {
                    if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int item) && item != 0)
                    {
                        items.Add(item);
                    }
                }
                if (items.Count > 0)
                {
                    plates[view] = items.ToArray();
                }
            }
            return true;
        }
    }

    // Host: which customers carry which plates right now. Sent when it changes and again once a second.
    public class SendCarriedPlates : ViewSystemBase, IModSystem
    {
        private const float ResendEvery = 1f;

        private readonly Dictionary<ViewIdentifier, (string Text, float At)> _sent = new Dictionary<ViewIdentifier, (string, float)>();
        private EntityQuery _channels;
        private EntityQuery _couriers;

        protected override void Initialise()
        {
            base.Initialise();
            _channels = GetEntityQuery(ComponentType.ReadOnly<SAP2CarryChannel>(), ComponentType.ReadOnly<CLinkedView>());
            _couriers = GetEntityQuery(ComponentType.ReadOnly<CPlateReturnCourier>(), ComponentType.ReadOnly<CLinkedView>());
        }

        protected override void OnUpdate()
        {
            if (_channels.IsEmpty)
            {
                return;
            }
            SortedDictionary<int, int[]> plates = new SortedDictionary<int, int[]>();
            using (NativeArray<Entity> couriers = _couriers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity c in couriers)
                {
                    CPlateReturnCourier courier = EntityManager.GetComponentData<CPlateReturnCourier>(c);
                    if (courier.ItemID == 0)
                    {
                        continue;
                    }
                    plates[EntityManager.GetComponentData<CLinkedView>(c).Identifier.Identifier] = courier.Count > 1 && courier.ItemID2 != 0
                        ? new[] { courier.ItemID, courier.ItemID2 }
                        : new[] { courier.ItemID };
                }
            }
            string text = CarriedPlatesWire.Encode(plates);
            float now = UnityEngine.Time.realtimeSinceStartup;
            using NativeArray<Entity> channels = _channels.ToEntityArray(Allocator.Temp);
            foreach (Entity e in channels)
            {
                ViewIdentifier id = EntityManager.GetComponentData<CLinkedView>(e).Identifier;
                if (!_sent.TryGetValue(id, out (string Text, float At) last) || last.Text != text || now - last.At > ResendEvery)
                {
                    SendUpdate(id, new AchievementDistributionView.ViewData { Achievement = text });
                    _sent[id] = (text, now);
                }
            }
        }
    }

    // Every machine: attaches a plate model (a stack for two plates) to each listed customer's view and removes it once
    // a new payload no longer lists the customer (delivered, gave up). A model is built once per courier and then only
    // moves with the customer's transform; it is never rebuilt unless the carried items change, so nothing flickers.
    // A timer re-applies a few times a second so customer views created after the last payload catch up, but it only
    // adds missing models and drops ones whose customer view is gone; removals for "no longer listed" happen only when a
    // payload arrives.
    public class CarriedPlatesView : UpdatableObjectView<AchievementDistributionView.ViewData>
    {
        public const string ViewTypeName = "AutomationPhase2.CarriedPlatesView";
        public const string ChildName = "AP2 Carried Plates";
        private const float ReapplyEvery = 0.25f;

        // Live attachments, for tests: customer view ID -> the carried model (bottom plate; a second plate is its child).
        public static readonly Dictionary<int, GameObject> Attached = new Dictionary<int, GameObject>();

        // For tests: models built for a customer that already had one with the same items (a rebuild a player would see
        // as a flicker). Should stay 0.
        public static int Rebuilds;

        private static readonly Dictionary<int, string> AttachedKeys = new Dictionary<int, string>();
        private static readonly Dictionary<int, string> EverBuilt = new Dictionary<int, string>();

        private Dictionary<int, int[]> _plates = new Dictionary<int, int[]>();
        private string _last;
        private float _next;

        protected override void UpdateData(AchievementDistributionView.ViewData data)
        {
            if (data.Achievement == _last || !CarriedPlatesWire.TryDecode(data.Achievement, out Dictionary<int, int[]> plates))
            {
                return;
            }
            _last = data.Achievement;
            _plates = plates;
            Apply(removeUnlisted: true);
        }

        private void Update()
        {
            if (Time.unscaledTime >= _next)
            {
                Apply(removeUnlisted: false);
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            foreach (GameObject go in Attached.Values)
            {
                if (go != null)
                {
                    Destroy(go);
                }
            }
            Attached.Clear();
            AttachedKeys.Clear();
        }

        private static string Key(int[] items) => string.Join("+", items);

        private void Apply(bool removeUnlisted)
        {
            _next = Time.unscaledTime + ReapplyEvery;
            World world = World.DefaultGameObjectInjectionWorld;
            Dictionary<ViewIdentifier, IObjectView> views = world != null && world.IsCreated ? world.GetExistingSystem<EntityViewManager>()?.EntityViews : null;

            List<int> stale = new List<int>();
            foreach (KeyValuePair<int, GameObject> a in Attached)
            {
                if (a.Value == null || (removeUnlisted && !_plates.ContainsKey(a.Key)))
                {
                    stale.Add(a.Key);
                }
            }
            foreach (int id in stale)
            {
                Detach(id);
                EverBuilt.Remove(id);
            }
            if (views == null)
            {
                return;
            }
            foreach (KeyValuePair<int, int[]> p in _plates)
            {
                string key = Key(p.Value);
                if (Attached.TryGetValue(p.Key, out GameObject existing) && existing != null
                    && AttachedKeys.TryGetValue(p.Key, out string have) && have == key)
                {
                    continue;
                }
                GameObject customer = Find(views, p.Key);
                if (customer == null)
                {
                    continue;
                }
                Detach(p.Key);
                GameObject model = CreateStack(customer.transform, p.Value);
                if (model != null)
                {
                    if (EverBuilt.TryGetValue(p.Key, out string built) && built == key)
                    {
                        Rebuilds++;
                    }
                    EverBuilt[p.Key] = key;
                    Attached[p.Key] = model;
                    AttachedKeys[p.Key] = key;
                }
            }
        }

        private static void Detach(int id)
        {
            if (Attached.TryGetValue(id, out GameObject go) && go != null)
            {
                Destroy(go);
            }
            Attached.Remove(id);
            AttachedKeys.Remove(id);
        }

        private static GameObject Find(Dictionary<ViewIdentifier, IObjectView> views, int id)
        {
            if (!views.TryGetValue(new ViewIdentifier { Identifier = id }, out IObjectView view) || view == null)
            {
                return null;
            }
            if (view is MonoBehaviour mb && mb == null)
            {
                return null;
            }
            return view.GameObject;
        }

        // The bottom plate held in front of the customer at hand height; each further plate sits StackStep above the
        // one below, like the table's dirty-plate pile.
        private static GameObject CreateStack(Transform customer, int[] items)
        {
            GameObject bottom = CreatePlate(customer, items[0]);
            if (bottom == null)
            {
                return null;
            }
            bottom.name = $"{ChildName} {Key(items)}";
            bottom.transform.localPosition = new Vector3(0f, PlateReturnRules.CarryHeight, PlateReturnRules.CarryForward);
            for (int i = 1; i < items.Length; i++)
            {
                GameObject upper = CreatePlate(customer, items[i]);
                if (upper == null)
                {
                    continue;
                }
                upper.transform.localPosition = new Vector3(0f, PlateReturnRules.CarryHeight + (i * PlateReturnRules.StackStep), PlateReturnRules.CarryForward);
                // Parent after placing so the stack is one object: one Attached entry, one Destroy.
                upper.transform.SetParent(bottom.transform, true);
            }
            return bottom;
        }

        // The item's own prefab, as ItemView instantiates it.
        private static GameObject CreatePlate(Transform customer, int itemId)
        {
            GameObject prefab = GameData.Main.GetPrefab(itemId);
            if (prefab == null)
            {
                return null;
            }
            GameObject plate = Instantiate(prefab, customer, false);
            plate.name = $"{ChildName} {itemId}";
            plate.transform.localRotation = Quaternion.identity;
            foreach (Collider c in plate.GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
            }
            plate.SetActive(true);
            return plate;
        }
    }
}
