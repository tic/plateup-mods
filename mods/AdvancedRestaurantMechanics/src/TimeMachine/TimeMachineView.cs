using System;
using System.Reflection;
using Kitchen;
using KitchenData;
using KitchenLib.References;
using KitchenMods;
using MessagePack;
using ModCommon;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AdvancedRestaurantMechanics.TimeMachine
{
    // Builds the Time Machine model: a wooden desk with a small microwave on it and a flux capacitor on the microwave.
    // The base is a cloned Countertop (for the vanilla appliance view setup) with its own meshes hidden. The prefab's
    // front is +Z.
    public static class TimeMachineModel
    {
        public static GameObject Build(GameData gameData)
        {
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.Countertop, "Time Machine");
            foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = false;
            }

            Material wood = Mat("Wood - Default", "Wood");
            Material darkWood = Mat("Wood - Dark", "Wood - Default", "Wood");
            Material white = Mat("Plastic - White");
            Material grey = Mat("Plastic - Dark Grey", "Metal - Dark", "Metal Dark");
            Material black = Mat("Plastic - Black", "Metal - Black", "Metal Black");
            Material metal = Mat("Metal - Shiny", "Metal- Shiny", "Metal");
            Material glow = Mat("Plastic - Yellow", "Plastic - Orange");
            Material red = Mat("Plastic - Red");

            Transform root = new GameObject("Time Machine Model").transform;
            root.SetParent(prefab.transform, false);

            // Desk: top, four legs and a drawer unit, like the vanilla office desks.
            ModUtil.Box(root, "Desk Top", new Vector3(0f, 0.5f, 0f), new Vector3(0.96f, 0.06f, 0.8f), wood);
            foreach (float x in new[] { -0.42f, 0.42f })
            {
                foreach (float z in new[] { -0.33f, 0.33f })
                {
                    ModUtil.Box(root, "Desk Leg", new Vector3(x, 0.235f, z), new Vector3(0.07f, 0.47f, 0.07f), darkWood);
                }
            }
            ModUtil.Box(root, "Drawers", new Vector3(0.27f, 0.34f, 0f), new Vector3(0.32f, 0.26f, 0.7f), wood);
            ModUtil.Box(root, "Drawer Handle", new Vector3(0.27f, 0.36f, 0.355f), new Vector3(0.12f, 0.025f, 0.02f), metal);

            // Microwave: body, dark cavity, hinged door (left hinge), control panel.
            const float bodyY = 0.69f;
            const float front = 0.17f;
            ModUtil.Box(root, "Microwave Body", new Vector3(0f, bodyY, -0.03f), new Vector3(0.58f, 0.32f, 0.4f), white);
            ModUtil.Box(root, "Microwave Cavity", new Vector3(-0.07f, bodyY, front + 0.002f), new Vector3(0.38f, 0.24f, 0.005f), black);
            ModUtil.Box(root, "Control Panel", new Vector3(0.21f, bodyY, front + 0.004f), new Vector3(0.13f, 0.28f, 0.01f), grey);
            ModUtil.Box(root, "Start Button", new Vector3(0.21f, bodyY - 0.09f, front + 0.012f), new Vector3(0.06f, 0.04f, 0.01f), red);

            Transform hinge = new GameObject("Door Hinge").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(-0.27f, bodyY, front + 0.012f);
            ModUtil.Box(hinge, "Door", new Vector3(0.205f, 0f, 0f), new Vector3(0.41f, 0.28f, 0.02f), grey);
            GameObject window = ModUtil.Box(hinge, "Door Window", new Vector3(0.19f, 0f, 0.011f), new Vector3(0.3f, 0.19f, 0.005f), black);

            // Interior glow while running: a coloured panel over the dark cavity face (renderer on only while running),
            // the door window tinted the same colour, plus a point light, both pulsed by
            // the view between purple and green. Hidden while idle.
            GameObject glowWall = ModUtil.Box(root, "Cavity Glow", new Vector3(-0.07f, bodyY, front + 0.004f), new Vector3(0.36f, 0.22f, 0.003f), white);
            glowWall.GetComponent<Renderer>().enabled = false;
            GameObject lightGo = new GameObject("Cavity Light");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.localPosition = new Vector3(-0.07f, bodyY, front + 0.05f);
            Light cavityLight = lightGo.AddComponent<Light>();
            cavityLight.type = LightType.Point;
            cavityLight.range = 0.6f;
            cavityLight.intensity = 0f;
            cavityLight.enabled = false;
            ModUtil.Box(hinge, "Door Handle", new Vector3(0.38f, 0f, 0.025f), new Vector3(0.025f, 0.18f, 0.025f), metal);

            // Flux capacitor: a grey box with three glowing tubes in a Y and a glowing core.
            const float capY = bodyY + 0.16f;
            ModUtil.Box(root, "Flux Box", new Vector3(0f, capY + 0.035f, -0.03f), new Vector3(0.3f, 0.07f, 0.26f), metal);
            Transform flux = new GameObject("Flux").transform;
            flux.SetParent(root, false);
            flux.localPosition = new Vector3(0f, capY + 0.08f, -0.03f);
            for (int i = 0; i < 3; i++)
            {
                Transform arm = new GameObject("Flux Arm").transform;
                arm.SetParent(flux, false);
                arm.localRotation = Quaternion.Euler(0f, 180f + i * 120f, 0f);
                ModUtil.Box(arm, "Flux Tube", new Vector3(0f, 0f, 0.055f), new Vector3(0.03f, 0.025f, 0.1f), glow);
            }
            ModUtil.Box(flux, "Flux Core", Vector3.zero, new Vector3(0.05f, 0.04f, 0.05f), glow);

            // Price placard: a large white plate with a black frame hanging from the desk's front edge, covering most
            // of the front below the desk top. The pivot is the top front edge of the desk; local -Y runs down the
            // plate. It is tilted 20 degrees so its bottom swings forward and its face points up toward the camera.
            Transform placard = new GameObject("Price Placard").transform;
            placard.SetParent(root, false);
            placard.localPosition = new Vector3(0f, 0.475f, 0.41f);
            placard.localRotation = Quaternion.Euler(-20f, 0f, 0f);
            const float plateY = -0.11f;
            ModUtil.Box(placard, "Placard Frame", new Vector3(0f, plateY, 0.006f), new Vector3(0.9f, 0.22f, 0.012f), black);
            ModUtil.Box(placard, "Placard Board", new Vector3(0f, plateY, 0.01f), new Vector3(0.86f, 0.18f, 0.012f), white);

            // A failing label must never stop the appliance from loading.
            Component label = null;
            try
            {
                // TextMeshPro (world) sizes text at roughly fontSize / 10 world units per line, so 1.6 is ~0.16 high:
                // the full plate height. Auto-sizing shrinks it for long fees so it stays inside the 0.82 x 0.17 rect.
                label = TextLabel.Create(placard, new Vector3(0f, plateY, 0.0175f), new Vector2(0.82f, 0.17f), 1.6f, new Color(0.05f, 0.04f, 0.03f));
                TextLabel.Style(label, bold: true, minSize: 0.6f, maxSize: 1.6f);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ARM] Time Machine price placard disabled: {e.InnerException?.Message ?? e.Message}");
            }
            TimeMachineView view = prefab.AddComponent<TimeMachineView>();
            view.Hinge = hinge;
            view.Flux = flux;
            view.Label = label;
            view.GlowRenderers = new[] { glowWall.GetComponent<Renderer>(), window.GetComponent<Renderer>() };
            view.CavityLight = cavityLight;
            return prefab;
        }

        private static Material Mat(params string[] names)
        {
            return ModUtil.FindMaterial(names) ?? ModUtil.FindMaterial("Plastic - White");
        }
    }

    // World-space text. Uses TextMeshPro (what vanilla uses for appliance labels and works under URP) through
    // reflection, because the mod doesn't reference Unity.TextMeshPro.dll.
    public static class TextLabel
    {
        private static readonly Type TmpType = Type.GetType("TMPro.TextMeshPro, Unity.TextMeshPro");
        private static readonly Type FontType = Type.GetType("TMPro.TMP_FontAsset, Unity.TextMeshPro");
        private static readonly Type AlignType = Type.GetType("TMPro.TextAlignmentOptions, Unity.TextMeshPro");

        // Original small white label (kept for other callers, e.g. OrderDisplay).
        public static Component Create(Transform parent, Vector3 position)
        {
            return Create(parent, position, new Vector2(0.13f, 0.08f), 0.5f, Color.white);
        }

        public static Component Create(Transform parent, Vector3 position, Vector2 size, float fontSize, Color color)
        {
            if (TmpType == null)
            {
                Debug.LogWarning("[ARM] TextMeshPro not found; the Time Machine fee display is disabled");
                return null;
            }
            GameObject go = new GameObject("Price Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            // TextMeshPro reads toward +Z; turn it so it reads from the front.
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Component tmp = go.AddComponent(TmpType);
            if (go.transform is RectTransform rect)
            {
                rect.sizeDelta = size;
            }
            SetProperty(tmp, "fontSize", fontSize);
            SetProperty(tmp, "enableWordWrapping", false);
            SetProperty(tmp, "color", color);
            if (AlignType != null)
            {
                SetProperty(tmp, "alignment", Enum.Parse(AlignType, "Center"));
            }
            // The font is assigned later, in SetText: at game-data build time (when this prefab is made) TextMeshPro's
            // font assets aren't usable yet and setting one throws inside TextMeshPro.LoadFontAsset.
            return tmp;
        }

        // Optional extras: bold face and auto-sizing between minSize and maxSize to fill the label rect.
        public static void Style(Component label, bool bold, float minSize, float maxSize)
        {
            if (label == null)
            {
                return;
            }
            Type styles = Type.GetType("TMPro.FontStyles, Unity.TextMeshPro");
            if (bold && styles != null)
            {
                SetProperty(label, "fontStyle", Enum.Parse(styles, "Bold"));
            }
            SetProperty(label, "fontSizeMin", minSize);
            SetProperty(label, "fontSizeMax", maxSize);
            SetProperty(label, "enableAutoSizing", true);
        }

        public static void SetText(Component label, string text)
        {
            if (label == null)
            {
                return;
            }
            try
            {
                if (FontType != null && GetProperty(label, "font") == null)
                {
                    UnityEngine.Object[] fonts = Resources.FindObjectsOfTypeAll(FontType);
                    if (fonts.Length > 0)
                    {
                        SetProperty(label, "font", fonts[0]);
                    }
                }
                SetProperty(label, "text", text);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[ARM] Time Machine fee label failed: {e.InnerException?.Message ?? e.Message}");
            }
        }

        private static object GetProperty(object target, string name)
        {
            return target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(target);
        }

        private static void SetProperty(object target, string name, object value)
        {
            PropertyInfo property = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property != null && property.CanWrite)
            {
                property.SetValue(target, value);
            }
        }
    }

    // Host side. Sends every placed Time Machine whether its microwave is closed and the fee the next rewind costs.
    public class UpdateTimeMachineView : IncrementalViewSystemBase<TimeMachineViewData>, IModSystem
    {
        private EntityQuery Machines;

        protected override void Initialise()
        {
            base.Initialise();
            Machines = GetEntityQuery(ComponentType.ReadOnly<CTimeMachine>(), ComponentType.ReadOnly<CLinkedView>());
        }

        protected override void OnUpdate()
        {
            int fee = 0;
            if (ARMFeatures.TryGetLock(EntityManager, out SARMFeatures lockData) && FeatureSet.IsOn(lockData.Bits, ARMFeatures.TimeMachine))
            {
                fee = TimeMachineLedger.NextFee(lockData.RunId);
            }
            using NativeArray<Entity> machines = Machines.ToEntityArray(Allocator.Temp);
            foreach (Entity e in machines)
            {
                SendUpdate(EntityManager.GetComponentData<CLinkedView>(e).Identifier, new TimeMachineViewData
                {
                    Closed = EntityManager.GetComponentData<CTimeMachine>(e).Running,
                    Fee = fee,
                }, MessageType.SpecificViewUpdate);
            }
        }
    }

    [MessagePackObject(false)]
    public struct TimeMachineViewData : ISpecificViewData, IViewData, IViewResponseData, IViewData.ICheckForChanges<TimeMachineViewData>
    {
        [Key(0)]
        public bool Closed;

        // 0 when the feature is off for this run (the display is blank).
        [Key(1)]
        public int Fee;

        public IUpdatableObject GetRelevantSubview(IObjectView view)
        {
            return view.GetSubView<TimeMachineView>();
        }

        public bool IsChangedFrom(TimeMachineViewData check)
        {
            return Closed != check.Closed || Fee != check.Fee;
        }
    }

    // Client side. Swings the microwave door shut or open, spins the flux capacitor while running and shows the fee on the desk placard.
    public class TimeMachineView : UpdatableObjectView<TimeMachineViewData>
    {
        private const float OpenAngle = -110f;
        private const float DoorSpeed = 360f;

        public Transform Hinge;
        public Transform Flux;
        public Component Label;
        public Renderer[] GlowRenderers;
        public Light CavityLight;

        private static readonly Color Purple = new Color(0.65f, 0.15f, 1f);
        private static readonly Color Green = new Color(0.2f, 1f, 0.3f);
        private static readonly int[] ColourIds =
        {
            Shader.PropertyToID("_Color"), Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Color0"),
        };
        private MaterialPropertyBlock _block;
        private bool _glowOn = true;

        private bool _closed;
        private float _angle = OpenAngle;

        protected override void UpdateData(TimeMachineViewData data)
        {
            _closed = data.Closed;
            TextLabel.SetText(Label, data.Fee > 0 ? $"{data.Fee}<sprite name=\"coin\">" : "-");
        }

        private void Update()
        {
            float target = _closed ? 0f : OpenAngle;
            _angle = Mathf.MoveTowards(_angle, target, DoorSpeed * Time.deltaTime);
            if (Hinge != null)
            {
                Hinge.localRotation = Quaternion.Euler(0f, _angle, 0f);
            }
            UpdateGlow();
            if (Flux != null)
            {
                if (_closed)
                {
                    Flux.Rotate(0f, 360f * Time.deltaTime, 0f, Space.Self);
                    Flux.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(Time.time * 20f));
                }
                else
                {
                    Flux.localScale = Vector3.one;
                }
            }
        }

        // Purple/green pulse (~1.5 Hz blend) inside the microwave while running; dark and unlit while idle.
        private void UpdateGlow()
        {
            if (!_closed && !_glowOn)
            {
                return;
            }
            _glowOn = _closed;
            _block ??= new MaterialPropertyBlock();
            float t = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f * 1.5f);
            Color colour = Color.Lerp(Purple, Green, t);
            float brightness = 0.75f + 0.25f * Mathf.Sin(Time.time * Mathf.PI * 2f * 3f);
            if (GlowRenderers != null)
            {
                foreach (Renderer r in GlowRenderers)
                {
                    if (r == null)
                    {
                        continue;
                    }
                    if (r != GlowRenderers[1])
                    {
                        r.enabled = _closed;
                    }
                    if (_closed)
                    {
                        r.GetPropertyBlock(_block);
                        foreach (int id in ColourIds)
                        {
                            _block.SetColor(id, colour * brightness);
                        }
                        r.SetPropertyBlock(_block);
                    }
                    else
                    {
                        r.SetPropertyBlock(null);
                    }
                }
            }
            if (CavityLight != null)
            {
                CavityLight.enabled = _closed;
                CavityLight.color = colour;
                CavityLight.intensity = _closed ? 2.5f * brightness : 0f;
            }
        }
    }
}
