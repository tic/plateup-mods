using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.References;
using KitchenLib.Utils;
using KitchenMods;
using ModCommon;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.GarbageDisposal
{
    public struct CGarbageDisposal : IApplianceProperty, IAttachableProperty, IComponentData, IModComponent
    {
    }

    // Holds up to DisposalRules.Capacity Food Scraps, in the Plate Return's layout: the top scrap in CItemHolder (what
    // players and grabbers take from) and the rest in a stack CItemStorage. CItemHolderOnlySpecificItem makes the vanilla
    // AcceptIntoHolder and PushItems take only Food Scraps into an empty disposal.
    public class GarbageDisposalAppliance : CustomAppliance
    {
        private const float BoardTop = 0.544f;

        public override string UniqueNameID => "GarbageDisposal";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Garbage Disposal")
                .SetDescription("Place it next to a sink")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section
                    {
                        Title = "Pre-wash",
                        Description = "Sinks next to it can wash leftover plates. The leftovers come out here as Food Scraps",
                    },
                    new Appliance.Section { Title = "Scrap Bin", Description = $"Holds {DisposalRules.Capacity} Food Scraps" },
                })
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty>
        {
            new CGarbageDisposal(),
            new CItemHolder(),
            new CItemStorage
            {
                Capacity = DisposalRules.Capacity - 1,
                IsStack = true,
                PreventManualCycling = true,
            },
            // Mod GDO IDs are assigned on registration, before GameData reads this list.
            new CItemHolderOnlySpecificItem { ItemID = Mod.FoodScrapsItem?.ID ?? 0 },
        };

        public override bool IsPurchasable => true;
        public override PriceTier PriceTier => PriceTier.Medium;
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
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.Workstation, "Garbage Disposal");
            GameObject knife = prefab.GetChild("Knife");
            if (knife != null)
            {
                Object.DestroyImmediate(knife);
            }

            Material dark = ModUtil.FindMaterial("Metal Black", "Metal - Black", "Plastic - Black", "Plastic - Dark Grey");
            Renderer board = prefab.GetChild("ChoppingBoard")?.GetComponent<Renderer>();
            if (board != null && dark != null)
            {
                board.sharedMaterials = Enumerable.Repeat(dark, board.sharedMaterials.Length).ToArray();
            }

            GameObject stack = new GameObject("Scrap Stack");
            stack.transform.SetParent(prefab.transform, false);
            stack.transform.localPosition = new Vector3(0f, BoardTop, 0f);

            List<GameObject> slots = new List<GameObject>();
            for (int i = 0; i < DisposalRules.Capacity; i++)
            {
                GameObject slot = new GameObject($"Storage {i + 1}");
                slot.transform.SetParent(stack.transform, false);
                slot.transform.localPosition = new Vector3(i % 2 == 0 ? -0.03f : 0.03f, 0.07f * i, 0f);
                slot.transform.localRotation = Quaternion.Euler(0f, 37f * i, 0f);
                slot.SetActive(false);
                slots.Add(slot);
            }

            ItemVariableStorageView view = stack.AddComponent<ItemVariableStorageView>();
            ModUtil.SetPrivateField(view, "Storage", slots);
            ModUtil.SetPrivateField(view, "GenericStorage", new List<GameObject>());
            ModUtil.SetPrivateField(view, "MoveHeldItemPosition", true);
            view.HeldItemPosition = prefab.GetComponent<HoldPointContainer>()?.HoldPoint ?? prefab.GetChild("HoldPoint")?.transform;
            return prefab;
        }
    }
}
