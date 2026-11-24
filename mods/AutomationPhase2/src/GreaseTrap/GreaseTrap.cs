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

namespace AutomationPhase2.GreaseTrap
{
    public struct CGreaseTrap : IApplianceProperty, IAttachableProperty, IComponentData, IModComponent
    {
    }

    // On an appliance whose spills a grease trap is holding back. The appliance's own CCausesSpills is parked here and
    // put back when no trap is next to it any more.
    public struct CGreaseTrapped : IComponentData, IModComponent
    {
        public CCausesSpills Original;
    }

    public class GreaseTrapAppliance : CustomAppliance
    {
        public override string UniqueNameID => "GreaseTrap";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Grease Trap")
                .SetDescription("Place it next to appliances")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section { Title = "Trapped", Description = "Appliances next to it make no mess" },
                })
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new CGreaseTrap() };

        public override bool IsPurchasable => true;
        public override PriceTier PriceTier => PriceTier.Cheap;
        public override RarityTier RarityTier => RarityTier.Common;
        public override ShoppingTags ShoppingTags => ShoppingTags.Technology;

        public override void AttachDependentProperties(GameData gameData, GameDataObject gameDataObject)
        {
            if (Prefab == null)
            {
                Prefab = BuildPrefab(gameData);
            }
            base.AttachDependentProperties(gameData, gameDataObject);
        }

        private static GameObject BuildPrefab(GameData gameData)
        {
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.FloorProtector, "Grease Trap");
            // The floor protector's own mat would poke out under the vat.
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }

            Material metal = ModUtil.FindMaterial("Metal- Shiny", "Metal - Shiny", "Metal", "Plastic - White");
            Material dark = ModUtil.FindMaterial("Metal Dark", "Metal - Dark", "Plastic - Black") ?? metal;
            Material grease = MessMaterial(gameData)
                ?? ModUtil.FindMaterial("Plastic - Yellow", "Plastic - Orange", "Plastic - Red");

            // Counter-sized open vat: metal walls round a hollow, about half full of grease.
            // Sized so the top of the rim lands exactly on the vanilla counter top.
            const float w = 0.9f;   // outer width/depth
            const float t = 0.06f;  // wall thickness
            const float rim = 0.05f;
            float top = CounterTopHeight(gameData);
            float h = top - rim / 2;        // wall height; the rim is centred on the wall top
            float baseH = top * 0.1f;       // base slab thickness
            Transform root = prefab.transform;
            ModUtil.Box(root, "Base", new Vector3(0f, baseH / 2, 0f), new Vector3(w, baseH, w), dark);
            ModUtil.Box(root, "Wall Front", new Vector3(0f, h / 2, (w - t) / 2), new Vector3(w, h, t), metal);
            ModUtil.Box(root, "Wall Back", new Vector3(0f, h / 2, -(w - t) / 2), new Vector3(w, h, t), metal);
            ModUtil.Box(root, "Wall Left", new Vector3(-(w - t) / 2, h / 2, 0f), new Vector3(t, h, w - 2 * t), metal);
            ModUtil.Box(root, "Wall Right", new Vector3((w - t) / 2, h / 2, 0f), new Vector3(t, h, w - 2 * t), metal);
            // Rolled rim, slightly proud of the walls.
            ModUtil.Box(root, "Rim Front", new Vector3(0f, h, (w - t) / 2), new Vector3(w + 0.02f, rim, t + 0.02f), dark);
            ModUtil.Box(root, "Rim Back", new Vector3(0f, h, -(w - t) / 2), new Vector3(w + 0.02f, rim, t + 0.02f), dark);
            ModUtil.Box(root, "Rim Left", new Vector3(-(w - t) / 2, h, 0f), new Vector3(t + 0.02f, rim, w), dark);
            ModUtil.Box(root, "Rim Right", new Vector3((w - t) / 2, h, 0f), new Vector3(t + 0.02f, rim, w), dark);
            // Grease fill, top surface at about half the wall height.
            ModUtil.Box(root, "Grease", new Vector3(0f, (baseH + h * 0.5f) / 2, 0f),
                new Vector3(w - 2 * t, h * 0.5f - baseH, w - 2 * t), grease);

            AddCounterCollider(gameData, prefab);
            return prefab;
        }

        // Vanilla mess (spill) material, taken from the kitchen mess appliance's own renderer.
        private static Material MessMaterial(GameData gameData)
        {
            GameObject mess = gameData.Get<Appliance>(ApplianceReferences.MessKitchen1)?.Prefab;
            return mess == null ? null : mess.GetComponentsInChildren<Renderer>(true)
                .Select(r => r.sharedMaterial).FirstOrDefault(m => m != null);
        }

        // Highest point of the vanilla countertop's visible meshes, in the counter root's local space. Measured from
        // the mesh bounds (prefab renderers aren't in a scene, so Renderer.bounds isn't reliable).
        private static float CounterTopHeight(GameData gameData)
        {
            GameObject counter = gameData.Get<Appliance>(ApplianceReferences.Countertop)?.Prefab;
            if (counter == null)
            {
                return FallbackHeight;
            }
            float top = float.NegativeInfinity;
            foreach (MeshRenderer r in counter.GetComponentsInChildren<MeshRenderer>(false))
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (!r.enabled || mf == null || mf.sharedMesh == null)
                {
                    continue;
                }
                Bounds b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    float y = counter.transform.InverseTransformPoint(r.transform.TransformPoint(corner)).y;
                    top = Mathf.Max(top, y);
                }
            }
            return float.IsInfinity(top) || top <= 0.1f ? FallbackHeight : top;
        }

        // Copies the vanilla countertop's solid collider (same layer, centre and size) so players bump into the trap
        // exactly as they do a counter. The floor protector it is cloned from is walk-over and has none.
        private static void AddCounterCollider(GameData gameData, GameObject prefab)
        {
            GameObject counter = gameData.Get<Appliance>(ApplianceReferences.Countertop)?.Prefab;
            BoxCollider source = counter == null ? null : counter.GetComponentsInChildren<BoxCollider>(true)
                .FirstOrDefault(c => !c.isTrigger);

            GameObject holder = new GameObject("Collider");
            holder.transform.SetParent(prefab.transform, false);
            BoxCollider box = holder.AddComponent<BoxCollider>();
            if (source != null)
            {
                holder.layer = source.gameObject.layer;
                holder.transform.localPosition = counter.transform.InverseTransformPoint(source.transform.position);
                holder.transform.localRotation = Quaternion.Inverse(counter.transform.rotation) * source.transform.rotation;
                holder.transform.localScale = source.transform.lossyScale;
                box.center = source.center;
                box.size = source.size;
            }
            else
            {
                box.center = new Vector3(0f, FallbackHeight / 2, 0f);
                box.size = new Vector3(1f, FallbackHeight, 1f);
            }
        }

        private const float FallbackHeight = 0.8f;
    }

    // Takes CCausesSpills off every appliance next to a grease trap (so CreateNewSpills skips it) and puts it back once
    // no trap is next to that appliance.
    [UpdateBefore(typeof(CreateNewSpills))]
    public class ApplyGreaseTraps : GameSystemBase, IModSystem
    {
        private EntityQuery Traps;
        private EntityQuery Trapped;
        private readonly HashSet<Entity> _covering = new HashSet<Entity>();

        protected override void Initialise()
        {
            base.Initialise();
            Traps = GetEntityQuery(ComponentType.ReadOnly<CGreaseTrap>(), ComponentType.ReadOnly<CPosition>());
            Trapped = GetEntityQuery(ComponentType.ReadOnly<CGreaseTrapped>());
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.GreaseTrap))
            {
                return;
            }

            _covering.Clear();
            using (NativeArray<Entity> traps = Traps.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity trap in traps)
                {
                    if (!ModUtil.IsPlaced(EntityManager, trap))
                    {
                        continue;
                    }
                    foreach (Entity target in Coverage.Neighbours(TileManager, EntityManager.GetComponentData<CPosition>(trap)))
                    {
                        if (ModUtil.IsPlaced(EntityManager, target))
                        {
                            _covering.Add(target);
                        }
                    }
                }
            }

            foreach (Entity target in _covering)
            {
                if (Require(target, out CCausesSpills spills) && !Has<CGreaseTrapped>(target))
                {
                    EntityManager.AddComponentData(target, new CGreaseTrapped { Original = spills });
                    EntityManager.RemoveComponent<CCausesSpills>(target);
                }
            }

            using NativeArray<Entity> trapped = Trapped.ToEntityArray(Allocator.Temp);
            foreach (Entity e in trapped)
            {
                if (_covering.Contains(e))
                {
                    continue;
                }
                CCausesSpills original = EntityManager.GetComponentData<CGreaseTrapped>(e).Original;
                EntityManager.RemoveComponent<CGreaseTrapped>(e);
                if (!Has<CCausesSpills>(e))
                {
                    EntityManager.AddComponentData(e, original);
                }
            }
        }
    }
}
