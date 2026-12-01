using System;
using System.Collections.Generic;
using System.Reflection;
using Kitchen;
using Kitchen.Modules;
using TMPro;
using Unity.Entities;
using UnityEngine;

namespace ModCommon.Hud
{
    // Shared screen layout for the HUD pieces several mods draw at the top and left of the screen, so they never
    // overlap each other at any aspect ratio. Units are vanilla's UI units: the UI camera is orthographic, 10 units from
    // the bottom (-5) to the top (+5) of the screen, and the width is 10 x aspect (17.8 at 16:9, 16 at 16:10, 13.3 at 4:3,
    // 23.7 at 21:9), centred on 0. Everything scales with the screen height; only the width varies.
    //
    //   top band (y 3.95 .. 2.75): Chef View's ticket rail OR ARM's Order Display row (ARM stands down while the rail is
    //                              up, see HudFlags), below vanilla's day bar and day label;
    //   left column (y 2.6 ..):    the patience summary (4 rows at most, bottom 0.54);
    //   edge arrows:               inside the screen edge, never above BandBottom - margin, and right of the left column
    //                              while the patience summary is shown.
    // IMGUI fallbacks use the same numbers in a 720-high reference space (RefPx: 72 reference pixels per unit).
    public static class HudLayout
    {
        public const float ScreenUnits = 10f;
        public const float Top = 5f;
        public const float BandTop = 3.95f;
        public const float BandBottom = 2.75f;
        public const float BandHeight = BandTop - BandBottom;
        public const float EdgeInset = 0.3f;

        public const float SideTop = 2.6f;
        public const float SideLeftInset = 0.15f;
        public const float SideWidth = 2.1f;
        public const float SideRowHeight = 0.47f;
        public const float SideGap = 0.06f;

        public const float ArrowMargin = 0.45f;
        public const float ArrowSize = 0.42f;

        // Reference pixels (720-high screen) per UI unit, for IMGUI fallbacks.
        public const float RefHeight = 720f;
        public const float RefPerUnit = RefHeight / ScreenUnits;

        // Distance from the top of the screen to UI y, in reference pixels.
        public static float RefFromTop(float y) => (Top - y) * RefPerUnit;

        public static float Ref(float units) => units * RefPerUnit;

        // The screen's width in UI units for this camera (vanilla's own bounds for screen-space views).
        public static float Width(Camera uiCamera) => uiCamera != null
            ? ViewHelpers.GetOrthoCameraBounds(uiCamera).size.x
            : ScreenUnits * Screen.width / Mathf.Max(1f, Screen.height);

        // Right edge of the patience summary column, measured from the screen's left edge.
        public static float SideRightInset => SideLeftInset + SideWidth;

        // n equal slots of at most maxWidth across the band, with gap between; returns the slot width.
        public static float FitSlots(int n, float width, float maxWidth, float gap)
        {
            float avail = width - (2f * EdgeInset) - (Mathf.Max(0, n - 1) * gap);
            return Mathf.Min(maxWidth, avail / Mathf.Max(1, n));
        }
    }

    // Process-wide flags between independent mods (no assembly references): AppDomain data slots, like PatienceHud's
    // claim. A flag is "up" if it was raised this frame or the previous one (the raiser and reader may run in
    // different update phases).
    public static class HudFlags
    {
        // Raised every frame by Chef View while this machine's first-person ticket rail is on screen. ARM's Order
        // Display HUD row stands down while it is up (the wall screens keep working).
        public const string FirstPersonRail = "tic.Hud.FirstPersonRail";

        public static void Raise(string slot) => AppDomain.CurrentDomain.SetData(slot, Time.frameCount);

        public static bool Up(string slot) => AppDomain.CurrentDomain.GetData(slot) is int frame && frame >= Time.frameCount - 1;

        // True while some copy of the patience summary holds this frame's (or the last frame's) claim.
        public static bool PatienceSummaryShown =>
            AppDomain.CurrentDomain.GetData("tic.PatienceHud.Claim") is int[] claim && claim.Length == 2 && claim[0] >= Time.frameCount - 1;
    }

