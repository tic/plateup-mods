using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using TMPro;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Hud.Style
{
    // Vanilla's UI building blocks, found at runtime on every machine (nothing here crosses the network; asset data is not
    // in the decompile). Vanilla's HUD and popups are world-space objects under one UI container that an orthographic UI
    // camera draws over the game (KC GameCreator.UIContainer / UICamera, shared with every system as the CViewDirectory
    // shared component; LocalViewRouter.CreateNewView parents every ViewMode.Screen view there and places it with
    // ViewHelpers.ScaleToBounds: (0,0) is the bottom left of the screen, (1,1) the top right). Menus and popups are built
    // from Kitchen.Modules elements instantiated from ModuleDirectory.Main's prefabs (ModuleDirectory.Add<T>), the same way
    // RM EndOfDayPopupView builds the end-of-day summary: PanelElement (the rounded backing; SetColour tints its
    // "_Highlight"), LabelElement / TextElement (TextMeshPro in the game's font), MoneyDisplayRow (label, number and a
    // divider line).
    public static class NativeUi
    {
        private static readonly FieldInfo CreatorContainer = AccessTools.Field(typeof(GameCreator), "UIContainer");
        private static bool _loggedRoot;
        private static bool _warnedRoot;

        // The UI container and camera on this machine, or false (logged once).
        public static bool TryRoot(out Transform container, out Camera camera)
        {
            container = null;
            camera = null;
            try
            {
                World world = World.DefaultGameObjectInjectionWorld;
                if (world != null && world.IsCreated)
                {
                    EntityManager em = world.EntityManager;
                    using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SAssetDirectory>());
                    if (q.CalculateEntityCount() == 1)
                    {
                        Entity e = q.GetSingletonEntity();
                        if (em.HasComponent<CViewDirectory>(e))
                        {
                            CViewDirectory dir = em.GetSharedComponentData<CViewDirectory>(e);
                            container = dir.UIContainer;
                            camera = dir.UICamera;
                        }
                    }
                }
                if (container == null || camera == null)
                {
                    GameCreator creator = UnityEngine.Object.FindObjectOfType<GameCreator>();
                    if (creator != null)
                    {
                        container = container != null ? container : CreatorContainer?.GetValue(creator) as Transform;
                        camera = camera != null ? camera : creator.UICamera;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_warnedRoot)
                {
                    _warnedRoot = true;
                    Debug.LogWarning($"[FTF] HUD style: looking up vanilla's UI container failed: {ex.Message}");
                }
                return false;
            }
            bool ok = container != null && camera != null && camera.orthographic;
            if (ok && !_loggedRoot)
            {
                _loggedRoot = true;
                Debug.Log($"[FTF] HUD style: vanilla UI container '{container.name}' (layer {container.gameObject.layer}), UI camera '{camera.name}' ortho size {camera.orthographicSize:0.##}, aspect {camera.aspect:0.###}");
            }
            else if (!ok && !_warnedRoot)
            {
                _warnedRoot = true;
                Debug.LogWarning($"[FTF] HUD style: vanilla UI container or camera not found (container {container != null}, camera {camera != null}); the HUD keeps its plain look");
            }
            return ok;
        }

        // The prefab vanilla instantiates for T, or null.
        public static T Prefab<T>() where T : Element
        {
            try
            {
                return ModuleDirectory.Main != null ? ModuleDirectory.Main.GetPrefab<T>() : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // Everything the styled HUD is built from, or false with what is missing (then the HUD keeps its plain IMGUI look).
        //  - PanelElement: the end-of-day summary's backing (child "Quad", shader "UI Panel", _Highlight the coloured
        //    bottom stripe; PlayerElement tints the join bar's panels the same way);
        //  - TextElement: its white centred description text; LabelElement: its blue "Earnings" heading (both TextMeshPro
        //    "Reference - Primary Text", sized in world units: fontSize / 10 is about one line's height);
        //  - the Shapes Rectangle of ConsentElement ("Bar") and the Shapes Line of MoneyDisplayRow ("Line", the divider over
        //    the total), copied for bars and dividers: the day-progress bar (TimeDisplayView "Backing"/"Grey"/"Bar") is made
        //    of the same rounded Shapes rectangles;
        // The HUD's large font for the countdown is looked up separately (LargeFont), when it is first needed.
        public sealed class Kit
        {
            public PanelElement Panel;
            public TextElement Text;
            public LabelElement Heading;
            public Shapes.Rectangle Rect;
            public Shapes.Line Line;
        }

        // The HUD's large font ("Reference - Large Text", DayDisplayView's labels), or null while that view doesn't exist.
        public static TMP_FontAsset LargeFont()
        {
            DayDisplayView day = UnityEngine.Object.FindObjectOfType<DayDisplayView>();
            return day != null ? day.GetComponentInChildren<TextMeshPro>(true)?.font : null;
        }

        public static bool TryKit(out Kit kit, out string missing)
        {
            kit = new Kit
            {
                Panel = Prefab<PanelElement>(),
                Text = Prefab<TextElement>(),
                Heading = Prefab<LabelElement>(),
                Rect = Prefab<ConsentElement>()?.GetComponentInChildren<Shapes.Rectangle>(true),
                Line = Prefab<MoneyDisplayRow>()?.GetComponentInChildren<Shapes.Line>(true),
            };
            var gaps = new List<string>();
            if (kit.Panel == null || kit.Panel.GetComponentInChildren<MeshRenderer>(true) == null)
            {
                gaps.Add("PanelElement");
            }
            if (kit.Text == null || kit.Text.GetComponentInChildren<TextMeshPro>(true) == null)
            {
                gaps.Add("TextElement");
            }
            if (kit.Heading == null || kit.Heading.GetComponentInChildren<TextMeshPro>(true) == null)
            {
                gaps.Add("LabelElement");
            }
            if (kit.Rect == null)
            {
                gaps.Add("ConsentElement's Rectangle");
            }
            if (kit.Line == null)
            {
                gaps.Add("MoneyDisplayRow's Line");
            }
            missing = string.Join(", ", gaps);
            return gaps.Count == 0;
        }

        // A vanilla element under parent, on the UI layer, without colliders (vanilla's panels carry MeshColliders for the
        // menus' mouse; the HUD takes no input).
        public static T Add<T>(Transform parent) where T : Element
        {
            T element = ModuleDirectory.Add<T>(parent);
            Prepare(element.gameObject, parent.gameObject.layer);
            return element;
        }

        // A copy of a vanilla object (a Shapes rectangle or line inside a prefab) under parent.
        public static T Copy<T>(T original, Transform parent) where T : Component
        {
            T copy = UnityEngine.Object.Instantiate(original, parent, false);
            copy.gameObject.SetActive(true);
            Transform t = copy.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            Prepare(copy.gameObject, parent.gameObject.layer);
            return copy;
        }

        private static void Prepare(GameObject go, int layer)
        {
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.Destroy(c);
            }
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
            }
        }

        // Test hook (the harness's "call"): what this machine's vanilla UI is made of. The UI camera and container, the
        // module prefabs, and the hierarchy of the vanilla HUD views and any open end-of-day summary (renderers with
        // their material and colours, texts with font, size and colour). For GAME_INTERNALS; not used by the HUD.
        public static string Describe()
        {
            var sb = new StringBuilder();
            if (TryRoot(out Transform container, out Camera camera))
            {
                Bounds b = ViewHelpers.GetOrthoCameraBounds(camera);
                sb.Append($"container {Path(container)} layer {container.gameObject.layer} pos {container.position} scale {container.lossyScale}\n");
                sb.Append($"camera {camera.name} ortho {camera.orthographicSize} aspect {camera.aspect} pos {camera.transform.position} rot {camera.transform.eulerAngles} mask {camera.cullingMask} depth {camera.depth} bounds {b.center} {b.size}\n");
            }
            else
            {
                sb.Append("no UI root\n");
            }
            sb.Append("prefabs:");
            if (ModuleDirectory.Main != null && AccessTools.Field(typeof(ModuleDirectory), "DefaultModule")?.GetValue(ModuleDirectory.Main) is System.Collections.IDictionary modules)
            {
                foreach (System.Collections.DictionaryEntry m in modules)
                {
                    sb.Append(' ').Append((m.Key as Type)?.Name);
                }
            }
            sb.Append('\n');
            foreach (MonoBehaviour view in Views())
            {
                sb.Append("== ").Append(view.GetType().Name).Append(' ').Append(Path(view.transform)).Append('\n');
                Hierarchy(sb, view.transform, 0);
            }
            string text = sb.ToString();
            Debug.Log("[FTF] HUD style: vanilla UI described\n" + text);
            return text;
        }

        private static IEnumerable<MonoBehaviour> Views()
        {
            foreach (Type t in new[] { typeof(MoneyDisplayView), typeof(DayDisplayView), typeof(EndOfDayPopupView), typeof(GenericChoiceView) })
            {
                foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(t))
                {
                    yield return (MonoBehaviour)o;
                }
            }
            foreach (MonoBehaviour b in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
            {
                string n = b.GetType().Name;
                if (n == "TimeDisplayView" || n == "PlayerInfoManager")
                {
                    yield return b;
                }
            }
        }

        private static void Hierarchy(StringBuilder sb, Transform t, int depth)
        {
            if (depth > 7)
            {
                return;
            }
            sb.Append(' ', depth * 2).Append(t.name).Append(t.gameObject.activeInHierarchy ? "" : " (off)")
                .Append($" lp {t.localPosition} ls {t.localScale} layer {t.gameObject.layer}");
            foreach (Component c in t.GetComponents<Component>())
            {
                if (c == null || c is Transform)
                {
                    continue;
                }
                sb.Append(" [").Append(c.GetType().Name);
                if (c is TextMeshPro tmp)
                {
                    RectTransform rt = tmp.rectTransform;
                    sb.Append($" font {tmp.font?.name} size {tmp.fontSize} auto {tmp.enableAutoSizing} colour {Hex(tmp.color)} style {tmp.fontStyle} align {tmp.alignment} rect {rt.sizeDelta} text '{Short(tmp.text)}' mat {tmp.fontSharedMaterial?.name}");
                }
                else if (c is SpriteRenderer sr)
                {
                    sb.Append($" sprite {sr.sprite?.name} tex {sr.sprite?.texture?.name} colour {Hex(sr.color)} drawMode {sr.drawMode} size {sr.size}");
                }
                else if (c is Renderer r)
                {
                    Material m = r.sharedMaterial;
                    sb.Append($" mat {m?.name} shader {m?.shader?.name}");
                    if (m != null)
                    {
                        foreach (string p in new[] { "_Color", "_BaseColor", "_Highlight", "_Colour", "_Color0", "_Color1" })
                        {
                            if (m.HasProperty(p))
                            {
                                sb.Append($" {p} {Hex(m.GetColor(p))}");
                            }
                        }
                        if (m.mainTexture != null)
                        {
                            sb.Append($" tex {m.mainTexture.name}");
                        }
                    }
                    if (r is MeshRenderer && r.GetComponent<MeshFilter>()?.sharedMesh is Mesh mesh)
                    {
                        sb.Append($" mesh {mesh.name} {mesh.bounds.size}");
                    }
                }
                sb.Append(']');
            }
            sb.Append('\n');
            foreach (Transform child in t)
            {
                Hierarchy(sb, child, depth + 1);
            }
        }

        private static string Path(Transform t) => t == null ? "-" : t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

        private static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGBA(c);

        private static string Short(string s) => s == null ? "" : (s.Length > 40 ? s.Substring(0, 40) : s).Replace("\n", "\\n");
    }
}
