using System.Collections.Generic;
using System.Reflection;
using RollingRivals.Economy;
using RollingRivals.Identity;
using HarmonyLib;
using Kitchen;
using KitchenData;
using KitchenLib.References;
using ModCommon;
using UnityEngine;

namespace RollingRivals.ToGo
{
    // Milestone H's to-go look, client side on every machine while a match lot is loaded (ClientMatch), data untouched (so
    // MergeCondition.OnlyWithPlate and every recipe keep working; research option A):
    //  - the plate becomes an open cardboard tray. KC ItemView.UpdateData instantiates the item's prefab (private
    //    PrefabContainer) and calls its IItemSpecificView; a plated dish's KC ItemGroupView maps each component item to the
    //    GameObject it shows (ComponentGroups: Item, GameObject or Objects), so the Plate's GameObject is found by item ID,
    //    its renderers are switched off and a tray is parented to it (so the tray shows exactly when vanilla shows the
    //    plate). A lone plate (ItemID Plate) gets the same on its whole prefab;
    //  - the plate stack becomes a box dispenser: KC ApplianceView.UpdateData instantiates the appliance's prefab (private
    //    Prefab); for every appliance ShopRules judges Reskin (servingware providers, the Plate's DedicatedProvider among
    //    them) its renderers are switched off and a dispenser box is added, which joins the view's MeshRenderers so the
    //    interaction highlight still shows. The Auto Plater keeps its look and gets a stack of flat boxes on top.
    // Outside a match everything changed is put back on the next update of the view (views are pooled).
    public static class ToGoBoxArt
    {
        private static readonly FieldInfo ItemPrefab = AccessTools.Field(typeof(ItemView), "PrefabContainer");
        private static readonly FieldInfo AppliancePrefab = AccessTools.Field(typeof(ApplianceView), "Prefab");
        private static readonly FieldInfo ApplianceRenderers = AccessTools.Field(typeof(ApplianceView), "MeshRenderers");
        private static readonly Dictionary<int, int> DispenserKind = new Dictionary<int, int>();
        private static Material _cardboard;
        private static Material _slot;
        private static bool _logged;

        public static int Trays { get; private set; }
        public static int Dispensers { get; private set; }

        public static Material Cardboard
        {
            get
            {
                if (_cardboard == null)
                {
                    Material source = ModUtil.FindMaterial("Cardboard", "Paper - Brown", "Wood - Light", "Wood - Default", "Plastic - Orange");
                    _cardboard = TruckLook.Copy(source, "RR Cardboard");
                    TruckLook.SetColour(_cardboard, new Color(0.78f, 0.6f, 0.4f));
                    _slot = ModUtil.FindMaterial("Plastic - Dark Grey", "Plastic - Black");
                    if (!_logged)
                    {
                        _logged = true;
                        Debug.Log($"[RR] To-go box art: cardboard from {(source != null ? source.name : "a default material")}");
                    }
                }
                return _cardboard;
            }
        }