    // Vanilla's UI building blocks, found at runtime on this machine (same approach as Rolling Rivals' Hud/Style/NativeUi):
    // vanilla's HUD and popups are world-space objects under one UI container that the orthographic UI camera draws over
    // the game (CViewDirectory.UIContainer / UICamera). Elements are instantiated from ModuleDirectory.Main's prefabs
    // (PanelElement backing with a coloured bottom stripe, TextElement TextMeshPro in the game's font), plus copies of
    // the Shapes rectangle in ConsentElement (bars) and the Shapes line in MoneyDisplayRow (arrows). Nothing here touches
    // the network or game state.
    public static class NativeUi
    {
        private static readonly FieldInfo CreatorContainer =
            typeof(GameCreator).GetField("UIContainer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public sealed class Kit
        {
            public PanelElement Panel;
            public TextElement Text;
            public Shapes.Rectangle Rect;
            public Shapes.Line Line;
        }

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
            catch (Exception)
            {
                return false;
            }
            return container != null && camera != null && camera.orthographic;
        }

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

        public static bool TryKit(out Kit kit, out string missing)
        {
            kit = new Kit
            {
                Panel = Prefab<PanelElement>(),
                Text = Prefab<TextElement>(),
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

        public static T Add<T>(Transform parent) where T : Element
        {
            T element = ModuleDirectory.Add<T>(parent);
            Prepare(element.gameObject, parent.gameObject.layer);
            return element;
        }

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

        public static GameObject Group(string name, Transform parent)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            return go;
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

        public static void Show(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on)
            {
                go.SetActive(on);
            }
        }

        public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGBA(c);
    }

    // Handles on the vanilla pieces (see RR Hud/Style/UiParts). Positions are local to the parent, in UI units, z toward
    // the camera negative. Setters only touch Unity when the value changes. Text colour goes into rich text (<color>):
    // the elements' Animators may own the vertex colour.
    public sealed class UiText
    {
        public readonly GameObject Go;
        public readonly TextMeshPro Tmp;
        private string _text;

        public UiText(Element element)
        {
            Go = element.gameObject;
            Tmp = element.GetComponentInChildren<TextMeshPro>(true);
            Tmp.richText = true;
            Tmp.enableWordWrapping = false;
            _text = Tmp.text;
        }

        public string Text => _text;

        public void Set(string text)
        {
            text = text ?? "";
            if (_text != text)
            {
                _text = text;
                Tmp.text = text;
            }
        }

        public UiText Place(float x, float y, float width, float height, float z = -0.1f)
        {
            Go.transform.localPosition = new Vector3(x, y, z);
            Tmp.rectTransform.sizeDelta = new Vector2(width, height);
            return this;
        }

        public UiText Style(TextAlignmentOptions align, float maxSize, float minSize = 0.6f)
        {
            Tmp.alignment = align;
            Tmp.enableAutoSizing = true;
            Tmp.fontSizeMax = maxSize;
            Tmp.fontSizeMin = Mathf.Min(minSize, maxSize);
            Tmp.overflowMode = TextOverflowModes.Ellipsis;
            return this;
        }

        public void Show(bool on) => NativeUi.Show(Go, on);
    }

    public sealed class UiPanel
    {
        public readonly GameObject Go;
        private readonly PanelElement _element;
        private readonly Transform _quad;
        private Color _colour = new Color(-1f, 0f, 0f);

        public UiPanel(PanelElement element)
        {
            _element = element;
            Go = element.gameObject;
            _quad = element.GetComponentInChildren<MeshRenderer>(true).transform;
        }

        public void Place(float x, float y, float width, float height, float z = 0f)
        {
            Go.transform.localPosition = new Vector3(x, y, z);
            _quad.localPosition = Vector3.zero;
            _quad.localScale = new Vector3(width, height, 1f);
        }

        // The coloured stripe along the panel's bottom.
        public void Colour(Color c)
        {
            if (c != _colour)
            {
                _colour = c;
                _element.SetColour(c);
            }
        }

        public void Show(bool on) => NativeUi.Show(Go, on);
    }

    public sealed class UiRect
    {
        public readonly Shapes.Rectangle Shape;
        private readonly float _corner;
        private Color _colour = new Color(-1f, 0f, 0f);

