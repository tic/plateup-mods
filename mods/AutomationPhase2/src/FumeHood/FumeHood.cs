using System.Collections.Generic;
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

namespace AutomationPhase2.FumeHood
{
    public struct CFumeHood : IApplianceProperty, IAttachableProperty, IComponentData, IModComponent
    {
    }

    // On an appliance covered by a fume hood. AddedImmunity records whether the hood added CFireImmune, so it is only
    // taken away again if the appliance wasn't immune on its own.
    public struct CFumeHoodCovered : IComponentData, IModComponent
    {
        public bool AddedImmunity;
    }

    // Sits on the ceiling layer of a tile, so it shares the tile with the appliance it covers (and with a floor protector).
    public class FumeHoodAppliance : CustomAppliance
    {
        public override string UniqueNameID => "FumeHood";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Fume Hood")
                .SetDescription("Prevents fires")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section { Title = "Ventilated", Description = "Hangs over an appliance, which never catches fire" },
                })
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new CFumeHood() };

        public override OccupancyLayer Layer => OccupancyLayer.Ceiling;
        public override bool IsPurchasable => true;
        public override PriceTier PriceTier => PriceTier.Medium;
        public override int PurchaseCostOverride => 40;
        public override RarityTier RarityTier => RarityTier.Uncommon;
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
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.FloorProtector, "Fume Hood");
            Material metal = ModUtil.FindMaterial("Metal- Shiny", "Metal - Shiny", "Metal", "Plastic - White");
            ModUtil.Box(prefab.transform, "Canopy", new Vector3(0f, 1.75f, 0f), new Vector3(0.95f, 0.2f, 0.95f), metal);
            ModUtil.Box(prefab.transform, "Duct", new Vector3(0f, 2.1f, 0f), new Vector3(0.35f, 0.5f, 0.35f), metal);
            return prefab;
        }
    }

    // Keeps every appliance under a fume hood fire-free: adds CFireImmune (which SpreadFire and ConstantFires respect)
    // and puts out any fire another system started this frame, because several vanilla fire sources (BreakOnFailure,
    // CatchFireDuringProcess, customers setting fires) ignore CFireImmune.
    [UpdateBefore(typeof(CreateFireSubEntity))]
    public class ApplyFumeHoods : GameSystemBase, IModSystem
    {
        private EntityQuery Hoods;
        private EntityQuery Covered;
        private readonly HashSet<Entity> _covering = new HashSet<Entity>();

        protected override void Initialise()
        {
            base.Initialise();
            Hoods = GetEntityQuery(ComponentType.ReadOnly<CFumeHood>(), ComponentType.ReadOnly<CPosition>());
            Covered = GetEntityQuery(ComponentType.ReadOnly<CFumeHoodCovered>());
        }

        protected override void OnUpdate()
        {
            if (!AP2Features.IsOn(EntityManager, AP2Features.FumeHood))
            {
                return;
            }

            _covering.Clear();
            using (NativeArray<Entity> hoods = Hoods.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity hood in hoods)
                {
                    if (!ModUtil.IsPlaced(EntityManager, hood))
                    {
                        continue;
                    }
                    Entity target = Coverage.SameTile(TileManager, EntityManager.GetComponentData<CPosition>(hood));
                    if (target != hood && ModUtil.IsPlaced(EntityManager, target))
                    {
                        _covering.Add(target);
                    }
                }
            }

            foreach (Entity target in _covering)
            {
                if (!Has<CFumeHoodCovered>(target))
                {
                    bool add = !Has<CFireImmune>(target);
                    EntityManager.AddComponentData(target, new CFumeHoodCovered { AddedImmunity = add });
                    if (add)
                    {
                        EntityManager.AddComponent<CFireImmune>(target);
                    }
                }
                if (Has<CIsOnFire>(target))
                {
                    EntityManager.RemoveComponent<CIsOnFire>(target);
                }
            }

            using NativeArray<Entity> covered = Covered.ToEntityArray(Allocator.Temp);
            foreach (Entity e in covered)
            {
                if (_covering.Contains(e))
                {
                    continue;
                }
                if (EntityManager.GetComponentData<CFumeHoodCovered>(e).AddedImmunity && Has<CFireImmune>(e))
                {
                    EntityManager.RemoveComponent<CFireImmune>(e);
                }
                EntityManager.RemoveComponent<CFumeHoodCovered>(e);
            }
        }
    }
}