        public static void Item(ItemView view, ItemView.ViewData data)
        {
            bool want = ClientMatch.Active;
            if (!want && view.GetComponent<ToGoMark>() == null)
            {
                return;
            }
            var container = ItemPrefab?.GetValue(view) as GameObject;
            if (container == null)
            {
                return;
            }
            var plates = new List<GameObject>();
            bool byName = false;
            if (want)
            {
                if (data.ItemID == AssetReference.Plate)
                {
                    plates.Add(container);
                }
                else if (data.Components.Contains(AssetReference.Plate) || IsServedDish(data.ItemID))
                {
                    foreach (ItemGroupView group in container.GetComponentsInChildren<ItemGroupView>(true))
                    {
                        if (group.ComponentGroups == null)
                        {
                            continue;
                        }
                        foreach (ItemGroupView.ComponentGroup g in group.ComponentGroups)
                        {
                            if (g.Item == null || g.Item.ID != AssetReference.Plate)
                            {
                                continue;
                            }
                            if (g.Objects != null && g.Objects.Count > 0)
                            {
                                plates.AddRange(g.Objects);
                            }
                            else if (g.GameObject != null)
                            {
                                plates.Add(g.GameObject);
                            }
                        }
                    }
                    // Playtest 1 (v0.2-C): some plated dishes (steak, toast) still showed a plate. Their prefab draws the
                    // plate as a fixed child, not as an ItemGroupView component group, so nothing above finds it. Fall back
                    // to the children named like a plate.
                    if (plates.Count == 0)
                    {
                        byName = true;
                        FindPlatesByName(container.transform, plates);
                        if (plates.Count == 0 && UnmatchedLogged.Add(data.ItemID))
                        {
                            Debug.Log($"[RR] To-go box art: no plate found in item {data.ItemID} ({container.name}): {Hierarchy(container.transform)}");
                        }
                    }
                }
            }
            foreach (ToGoTray tray in container.GetComponentsInChildren<ToGoTray>(true))
            {
                if (!plates.Contains(tray.gameObject))
                {
                    tray.Restore();
                }
            }
            foreach (GameObject plate in plates)
            {
                ToGoTray tray = plate.GetComponent<ToGoTray>() ?? plate.AddComponent<ToGoTray>();
                tray.OnlyPlateNamed = byName;
                if (tray.Apply())
                {
                    Trays++;
                }
            }
            if (plates.Count > 0 && view.GetComponent<ToGoMark>() == null)
            {
                view.gameObject.AddComponent<ToGoMark>();
            }
        }

        private static readonly HashSet<int> UnmatchedLogged = new HashSet<int>();
        private static readonly Dictionary<int, bool> ServedDish = new Dictionary<int, bool>();

        // v0.2-C (MechChef rr-v02-togo): "Steak - Plated" and "Breakfast - Plated" don't list the Plate among their
        // components, though their prefab draws one. A served dish is also an item that left dirty servingware before
        // the match cleared DirtiesTo (ApplyToGoServingware, host), or, on any machine, one whose name says Plated.
        private static bool IsServedDish(int itemId)
        {
            if (ApplyToGoServingware.WasDirtying(itemId))
            {
                return true;
            }
            if (!ServedDish.TryGetValue(itemId, out bool served))
            {
                served = GameData.Main.TryGet(itemId, out KitchenData.Item item) && item.name.IndexOf("Plated", System.StringComparison.OrdinalIgnoreCase) >= 0;
                ServedDish[itemId] = served;
            }
            return served;
        }

        // The outermost children whose name says plate (e.g. "Plate", "Plate (1)", "Steak Plate") and that draw something.
        // RR's own trays are skipped.
        private static void FindPlatesByName(Transform root, List<GameObject> plates)
        {
            foreach (Transform child in root)
            {
                if (child.GetComponent<ToGoTray>() == null && child.name.IndexOf("plate", System.StringComparison.OrdinalIgnoreCase) >= 0
                    && !child.name.StartsWith("RR ", System.StringComparison.Ordinal) && child.GetComponentInChildren<Renderer>(true) != null)
                {
                    plates.Add(child.gameObject);
                    continue;
                }
                if (child.GetComponent<ToGoTray>() != null)
                {
                    plates.Add(child.gameObject);
                    continue;
                }
                FindPlatesByName(child, plates);
            }
        }

