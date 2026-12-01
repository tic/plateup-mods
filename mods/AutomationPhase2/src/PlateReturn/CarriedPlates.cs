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

    // Couriers carry their plate visibly. An item entity can't do this: ItemView.SetPosition is empty (an item view only
    // moves when a holder's view parents it to its HeldItemPosition) and customer views have no hold point. So the
    // host sends "customer view -> plate item ID" pairs, and every machine (host included) attaches the plate's prefab
    // to that customer's GameObject. The text rides in vanilla AchievementDistributionView.ViewData because mod view
    // data types don't cross the network (docs/GAME_INTERNALS.md). Format: "AP2C1" then ";view:item" per courier.
    public static class CarriedPlatesWire
    {
        public const string Version = "AP2C1";

        public static string Encode(SortedDictionary<int, int> plates)
        {
            StringBuilder sb = new StringBuilder(Version);
            foreach (KeyValuePair<int, int> p in plates)
            {
                sb.Append(';').Append(p.Key.ToString(CultureInfo.InvariantCulture)).Append(':').Append(p.Value.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static bool TryDecode(string text, out Dictionary<int, int> plates)
        {
            plates = new Dictionary<int, int>();
            if (string.IsNullOrEmpty(text) || !text.StartsWith(Version))
            {
                return false;
            }
            foreach (string part in text.Substring(Version.Length).Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split(':');
                if (kv.Length == 2
                    && int.TryParse(kv[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int view)
                    && int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int item))
                {
                    plates[view] = item;
                }
            }
            return true;
        }
    }

    // Host: which customers carry which plate right now. Sent when it changes and again once a second.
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
            SortedDictionary<int, int> plates = new SortedDictionary<int, int>();
            using (NativeArray<Entity> couriers = _couriers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity c in couriers)
                {
                    int item = EntityManager.GetComponentData<CPlateReturnCourier>(c).ItemID;
                    if (item != 0)
                    {
                        plates[EntityManager.GetComponentData<CLinkedView>(c).Identifier.Identifier] = item;
                    }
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

    // Every machine: attaches a plate model to each listed customer's view and removes it once the customer is no
    // longer listed (delivered, gave up, or the customer view is gone). Re-applied a few times a second so customer
    // views created after the last payload catch up.
    public class CarriedPlatesView : UpdatableObjectView<AchievementDistributionView.ViewData>
    {
        public const string ViewTypeName = "AutomationPhase2.CarriedPlatesView";
        public const string ChildName = "AP2 Carried Plate";
        private const float ReapplyEvery = 0.25f;

        // Live attachments, for tests: customer view ID -> the plate object.
        public static readonly Dictionary<int, GameObject> Attached = new Dictionary<int, GameObject>();

        private Dictionary<int, int> _plates = new Dictionary<int, int>();
        private string _last;
        private float _next;

        protected override void UpdateData(AchievementDistributionView.ViewData data)
        {
            if (data.Achievement == _last || !CarriedPlatesWire.TryDecode(data.Achievement, out Dictionary<int, int> plates))
            {
                return;
            }
            _last = data.Achievement;
            _plates = plates;
            Apply();
        }

        private void Update()
        {
            if (Time.unscaledTime >= _next)
            {
                Apply();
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
        }

        private void Apply()
        {
            _next = Time.unscaledTime + ReapplyEvery;
            World world = World.DefaultGameObjectInjectionWorld;
            Dictionary<ViewIdentifier, IObjectView> views = world != null && world.IsCreated ? world.GetExistingSystem<EntityViewManager>()?.EntityViews : null;

            List<int> stale = new List<int>();
            foreach (KeyValuePair<int, GameObject> a in Attached)
            {
                if (a.Value == null || !_plates.ContainsKey(a.Key))
                {
                    stale.Add(a.Key);
                }
            }
            foreach (int id in stale)
            {
                if (Attached[id] != null)
                {
                    Destroy(Attached[id]);
                }
                Attached.Remove(id);
            }
            if (views == null)
            {
                return;
            }
            foreach (KeyValuePair<int, int> p in _plates)
            {
                if (Attached.TryGetValue(p.Key, out GameObject existing) && existing != null && existing.name == $"{ChildName} {p.Value}")
                {
                    continue;
                }
                if (existing != null)
                {
                    Destroy(existing);
                }
                Attached.Remove(p.Key);
                GameObject customer = Find(views, p.Key);
                GameObject plate = customer != null ? CreatePlate(customer.transform, p.Value) : null;
                if (plate != null)
                {
                    Attached[p.Key] = plate;
                }
            }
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

        // The item's own prefab, as ItemView instantiates it, held in front of the customer at hand height.
        private static GameObject CreatePlate(Transform customer, int itemId)
        {
            GameObject prefab = GameData.Main.GetPrefab(itemId);
            if (prefab == null)
            {
                return null;
            }
            GameObject plate = Instantiate(prefab, customer, false);
            plate.name = $"{ChildName} {itemId}";
            plate.transform.localPosition = new Vector3(0f, PlateReturnRules.CarryHeight, PlateReturnRules.CarryForward);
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