        public UiRect(Shapes.Rectangle shape, float corner)
        {
            Shape = shape;
            _corner = corner;
            Shape.Type = Shapes.Rectangle.RectangleType.RoundedSolid;
            Shape.Pivot = Shapes.RectPivot.Center;
            Shape.CornerRadius = corner;
        }

        public void Place(float x, float y, float width, float height, float z)
        {
            Shape.transform.localPosition = new Vector3(x, y, z);
            if (!Mathf.Approximately(Shape.Width, width) || !Mathf.Approximately(Shape.Height, height))
            {
                Shape.Width = Mathf.Max(0f, width);
                Shape.Height = Mathf.Max(0f, height);
                Shape.CornerRadius = Mathf.Min(_corner, Mathf.Min(Shape.Width, Shape.Height) / 2f);
            }
        }

        public void Colour(Color c)
        {
            if (c != _colour)
            {
                _colour = c;
                Shape.Color = c;
            }
        }

        public void Show(bool on) => NativeUi.Show(Shape.gameObject, on);
    }

    // A horizontal bar like vanilla's patience and day-progress bars: a dark rounded track and a coloured fill.
    public sealed class UiBar
    {
        public static readonly Color TrackColour = new Color(0.10f, 0.11f, 0.22f, 0.95f);

        private readonly UiRect _track;
        private readonly UiRect _fill;
        private float _x;
        private float _y;
        private float _width;
        private float _height;
        private float _share = -1f;

        public UiBar(NativeUi.Kit kit, Transform parent)
        {
            _track = new UiRect(NativeUi.Copy(kit.Rect, parent), 0.06f);
            _fill = new UiRect(NativeUi.Copy(kit.Rect, parent), 0.06f);
            _track.Colour(TrackColour);
        }

        public void Place(float x, float y, float width, float height)
        {
            _x = x;
            _y = y;
            _width = width;
            _height = height;
            _share = -1f;
            _track.Place(x, y, width, height, -0.05f);
        }

        // share < 0 shows the empty track only.
        public void Set(float share, Color colour)
        {
            if (!Mathf.Approximately(share, _share))
            {
                _share = share;
                float w = _width * Mathf.Clamp01(share);
                _fill.Show(w > 0.01f);
                _fill.Place(_x - (_width / 2f) + (w / 2f), _y, w, _height, -0.07f);
            }
            _fill.Colour(colour);
        }

        public void Show(bool on)
        {
            _track.Show(on);
            _fill.Show(on && _share > 0f);
        }
    }

    // An arrow (chevron) made of two copies of vanilla's Shapes line, pointing up at angle 0; the angle turns it
    // clockwise in degrees (90 = right), like a bearing.
    public sealed class UiArrow
    {
        public readonly GameObject Go;
        private readonly Shapes.Line _a;
        private readonly Shapes.Line _b;
        private Color _colour = new Color(-1f, 0f, 0f);
        private float _size = -1f;

        public UiArrow(NativeUi.Kit kit, Transform parent)
        {
            Go = NativeUi.Group("arrow", parent);
            _a = NativeUi.Copy(kit.Line, Go.transform);
            _b = NativeUi.Copy(kit.Line, Go.transform);
            foreach (Shapes.Line l in new[] { _a, _b })
            {
                l.ThicknessSpace = Shapes.ThicknessSpace.Meters;
                l.EndCaps = Shapes.LineEndCap.Round;
            }
        }

        public void Place(float x, float y, float size, float angle, float z = -0.12f)
        {
            Go.transform.localPosition = new Vector3(x, y, z);
            Go.transform.localRotation = Quaternion.Euler(0f, 0f, -angle);
            if (!Mathf.Approximately(size, _size))
            {
                _size = size;
                float h = size / 2f;
                Vector3 tip = new Vector3(0f, h * 0.7f, 0f);
                _a.Start = new Vector3(-h * 0.8f, -h * 0.5f, 0f);
                _a.End = tip;
                _b.Start = new Vector3(h * 0.8f, -h * 0.5f, 0f);
                _b.End = tip;
                _a.Thickness = size * 0.22f;
                _b.Thickness = size * 0.22f;
            }
        }

        public void Colour(Color c)
        {
            if (c != _colour)
            {
                _colour = c;
                _a.Color = c;
                _b.Color = c;
            }
        }

        public void Show(bool on) => NativeUi.Show(Go, on);
    }