        private static string Hierarchy(Transform root)
        {
            var names = new List<string>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root && t.GetComponent<Renderer>() != null)
                {
                    names.Add(t.name);
                }
            }
            return string.Join(", ", names);
        }

        public static void Appliance(ApplianceView view, ApplianceView.ViewData data)
        {
            bool want = ClientMatch.Active;
            if (!want && view.GetComponent<ToGoMark>() == null)
            {
                return;
            }
            var prefab = AppliancePrefab?.GetValue(view) as GameObject;
            if (prefab == null)
            {
                return;
            }
            int kind = want ? Kind(data.ApplianceID) : 0;
            ToGoDispenser dispenser = prefab.GetComponent<ToGoDispenser>();
            if (kind == 0)
            {
                dispenser?.Restore();
                return;
            }
            if (dispenser == null)
            {
                dispenser = prefab.AddComponent<ToGoDispenser>();
            }
            if (dispenser.Apply(kind == 1, out MeshRenderer added))
            {
                Dispensers++;
                if (added != null && ApplianceRenderers?.GetValue(view) is MeshRenderer[] renderers)
                {
                    var list = new List<MeshRenderer>(renderers) { added };
                    ApplianceRenderers.SetValue(view, list.ToArray());
                }
            }
            if (view.GetComponent<ToGoMark>() == null)
            {
                view.gameObject.AddComponent<ToGoMark>();
            }
        }

        // 1: a servingware provider (the plate stack): a dispenser box over it. 2: the Auto Plater: boxes on top. 0: neither.
        private static int Kind(int applianceId)
        {
            if (!DispenserKind.TryGetValue(applianceId, out int kind))
            {
                kind = applianceId == ApplianceReferences.AutoPlater ? 2 : ShopRules.Judge(applianceId, out _) == ShopVerdict.Reskin ? 1 : 0;
                DispenserKind[applianceId] = kind;
            }
            return kind;
        }

        // Highest point and footprint of the visible meshes under root, in root's local space, from the mesh bounds (a view
        // may still be inactive, when Renderer.bounds is empty).
        public static Bounds LocalBounds(Transform root, Transform skip)
        {
            bool any = false;
            var b = new Bounds();
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || (skip != null && mf.transform.IsChildOf(skip)))
                {
                    continue;
                }
                Bounds m = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = root.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any)
                    {
                        b = new Bounds(p, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        b.Encapsulate(p);
                    }
                }
            }
            return any ? b : new Bounds(new Vector3(0f, 0.02f, 0f), new Vector3(0.5f, 0.04f, 0.5f));
        }

        public static Material Slot => _slot;
    }

    // On an item or appliance view RR changed, so it is put back once no match is loaded.
    internal sealed class ToGoMark : MonoBehaviour
    {
    }

    // On a plate's GameObject: its own renderers off and a cardboard tray in their place, or back to the plate.
    internal sealed class ToGoTray : MonoBehaviour
    {
        private readonly List<Renderer> _hidden = new List<Renderer>();
        private GameObject _tray;

        // Found by name (ToGoBoxArt.FindPlatesByName): the food may be a child of the plate, so only renderers on
        // plate-named objects are hidden.
        public bool OnlyPlateNamed { get; set; }

        public bool Apply()
        {
            if (_tray != null && _tray.activeSelf)
            {
                return false;
            }
            if (_tray == null)
            {
                Bounds b = ToGoBoxArt.LocalBounds(transform, null);
                var batch = new MeshBatch();
                float w = Mathf.Max(0.2f, b.size.x * 0.95f);
                float d = Mathf.Max(0.2f, b.size.z * 0.95f);
                const float t = 0.015f;
                const float wall = 0.07f;
                float y = b.min.y;
                batch.Cube(new Vector3(b.center.x, y + (t / 2f), b.center.z), Quaternion.identity, new Vector3(w, t, d));
                batch.Cube(new Vector3(b.center.x, y + (wall / 2f), b.center.z - (d / 2f)), Quaternion.identity, new Vector3(w, wall, t));
                batch.Cube(new Vector3(b.center.x, y + (wall / 2f), b.center.z + (d / 2f)), Quaternion.identity, new Vector3(w, wall, t));
                batch.Cube(new Vector3(b.center.x - (w / 2f), y + (wall / 2f), b.center.z), Quaternion.identity, new Vector3(t, wall, d));
                batch.Cube(new Vector3(b.center.x + (w / 2f), y + (wall / 2f), b.center.z), Quaternion.identity, new Vector3(t, wall, d));
                var holder = new GameObject("RR To-go tray");
                holder.transform.SetParent(transform, false);
                batch.Build(holder.transform, "Tray", ToGoBoxArt.Cardboard);
                _tray = holder;
            }
            _hidden.Clear();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.enabled && !r.transform.IsChildOf(_tray.transform)
                    && (!OnlyPlateNamed || r.name.IndexOf("plate", System.StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    r.enabled = false;
                    _hidden.Add(r);
                }
            }
            _tray.SetActive(true);
            return true;
        }

        public void Restore()
        {
            foreach (Renderer r in _hidden)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }
            _hidden.Clear();
            if (_tray != null)
            {
                _tray.SetActive(false);
            }
        }
    }

    // On an appliance prefab instance: the to-go box dispenser look.
    internal sealed class ToGoDispenser : MonoBehaviour
    {
        private readonly List<Renderer> _hidden = new List<Renderer>();
        private GameObject _overlay;

        public bool Apply(bool replace, out MeshRenderer added)
        {
            added = null;
            if (_overlay != null && _overlay.activeSelf)
            {
                return false;
            }
            if (_overlay == null)
            {
                Bounds b = ToGoBoxArt.LocalBounds(transform, null);
                var box = new MeshBatch();
                var slot = new MeshBatch();
                if (replace)
                {
                    // A cardboard dispenser where the stack was, with a slot and a tray sticking out of the front (-z).
                    float h = Mathf.Clamp(b.max.y, 0.6f, 1.2f);
                    box.Cube(new Vector3(0f, h / 2f, 0f), Quaternion.identity, new Vector3(0.7f, h, 0.7f));
                    box.Cube(new Vector3(0f, h + 0.01f, 0f), Quaternion.identity, new Vector3(0.72f, 0.02f, 0.12f));
                    slot.Cube(new Vector3(0f, h * 0.55f, -0.351f), Quaternion.identity, new Vector3(0.45f, 0.08f, 0.01f));
                    box.Cube(new Vector3(0f, (h * 0.55f) - 0.02f, -0.42f), Quaternion.identity, new Vector3(0.36f, 0.03f, 0.14f));
                }
                else
                {
                    // Flat-packed boxes on top of the Auto Plater.
                    float top = b.max.y;
                    box.Cube(new Vector3(0f, top + 0.05f, 0f), Quaternion.identity, new Vector3(0.5f, 0.1f, 0.5f));
                    box.Cube(new Vector3(0.03f, top + 0.15f, -0.02f), Quaternion.Euler(0f, 12f, 0f), new Vector3(0.46f, 0.1f, 0.46f));
                }
                _overlay = new GameObject("RR To-go dispenser");
                _overlay.transform.SetParent(transform, false);
                added = box.Build(_overlay.transform, "Box", ToGoBoxArt.Cardboard);
                slot.Build(_overlay.transform, "Slot", ToGoBoxArt.Slot);
            }
            _hidden.Clear();
            if (replace)
            {
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                {
                    if (r.enabled && !r.transform.IsChildOf(_overlay.transform))
                    {
                        r.enabled = false;
                        _hidden.Add(r);
                    }
                }
            }
            _overlay.SetActive(true);
            return true;
        }

        public void Restore()
        {
            foreach (Renderer r in _hidden)
            {
                if (r != null)
                {
                    r.enabled = true;
                }
            }
            _hidden.Clear();
            if (_overlay != null)
            {
                _overlay.SetActive(false);
            }
        }
    }

    [HarmonyPatch(typeof(ItemView), "UpdateData")]
    public static class ToGoItemPatch
    {
        public static void Postfix(ItemView __instance, ItemView.ViewData view_data) => ToGoBoxArt.Item(__instance, view_data);
    }

    [HarmonyPatch(typeof(ApplianceView), "UpdateData")]
    public static class ToGoAppliancePatch
    {
        public static void Postfix(ApplianceView __instance, ApplianceView.ViewData view_data) => ToGoBoxArt.Appliance(__instance, view_data);
    }
}
