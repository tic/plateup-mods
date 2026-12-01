using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.References;
using KitchenLib.Utils;
using KitchenMods;
using ModCommon;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AdvancedRestaurantMechanics.OrderDisplay
{
    public struct COrderDisplay : IApplianceProperty, IAttachableProperty, IComponentData, IModComponent
    {
    }

    // Marks the one non-persistent entity that carries the HUD view.
    public struct COrderDisplayHud : IComponentData, IModComponent
    {
    }

    public class OrderDisplayAppliance : CustomAppliance
    {
        public override string UniqueNameID => "OrderDisplay";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Order Display")
                .SetDescription("Shows all outstanding orders")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section
                    {
                        Title = "Order Board",
                        // Vanilla room-wide appliances (e.g. Calm Painting) use this exact string; $range$ becomes the crosshair sprite.
                        RangeDescription = "$range$ Room",
                        Description = "Players in this room see every ordered dish, most urgent first",
                    },
                })
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new COrderDisplay(), new CMustHaveWall() };

        // Wall-mounted like vanilla paintings: the Wall layer leaves the floor tile free, and CMustHaveWall makes
        // placement require a tile edge bordering another room (PickUpAndDropAppliance turns local +z toward it).
        // CPosition stays on the in-room tile, so the room lookup below still finds the room it hangs in.
        public override OccupancyLayer Layer => OccupancyLayer.Wall;
        public override bool IsPurchasable => true;
        public override PriceTier PriceTier => PriceTier.Medium;
        public override RarityTier RarityTier => RarityTier.Uncommon;
        public override ShoppingTags ShoppingTags => ShoppingTags.FrontOfHouse | ShoppingTags.Technology;

        public override void AttachDependentProperties(GameData gameData, GameDataObject gameDataObject)
        {
            if (Prefab == null)
            {
                Prefab = BuildPrefab(gameData);
            }
            base.AttachDependentProperties(gameData, gameDataObject);
            MatchVanillaPainting(gameData, gameDataObject as Appliance);
        }

        // Placement is decided by Appliance.Layer (copied into CAppliance.Layer when the entity is created) plus
        // CMustHaveWall. Take the layer from the vanilla Painting itself and log its definition so any difference shows.
        private static void MatchVanillaPainting(GameData gameData, Appliance appliance)
        {
            if (appliance == null || !gameData.TryGet(ApplianceReferences.Painting, out Appliance painting))
            {
                Debug.LogWarning("[ARM] Order Display: couldn't read the vanilla Painting definition");
                return;
            }
            string props = string.Join(", ", painting.Properties.Select(p => p.GetType().Name));
            Debug.Log($"[ARM] Order Display: vanilla Painting Layer={painting.Layer} IsNonInteractive={painting.IsNonInteractive} "
                + $"ForceHighInteractionPriority={painting.ForceHighInteractionPriority} Properties=[{props}]; ours Layer={appliance.Layer}");
            appliance.Layer = painting.Layer;
            appliance.ForceHighInteractionPriority = painting.ForceHighInteractionPriority;
            if (painting.Properties.Any(p => p is CMustHaveWall) != appliance.Properties.Any(p => p is CMustHaveWall))
            {
                Debug.LogWarning("[ARM] Order Display: CMustHaveWall differs from the vanilla Painting");
            }
        }

        // Vanilla Painting art, used when its renderers can't be measured.
        private static readonly Bounds FallbackArt = new Bounds(new Vector3(0f, 1.4f, 0.44f), new Vector3(0.8f, 0.5f, 0.08f));
        private const float ScreenDepth = 0.06f;

        private static GameObject BuildPrefab(GameData gameData)
        {
            // Start from the vanilla Painting so the view setup matches a wall decoration, hide its art, and hang the
            // black screen where the art was. Local +z points at the wall (tile edge at z = 0.5); the camera sees -z.
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.Painting, "Order Display");
            Bounds art = MeasureRootLocal(prefab.transform, out int measured);
            Debug.Log($"[ARM] Order Display: vanilla Painting renderer bounds (root-local, {measured} renderers) centre {art.center:F3} size {art.size:F3}");
            if (measured == 0)
            {
                art = FallbackArt;
            }
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }
            // Same centre height and footprint as the painting; back face flush with the painting's wall side.
            Vector3 size = new Vector3(art.size.x, art.size.y, ScreenDepth);
            Vector3 centre = new Vector3(art.center.x, art.center.y, art.max.z - ScreenDepth / 2f);
            Material frame = ModUtil.FindMaterial("Plastic - Black", "Plastic - Red");
            GameObject box = ModUtil.Box(prefab.transform, "Screen", centre, size, frame);
            Debug.Log($"[ARM] Order Display: screen centre {centre:F3} size {size:F3}");
            AddScreenContent(prefab, box.layer, centre, size);
            return prefab;
        }

        // The most pressing order, drawn on the screen's front face (the -z side, facing the room): the dish icon in
        // the upper part and its count under it. OrderDisplayScreen fills them from the client-side HUD view.
        private static void AddScreenContent(GameObject prefab, int layer, Vector3 centre, Vector3 size)
        {
            float front = centre.z - size.z / 2f;
            float iconSize = Mathf.Min(size.x, size.y) * 0.75f;
            GameObject icon = new GameObject("Screen Icon") { layer = layer };
            icon.transform.SetParent(prefab.transform, false);
            icon.transform.localPosition = new Vector3(centre.x, centre.y + size.y * 0.1f, front - 0.004f);
            SpriteRenderer sprite = icon.AddComponent<SpriteRenderer>();
            if (sprite.sharedMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    sprite.sharedMaterial = new Material(shader);
                }
            }
            sprite.enabled = false;

            Component label = TimeMachine.TextLabel.Create(prefab.transform, new Vector3(centre.x, centre.y - size.y * 0.36f, front - 0.006f));
            if (label != null)
            {
                label.gameObject.name = "Screen Count";
                label.gameObject.layer = layer;
                // TextLabel turns the text to read from +z; this screen faces -z, which is TextMeshPro's own front.
                label.transform.localRotation = Quaternion.identity;
                label.transform.localScale = Vector3.one * 2.5f;
            }

            OrderDisplayScreen screen = prefab.AddComponent<OrderDisplayScreen>();
            screen.Icon = sprite;
            screen.Label = label;
            screen.IconSize = iconSize;
        }

        // Union of every mesh renderer's mesh bounds, expressed in the root's local space.
        private static Bounds MeasureRootLocal(Transform root, out int count)
        {
            count = 0;
            Bounds total = default;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Bounds local;
                if (r is SkinnedMeshRenderer skinned)
                {
                    local = skinned.localBounds;
                }
                else
                {
                    MeshFilter filter = r.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null)
                    {
                        continue;
                    }
                    local = filter.sharedMesh.bounds;
                }
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 p = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (count == 0 && i == 0)
                    {
                        total = new Bounds(p, Vector3.zero);
                    }
                    else
                    {
                        total.Encapsulate(p);
                    }
                }
                count++;
            }
            return total;
        }
    }

    // CAppliance.Layer is copied from Appliance.Layer once, when the entity is created, and is saved with it. Order
    // Displays created before the display became wall-mounted still claim the Default (floor) slot, so they collide
    // with counters. Bring any such entity in line with the current definition; TileManager rebuilds occupancy each frame.
    public class FixOrderDisplayLayer : GenericSystemBase, IModSystem
    {
        private EntityQuery Displays;

        protected override void Initialise()
        {
            base.Initialise();
            Displays = GetEntityQuery(ComponentType.ReadOnly<COrderDisplay>(), ComponentType.ReadWrite<CAppliance>());
        }

        protected override void OnUpdate()
        {
            using NativeArray<Entity> displays = Displays.ToEntityArray(Allocator.Temp);
            foreach (Entity e in displays)
            {
                CAppliance app = EntityManager.GetComponentData<CAppliance>(e);
                if (Data.TryGet(app.ID, out Appliance def, warn_if_fail: false) && app.Layer != def.Layer)
                {
                    Debug.Log($"[ARM] Order Display: correcting stale layer {app.Layer} -> {def.Layer}");
                    app.Layer = def.Layer;
                    EntityManager.SetComponentData(e, app);
                }
            }
        }
    }

    // Host side. Sends the HUD view (one entity kept alive by KitchenLib's ViewCreator) the global order tally plus the
    // IDs of the players standing in a room that has a placed Order Display. Each client draws the HUD only if one of
    // its own local players is in that list, so every client gets its own view from the same data.
    //
    // The data travels as a string (OrderTallyWire) in vanilla AchievementDistributionView.ViewData: a mod IViewData
    // type arrives on remote clients as null (see GAME_INTERNALS "Views: getting host data to every client"), which is
    // why the display used to work only on the host. Sent when it changes and again once a second, so a client whose
    // view is created late catches up.
    public class UpdateOrderDisplayHud : ViewSystemBase, IModSystem
    {
        private const float ResendEvery = 1f;
        private string _sentText;
        private float _sentAt;
        private ViewIdentifier _sentTo;

        private EntityQuery Displays;
        private EntityQuery Players;
        private EntityQuery Ordered;
        private EntityQuery Hud;

        protected override void Initialise()
        {
            base.Initialise();
            Displays = GetEntityQuery(ComponentType.ReadOnly<COrderDisplay>(), ComponentType.ReadOnly<CAppliance>(), ComponentType.ReadOnly<CPosition>());
            Players = GetEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CPosition>());
            // Mirrors vanilla GroupOrderIndicator: a group's order bubbles exist only while it has a
            // CHasItemCollectionIndicator, a table, and is in CGroupAwaitingOrder / CGroupAwaitingExtra / CGroupEating
            // (eating groups keep bubbles for optional sides still unserved). Leaving groups are excluded:
            // GroupHandleStartLeaving removes CGroupAwaitingOrder but never CGroupAwaitingExtra, so a group that walks
            // out mid-extra would otherwise keep its stale CWaitingForItem buffer in the tally.
            Ordered = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<CCustomerGroup>(), ComponentType.ReadOnly<CWaitingForItem>(), ComponentType.ReadOnly<CPatience>(),
                    ComponentType.ReadOnly<CGroupMember>(), ComponentType.ReadOnly<CAssignedTable>(), ComponentType.ReadOnly<CHasItemCollectionIndicator>(),
                },
                Any = new[] { ComponentType.ReadOnly<CGroupAwaitingOrder>(), ComponentType.ReadOnly<CGroupAwaitingExtra>(), ComponentType.ReadOnly<CGroupEating>() },
                None = new[] { ComponentType.ReadOnly<CGroupLeaving>(), ComponentType.ReadOnly<CGroupStartLeaving>() },
            });
            Hud = GetEntityQuery(ComponentType.ReadOnly<COrderDisplayHud>());
        }

        protected override void OnUpdate()
        {
            // The HUD entity is created by KitchenLib's ViewCreator and survives scene changes, so outside a kitchen
            // (or with the feature off) it gets an empty tally rather than keeping the last one on screen.
            if (Hud.CalculateEntityCount() != 1 || !Require(Hud.GetSingletonEntity(), out CLinkedView view))
            {
                return;
            }
            bool active = ARMFeatures.IsOn(EntityManager, ARMFeatures.OrderDisplay) && Has<SKitchenMarker>();
            HashSet<int> rooms = active ? CoveredRooms() : new HashSet<int>();

            // The tally is sent whenever a display is placed, even with nobody in its room, because the displays'
            // own screens show its first entry. Viewers only decides who sees the HUD.
            OrderTallyViewData data = new OrderTallyViewData
            {
                Viewers = ViewersIn(rooms),
            };
            if (rooms.Count > 0)
            {
                Tally(out data.Items, out data.Counts, out data.Components, out data.ComponentCounts);
            }
            data.Items ??= new int[0];
            data.Counts ??= new int[0];
            data.Components ??= new int[0];
            data.ComponentCounts ??= new int[0];
            string text = OrderTallyWire.Encode(data);
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (text != _sentText || view.Identifier != _sentTo || now - _sentAt > ResendEvery)
            {
                SendUpdate(view.Identifier, new AchievementDistributionView.ViewData { Achievement = text });
                _sentText = text;
                _sentTo = view.Identifier;
                _sentAt = now;
            }
        }

        private HashSet<int> CoveredRooms()
        {
            HashSet<int> rooms = new HashSet<int>();
            using (NativeArray<Entity> displays = Displays.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in displays)
                {
                    if (ModUtil.IsPlaced(EntityManager, e))
                    {
                        int room = TileManager.GetTile(EntityManager.GetComponentData<CPosition>(e).Position).RoomID;
                        if (room != 0)
                        {
                            rooms.Add(room);
                        }
                    }
                }
            }
            return rooms;
        }

        private int[] ViewersIn(HashSet<int> rooms)
        {
            if (rooms.Count == 0)
            {
                return new int[0];
            }
            List<int> viewers = new List<int>();
            using NativeArray<Entity> players = Players.ToEntityArray(Allocator.Temp);
            foreach (Entity e in players)
            {
                if (rooms.Contains(TileManager.GetTile(EntityManager.GetComponentData<CPosition>(e).Position).RoomID))
                {
                    viewers.Add(EntityManager.GetComponentData<CPlayer>(e).ID);
                }
            }
            viewers.Sort();
            return viewers.ToArray();
        }

        private sealed class TallyEntry
        {
            public int Item;
            public int[] Parts;
            public int Count;
            public float Lowest;
            public string Key;
            public List<string> Sources;
        }

        private string _lastLogged = "";
        private float _lastLogTime = -100f;

        // One entry per distinct order variant still owed. Vanilla keeps one CWaitingForItem per request in the group's
        // buffer (MemberIndex says whose it is; sides are their own entries with IsSide), and the dish's actual variant
        // lives on the Item entity's CItem.Items: two burgers with different toppings share ItemID. So the key is
        // ItemID + sorted components, and each unsatisfied entry adds one. Part-served piecemeal dishes (sundaes) are
        // counted as their COriginalOrderBeforePiecemeal, so identical orders group however far along they are. Requested extras (condiments asked for
        // after the main is served, CGroupAwaitingExtra) are entries of their own, keyed by the extra's item ID.
        // Sorted by the lowest patience fraction among the groups waiting for that variant, lowest first (the roadmap's
        // proposed rule, not yet confirmed), then by count.
        private void Tally(out int[] items, out int[] counts, out int[] components, out int[] componentCounts)
        {
            Dictionary<string, TallyEntry> entries = new Dictionary<string, TallyEntry>();
            // parts keep their CItem order: views such as SequentialComponentItemView (sundaes) draw the first
            // matching component, so sorting them changes the picture. Only the grouping key is order-independent.
            void Add(int item, int[] parts, float fraction, string source)
            {
                int[] sorted = (int[])parts.Clone();
                System.Array.Sort(sorted);
                string key = item + ":" + string.Join(",", sorted);
                if (entries.TryGetValue(key, out TallyEntry entry))
                {
                    entry.Count++;
                    entry.Lowest = Mathf.Min(entry.Lowest, fraction);
                    entry.Sources.Add(source);
                }
                else
                {
                    entries[key] = new TallyEntry { Item = item, Parts = parts, Count = 1, Lowest = fraction, Key = key, Sources = new List<string> { source } };
                }
            }

            using NativeArray<Entity> groups = Ordered.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                // Vanilla's bubble view bails out if any order's Item entity lacks CItem, and the indicator itself
                // must still exist; skip the group in the same cases.
                Entity indicator = EntityManager.GetComponentData<CHasItemCollectionIndicator>(group).Indicator;
                if (indicator == Entity.Null || !EntityManager.Exists(indicator))
                {
                    continue;
                }
                CPatience patience = EntityManager.GetComponentData<CPatience>(group);
                float fraction = patience.Active && patience.StartTime > 0f ? patience.RemainingTime / patience.StartTime : 1f;
                DynamicBuffer<CWaitingForItem> order = EntityManager.GetBuffer<CWaitingForItem>(group);
                string state = (Has<CGroupAwaitingOrder>(group) ? "AwaitOrder" : "")
                    + (Has<CGroupAwaitingExtra>(group) ? "AwaitExtra" : "")
                    + (Has<CGroupEating>(group) ? "Eating" : "");
                for (int i = 0; i < order.Length; i++)
                {
                    CWaitingForItem wanted = order[i];
                    string source = $"g{group.Index}:{group.Version} m{wanted.MemberIndex} #{i} {state}"
                        + $" sat={wanted.Satisfied} sharer={wanted.SatisfiedBySharer} side={wanted.IsSide}"
                        + $" pm={(wanted.Item != Entity.Null && EntityManager.HasComponent<COriginalOrderBeforePiecemeal>(wanted.Item))}";
                    if (!wanted.Satisfied && wanted.ItemID != 0 && wanted.Item != Entity.Null && EntityManager.HasComponent<CItem>(wanted.Item))
                    {
                        int item = wanted.ItemID;
                        int[] parts = new int[0];
                        if (wanted.Item != Entity.Null && EntityManager.HasComponent<COriginalOrderBeforePiecemeal>(wanted.Item))
                        {
                            // Piecemeal dish already part-served: CItem.Items now lists only what's still missing.
                            // Show and group the dish as it was ordered.
                            COriginalOrderBeforePiecemeal original = EntityManager.GetComponentData<COriginalOrderBeforePiecemeal>(wanted.Item);
                            item = original.ItemID != 0 ? original.ItemID : item;
                            parts = original.OriginalItems.AsArray();
                        }
                        else
                        {
                            parts = EntityManager.GetComponentData<CItem>(wanted.Item).Items.AsArray();
                        }
                        Add(item, parts, fraction, source);
                    }
                    if (wanted.Extra != 0 && wanted.ExtraRequested && !wanted.ExtraSatisfied)
                    {
                        Add(wanted.Extra, new int[0], fraction, source + " extra");
                    }
                }
            }
            List<TallyEntry> sorted = entries.Values.OrderBy(e => e.Lowest).ThenByDescending(e => e.Count)
                .ThenBy(e => e.Key, System.StringComparer.Ordinal).ToList();
            items = sorted.Select(e => e.Item).ToArray();
            counts = sorted.Select(e => e.Count).ToArray();
            components = sorted.SelectMany(e => e.Parts).ToArray();
            componentCounts = sorted.Select(e => e.Parts.Length).ToArray();
            LogTally(sorted);
        }

        // Dev aid: logs the tally when its contents change (ignoring order), at most once a second.
        private void LogTally(List<TallyEntry> sorted)
        {
            string summary = string.Join("; ", sorted.OrderBy(e => e.Key, System.StringComparer.Ordinal).Select(e =>
                $"{(GameData.Main != null && GameData.Main.TryGet(e.Item, out Item info, warn_if_fail: false) ? info.name : "#" + e.Item)}"
                + $" [{e.Key}] x{e.Count} <{string.Join(" | ", e.Sources)}>"));
            if (summary == _lastLogged || UnityEngine.Time.realtimeSinceStartup - _lastLogTime < 1f)
            {
                return;
            }
            _lastLogged = summary;
            _lastLogTime = UnityEngine.Time.realtimeSinceStartup;
            Debug.Log($"[ARM] Order Display tally ({sorted.Count} variants): {(summary.Length > 0 ? summary : "empty")}");
        }
    }

    // The tally as the host computed it. Plain data: it crosses the network as a string (OrderTallyWire).
    public struct OrderTallyViewData
    {
        // Player IDs (CPlayer.ID) standing in a covered room.
        public int[] Viewers;

        // Dish item IDs in display order, left to right, with matching counts.
        public int[] Items;

        public int[] Counts;

        // Each item's CItem components, flattened; ComponentCounts[i] says how many belong to Items[i].
        public int[] Components;

        public int[] ComponentCounts;
    }

    // Wire format, in AchievementDistributionView.ViewData.Achievement. Records are separated by '\n':
    //   ARMOD1             version tag
    //   V;id,id,...        viewers
    //   I;item;count;c,c   one per tally entry, in display order; components in CItem order (never sorted)
    public static class OrderTallyWire
    {
        public const string Version = "ARMOD1";

        public static string Encode(OrderTallyViewData d)
        {
            var sb = new System.Text.StringBuilder(Version);
            sb.Append("\nV;").Append(string.Join(",", (d.Viewers ?? new int[0]).Select(N)));
            int offset = 0;
            int total = Mathf.Min(d.Items?.Length ?? 0, d.Counts?.Length ?? 0);
            for (int i = 0; i < total; i++)
            {
                int n = d.ComponentCounts != null && i < d.ComponentCounts.Length ? d.ComponentCounts[i] : 0;
                sb.Append("\nI;").Append(N(d.Items[i])).Append(';').Append(N(d.Counts[i])).Append(';');
                for (int j = 0; j < n && d.Components != null && offset + j < d.Components.Length; j++)
                {
                    sb.Append(j > 0 ? "," : "").Append(N(d.Components[offset + j]));
                }
                offset += n;
            }
            return sb.ToString();
        }

        public static bool TryDecode(string text, out OrderTallyViewData d)
        {
            d = default;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            string[] records = text.Split('\n');
            if (records[0] != Version)
            {
                return false;
            }
            var viewers = new List<int>();
            var items = new List<int>();
            var counts = new List<int>();
            var components = new List<int>();
            var componentCounts = new List<int>();
            for (int r = 1; r < records.Length; r++)
            {
                string rec = records[r];
                if (rec.StartsWith("V;"))
                {
                    viewers.AddRange(Ints(rec.Substring(2)));
                }
                else if (rec.StartsWith("I;"))
                {
                    string[] f = rec.Split(';');
                    if (f.Length != 4 || !TryN(f[1], out int item) || !TryN(f[2], out int count))
                    {
                        continue;
                    }
                    List<int> parts = Ints(f[3]);
                    items.Add(item);
                    counts.Add(count);
                    components.AddRange(parts);
                    componentCounts.Add(parts.Count);
                }
            }
            d = new OrderTallyViewData
            {
                Viewers = viewers.ToArray(),
                Items = items.ToArray(),
                Counts = counts.ToArray(),
                Components = components.ToArray(),
                ComponentCounts = componentCounts.ToArray(),
            };
            return true;
        }

        private static List<int> Ints(string text)
        {
            var list = new List<int>();
            foreach (string part in text.Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                if (TryN(part, out int v))
                {
                    list.Add(v);
                }
            }
            return list;
        }

        private static string N(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static bool TryN(string text, out int value)
            => int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    // Client side. Shows the tally as a row across the top of the screen when one of this machine's local players is
    // among the viewers, built from vanilla's UI pieces (ModCommon NativeHud: a panel per dish with its snapshot as a
    // sprite and the count in the game's font) in the top band of ModCommon HudLayout; IMGUI at the same place if
    // vanilla's pieces can't be found. Icons are vanilla prefab snapshots of each dish, cached per item.
    // The row stands down while Chef View's first-person ticket rail is on screen on this machine (HudFlags, an
    // AppDomain slot; no reference to Chef View): the rail shows the same orders per table. The wall screens are unaffected.
    public class OrderDisplayHudView : UpdatableObjectView<AchievementDistributionView.ViewData>
    {
        private const float SlotUnits = ModCommon.Hud.HudLayout.BandHeight;
        private const float GapUnits = 0.12f;
        private static readonly float Slot = ModCommon.Hud.HudLayout.Ref(SlotUnits);
        private static readonly float Gap = ModCommon.Hud.HudLayout.Ref(GapUnits);
        private static readonly float Top = ModCommon.Hud.HudLayout.RefFromTop(ModCommon.Hud.HudLayout.BandTop);
        private static readonly Color Stripe = new Color(0.95f, 0.6f, 0.2f);
        private static readonly ModCommon.Hud.NativeRoot Native = new ModCommon.Hud.NativeRoot("ARM Order Display HUD", "[ARM]");

        private sealed class NativeSlot
        {
            public GameObject Root;
            public ModCommon.Hud.UiPanel Panel;
            public ModCommon.Hud.UiImage Image;
            public ModCommon.Hud.UiText Name;
            public ModCommon.Hud.UiText Count;
        }

        private readonly List<NativeSlot> _slots = new List<NativeSlot>();
        private GameObject _builtFor;
        private bool _nativeDrawn;

        // For tests: "native", "fallback" or "none"; whether the row is on screen now, and why not.
        public static string Look => Native.Look;
        public static bool RowShown { get; private set; }
        public static bool StoodDownForChefView { get; private set; }
        public static int SlotsShown { get; private set; }

        private const int IconPixels = 128;
        private const int MaxCachedIcons = 64;
        private static readonly Vector3 SnapshotSpot = new Vector3(0f, -100f, 0f);

        private static readonly Dictionary<string, Texture2D> Icons = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
        private static readonly int NightFade = Shader.PropertyToID("_NightFade");
        private static readonly int AlwaysInside = Shader.PropertyToID("_IsAlwaysInside");

        private OrderTallyViewData _data;
        private string[] _keys = new string[0];
        private string[] _labels = new string[0];
        private GUIStyle _name;
        private bool _visible;
        private GUIStyle _badge;

        private string _lastText;

        protected override void UpdateData(AchievementDistributionView.ViewData wire)
        {
            // The host resends the same payload once a second; only a change needs a redraw.
            if (wire.Achievement == _lastText)
            {
                return;
            }
            _lastText = wire.Achievement;
            if (!OrderTallyWire.TryDecode(wire.Achievement, out OrderTallyViewData data))
            {
                return;
            }
            _data = data;
            _visible = false;
            _keys = new string[0];
            _labels = new string[0];
            if (Icons.Count > MaxCachedIcons)
            {
                // Piecemeal dishes change variant as each part is served, so the cache grows during a day.
                foreach (KeyValuePair<string, Texture2D> entry in Icons)
                {
                    if (entry.Value != null)
                    {
                        Object.Destroy(entry.Value);
                    }
                }
                foreach (Sprite s in Sprites.Values)
                {
                    Object.Destroy(s);
                }
                Icons.Clear();
                Sprites.Clear();
            }
            if (data.Items == null || data.Items.Length == 0 || data.Counts == null || data.Counts.Length == 0)
            {
                OrderDisplayScreen.Show(null, 0, null);
                return;
            }
            if (data.Viewers != null && Kitchen.Players.Main != null)
            {
                foreach (int id in data.Viewers)
                {
                    if (Kitchen.Players.Main.Get(id).IsLocalUser)
                    {
                        _visible = true;
                        break;
                    }
                }
            }
            _keys = new string[data.Items.Length];
            _labels = new string[data.Items.Length];
            int offset = 0;
            for (int i = 0; i < data.Items.Length; i++)
            {
                int n = data.ComponentCounts != null && i < data.ComponentCounts.Length ? data.ComponentCounts[i] : 0;
                List<int> parts = new List<int>(n);
                for (int j = 0; j < n && data.Components != null && offset + j < data.Components.Length; j++)
                {
                    parts.Add(data.Components[offset + j]);
                }
                offset += n;
                int item = data.Items[i];
                _keys[i] = item + ":" + string.Join(",", parts);
                _labels[i] = GameData.Main != null && GameData.Main.TryGet(item, out Item info, warn_if_fail: false) ? info.name : $"#{item}";
                // The first entry is always needed for the wall screens; the rest only for the HUD. Rendered here
                // (Update), not in OnGUI, so the snapshot camera never runs mid-IMGUI.
                if (_visible || i == 0)
                {
                    Icon(_keys[i], item, parts, _labels[i]);
                }
            }
            Texture2D first = Icons.TryGetValue(_keys[0], out Texture2D t) ? t : null;
            OrderDisplayScreen.Show(first == null ? null : SpriteFor(_keys[0], first), data.Counts[0], _labels[0]);
        }

        private static Sprite SpriteFor(string key, Texture2D tex)
        {
            if (!Sprites.TryGetValue(key, out Sprite sprite) || sprite == null)
            {
                sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
                Sprites[key] = sprite;
            }
            return sprite;
        }

        // Renders the dish the way vanilla's order bubble (ItemCollectionView.UpdateDrawnItem) builds it: instantiate
        // the item prefab, let its IItemSpecificView switch on the parts for the ordered components, and mark its
        // materials _IsAlwaysInside (the bubble does this; without it the world shaders treat the far-off snapshot
        // spot as outdoors). Then frame it like vanilla's food snapshot (tilted, camera straight down), but sized to
        // the dish's own renderer bounds rather than a fixed 1x1 unit square, which left small dishes a few pixels wide.
        // A null entry means "tried and failed"; the slot then shows the dish name instead.
        private static void Icon(string key, int item, List<int> parts, string label)
        {
            if (Icons.ContainsKey(key))
            {
                return;
            }
            Texture2D tex = null;
            GameObject go = null;
            float fade = Shader.GetGlobalFloat(NightFade);
            try
            {
                GameObject prefab = GameData.Main != null ? GameData.Main.GetPrefab(item) : null;
                if (prefab == null)
                {
                    throw new System.InvalidOperationException("no prefab");
                }
                ItemList components = parts.Count > 0 ? new ItemList(parts) : new ItemList(item);
                go = Object.Instantiate(prefab);
                go.transform.position = SnapshotSpot;
                go.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -0.5f, 0.5f), Vector3.up);
                go.GetComponent<IItemSpecificView>()?.PerformUpdate(item, components, true);

                MaterialPropertyBlock block = new MaterialPropertyBlock();
                bool any = false;
                Bounds bounds = default;
                List<string> names = new List<string>();
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(false))
                {
                    r.GetPropertyBlock(block);
                    block.SetFloat(AlwaysInside, 1f);
                    r.SetPropertyBlock(block);
                    if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer))
                    {
                        continue;
                    }
                    names.Add(r.name);
                    if (any)
                    {
                        bounds.Encapsulate(r.bounds);
                    }
                    else
                    {
                        bounds = r.bounds;
                        any = true;
                    }
                }
                if (!any)
                {
                    throw new System.InvalidOperationException("no visible renderers");
                }

                // The snapshot camera looks straight down with +z up, so the image spans the bounds' x and z.
                float half = Mathf.Max(0.05f, Mathf.Max(bounds.extents.x, bounds.extents.z) * 1.1f);
                Shader.SetGlobalFloat(NightFade, 0f);
                SnapshotTexture snap = Snapshot.RenderToTexture(IconPixels, IconPixels, go, half, half, -10f, 10f, go.transform.position - bounds.center);
                float covered = snap.Pixels.Count(p => p.a > 0.01f) / (float)snap.Pixels.Length;
                Debug.Log($"[ARM] Order Display: icon for {label} [{key}]: {names.Count} renderers ({string.Join(", ", names)}), "
                    + $"bounds size {bounds.size:F3}, half-height {half:F3}, {covered:P0} of pixels drawn");
                if (covered > 0f)
                {
                    tex = snap.Snapshot;
                }
                else
                {
                    Debug.LogWarning($"[ARM] Order Display: icon for {label} [{key}] rendered empty; showing its name instead");
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[ARM] Order Display: couldn't render icon for {label} [{key}] ({ex.Message}); showing its name instead");
            }
            finally
            {
                Shader.SetGlobalFloat(NightFade, fade);
                if (go != null)
                {
                    go.SetActive(false);
                    Object.Destroy(go);
                }
            }
            Icons[key] = tex;
        }

        private bool WantRow(out bool stoodDown)
        {
            stoodDown = false;
            if (!_visible || _data.Items == null || _data.Counts == null)
            {
                return false;
            }
            stoodDown = ModCommon.Hud.HudFlags.Up(ModCommon.Hud.HudFlags.FirstPersonRail);
            return !stoodDown;
        }

        private void LateUpdate()
        {
            bool want = WantRow(out bool stoodDown);
            StoodDownForChefView = stoodDown;
            RowShown = want;
            if (!want)
            {
                Native.Show(false);
                _nativeDrawn = false;
                SlotsShown = 0;
                return;
            }
            _nativeDrawn = false;
            if (!Native.Ensure())
            {
                return;
            }
            try
            {
                SlotsShown = UpdateNative();
                Native.Show(true);
                _nativeDrawn = true;
            }
            catch (System.Exception ex)
            {
                Native.Fail($"updating it threw {ex.GetType().Name}: {ex.Message}");
                _builtFor = null;
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            Native.Teardown();
        }

        // How many dish slots fit across the band (the last becomes "+N" when they don't all fit).
        private static int Fits(float width) =>
            Mathf.Max(1, Mathf.FloorToInt((width - (2f * ModCommon.Hud.HudLayout.EdgeInset) + GapUnits) / (SlotUnits + GapUnits)));

        private int UpdateNative()
        {
            if (_builtFor == null || _builtFor != Native.Root)
            {
                _builtFor = Native.Root;
                _slots.Clear();
            }
            float width = Native.Width;
            int total = Mathf.Min(_data.Items.Length, _data.Counts.Length);
            int fits = Fits(width);
            bool overflow = total > fits;
            int shown = overflow ? fits - 1 : total;
            int slots = overflow ? fits : total;
            float x = (-((slots * (SlotUnits + GapUnits)) - GapUnits) / 2f) + (SlotUnits / 2f);
            float y = ModCommon.Hud.HudLayout.BandTop - (SlotUnits / 2f);
            for (int i = 0; i < slots; i++)
            {
                while (_slots.Count <= i)
                {
                    _slots.Add(BuildSlot(Native.Root.transform));
                }
                NativeSlot s = _slots[i];
                ModCommon.Hud.NativeUi.Show(s.Root, true);
                s.Root.transform.localPosition = new Vector3(x + (i * (SlotUnits + GapUnits)), y, 0f);
                if (i < shown)
                {
                    Texture2D tex = i < _keys.Length && Icons.TryGetValue(_keys[i], out Texture2D t) ? t : null;
                    s.Image.Show(tex != null);
                    s.Image.Set(tex);
                    s.Name.Show(tex == null);
                    s.Name.Set(i < _labels.Length ? _labels[i] : "");
                    s.Count.Show(true);
                    s.Count.Set("x" + _data.Counts[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                else
                {
                    int hidden = 0;
                    for (int j = shown; j < total; j++)
                    {
                        hidden += _data.Counts[j];
                    }
                    s.Image.Show(false);
                    s.Name.Show(true);
                    s.Name.Set("+" + hidden.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    s.Count.Show(false);
                }
            }
            for (int i = slots; i < _slots.Count; i++)
            {
                ModCommon.Hud.NativeUi.Show(_slots[i].Root, false);
            }
            return slots;
        }

        private static NativeSlot BuildSlot(Transform parent)
        {
            GameObject root = ModCommon.Hud.NativeUi.Group("ARM order slot", parent);
            const float s = SlotUnits;
            var slot = new NativeSlot
            {
                Root = root,
                Panel = new ModCommon.Hud.UiPanel(ModCommon.Hud.NativeUi.Add<Kitchen.Modules.PanelElement>(root.transform)),
                Image = new ModCommon.Hud.UiImage(root.transform),
                Name = new ModCommon.Hud.UiText(ModCommon.Hud.NativeUi.Add<Kitchen.Modules.TextElement>(root.transform))
                    .Style(TMPro.TextAlignmentOptions.Center, 1.4f, 0.5f),
                Count = new ModCommon.Hud.UiText(ModCommon.Hud.NativeUi.Add<Kitchen.Modules.TextElement>(root.transform))
                    .Style(TMPro.TextAlignmentOptions.BottomRight, 1.8f),
            };
            slot.Panel.Place(0f, 0f, s, s);
            slot.Panel.Colour(Stripe);
            slot.Image.Place(0f, s * 0.06f, s * 0.72f);
            slot.Name.Place(0f, s * 0.06f, s * 0.9f, s * 0.7f);
            slot.Name.Tmp.enableWordWrapping = true;
            slot.Count.Place(0f, 0f, s * 0.9f, s * 0.88f, -0.15f);
            return slot;
        }

        private void OnGUI()
        {
            if (!WantRow(out _) || _nativeDrawn)
            {
                return;
            }
            _badge ??= new GUIStyle(GUI.skin.box)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
            _name ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                wordWrap = true,
                alignment = TextAnchor.UpperCenter,
            };

            // Same place as the native row: the top band, in a 720-high reference space.
            float scale = Screen.height / ModCommon.Hud.HudLayout.RefHeight;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float screenWidth = Screen.width / scale;
            int total = Mathf.Min(_data.Items.Length, _data.Counts.Length);
            int fits = Fits(screenWidth / ModCommon.Hud.HudLayout.RefPerUnit);
            bool overflow = total > fits;
            int shown = overflow ? fits - 1 : total;
            int slots = overflow ? fits : total;
            float x = (screenWidth - (slots * (Slot + Gap) - Gap)) / 2f;

            for (int i = 0; i < shown; i++)
            {
                Rect rect = new Rect(x + i * (Slot + Gap), Top, Slot, Slot);
                GUI.Box(rect, GUIContent.none);
                Texture2D tex = i < _keys.Length && Icons.TryGetValue(_keys[i], out Texture2D t) ? t : null;
                if (tex != null)
                {
                    GUI.DrawTexture(rect, tex, ScaleMode.ScaleToFit);
                }
                else if (i < _labels.Length)
                {
                    GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width - 4f, rect.height - 26f), _labels[i], _name);
                }
                GUI.Label(new Rect(rect.xMax - 26f, rect.yMax - 24f, 26f, 24f), _data.Counts[i].ToString(), _badge);
            }
            if (overflow)
            {
                int hidden = 0;
                for (int i = shown; i < total; i++)
                {
                    hidden += _data.Counts[i];
                }
                GUI.Label(new Rect(x + shown * (Slot + Gap), Top, Slot, Slot), $"+{hidden}", _badge);
            }
            GUI.matrix = oldMatrix;
        }
    }

    // On each placed display's prefab. Shows the most pressing order (the tally's first entry) on the wall screen.
    // The client-side HUD view pushes that entry here on every machine, so no per-display view data is needed:
    // every display shows the same thing, and the screen is blank when nothing is owed.
    public class OrderDisplayScreen : MonoBehaviour
    {
        public SpriteRenderer Icon;
        public Component Label;
        public float IconSize = 0.45f;

        private static readonly List<OrderDisplayScreen> Live = new List<OrderDisplayScreen>();
        private static Sprite _sprite;
        private static int _count;
        private static string _name;

        public static void Show(Sprite sprite, int count, string name)
        {
            if (sprite == _sprite && count == _count && name == _name)
            {
                return;
            }
            _sprite = sprite;
            _count = count;
            _name = name;
            foreach (OrderDisplayScreen screen in Live)
            {
                screen.Apply();
            }
        }

        private void OnEnable()
        {
            Live.Add(this);
            Apply();
        }

        private void OnDisable()
        {
            Live.Remove(this);
        }

        private void Apply()
        {
            if (Icon != null)
            {
                Icon.sprite = _sprite;
                Icon.enabled = _sprite != null;
                if (_sprite != null)
                {
                    // Sprites are made at one unit per texture width; scale to the screen.
                    Icon.transform.localScale = Vector3.one * IconSize;
                }
            }
            string text = _count <= 0 ? "" : _sprite != null ? $"x{_count}" : $"{_name} x{_count}";
            TimeMachine.TextLabel.SetText(Label, text);
        }
    }
}