    // A picture (a dish snapshot) as a SpriteRenderer under the UI container. Sprites are made at one unit per texture
    // width and cached per texture.
    public sealed class UiImage
    {
        private static readonly Dictionary<Texture2D, Sprite> Sprites = new Dictionary<Texture2D, Sprite>();

        public readonly GameObject Go;
        private readonly SpriteRenderer _renderer;
        private Texture2D _texture;

        public UiImage(Transform parent)
        {
            Go = NativeUi.Group("image", parent);
            _renderer = Go.AddComponent<SpriteRenderer>();
            // Above the panel backing it sits on (also nearer the UI camera, z -0.1).
            _renderer.sortingOrder = 5;
        }

        public void Place(float x, float y, float size, float z = -0.1f)
        {
            Go.transform.localPosition = new Vector3(x, y, z);
            Go.transform.localScale = new Vector3(size, size, 1f);
        }

        public void Set(Texture2D texture)
        {
            if (texture == _texture)
            {
                return;
            }
            _texture = texture;
            _renderer.sprite = texture != null ? SpriteFor(texture) : null;
            _renderer.enabled = texture != null;
        }

        public void Show(bool on) => NativeUi.Show(Go, on);

        private static Sprite SpriteFor(Texture2D tex)
        {
            if (!Sprites.TryGetValue(tex, out Sprite sprite) || sprite == null)
            {
                if (Sprites.Count > 128)
                {
                    Sprites.Clear();
                }
                sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), Mathf.Max(tex.width, tex.height));
                Sprites[tex] = sprite;
            }
            return sprite;
        }
    }

    // The life cycle every native HUD piece shares: built under vanilla's UI container on first use, torn down (and
    // the owner falls back to IMGUI) when the kit is incomplete; retried every few seconds when the container isn't
    // there yet or building threw. The container belongs to the scene, so a scene change destroys the root with it and
    // the next Ensure rebuilds.
    public sealed class NativeRoot
    {
        private const float RetrySeconds = 5f;

        private readonly string _name;
        private readonly string _logPrefix;
        private float _retryAt;
        private bool _warned;

        public NativeRoot(string name, string logPrefix)
        {
            _name = name;
            _logPrefix = logPrefix;
        }

        public GameObject Root { get; private set; }
        public Camera Camera { get; private set; }
        public NativeUi.Kit Kit { get; private set; }

        // The kit is incomplete in this game version: IMGUI for the session.
        public bool KitMissing { get; private set; }
        public string Missing { get; private set; } = "";

        // "native", "fallback" or "none" (not built yet).
        public string Look => Root != null ? "native" : KitMissing || _warned ? "fallback" : "none";

        // True when Root exists (built now if needed). False: draw the IMGUI fallback.
        public bool Ensure()
        {
            if (Root != null)
            {
                return true;
            }
            if (KitMissing || Time.unscaledTime < _retryAt)
            {
                return false;
            }
            if (!NativeUi.TryRoot(out Transform container, out Camera camera))
            {
                Fail("vanilla's UI container was not found yet");
                return false;
            }
            if (!NativeUi.TryKit(out NativeUi.Kit kit, out string missing))
            {
                KitMissing = true;
                Missing = missing;
                Debug.LogWarning($"{_logPrefix} {_name}: vanilla UI pieces missing ({missing}); drawn with the plain look instead");
                return false;
            }
            Kit = kit;
            Camera = camera;
            Root = NativeUi.Group(_name, container);
            Debug.Log($"{_logPrefix} {_name}: built from vanilla's UI prefabs");
            return true;
        }

        // Something threw while building or updating: drop the root, use IMGUI, retry later.
        public void Fail(string why)
        {
            _retryAt = Time.unscaledTime + RetrySeconds;
            if (!_warned)
            {
                _warned = true;
                Debug.LogWarning($"{_logPrefix} {_name}: {why}; drawn with the plain look for now and retried");
            }
            Teardown();
        }

        public void Teardown()
        {
            if (Root != null)
            {
                UnityEngine.Object.Destroy(Root);
            }
            Root = null;
        }

        public void Show(bool on) => NativeUi.Show(Root, on);

        public float Width => HudLayout.Width(Camera);
    }
}
