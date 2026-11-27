using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.References;
using KitchenLib.Utils;
using ModCommon;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // The paint station beside each parked truck in the HQ lobby: Act steps the truck's stripe colour forward, Grab back
    // (CycleTruckStripe). A vanilla countertop (its collider, view and highlight come with it) with a paint tin and four
    // colour swatches on top. Only placed by CreateLobby; not in the shop.
    public class PaintStation : CustomAppliance
    {
        public override string UniqueNameID => "FtfPaintStation";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Truck Paint")
                .SetDescription("Interact to change this truck's stripe colour; grab to go back")
                .SetSections(new List<Appliance.Section>())
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty> { new CImmovable(), new CFixedRotation() };

        public override bool IsPurchasable => false;
        public override bool PreventSale => true;
        public override PriceTier PriceTier => PriceTier.Free;
        public override RarityTier RarityTier => RarityTier.Common;
        public override ShoppingTags ShoppingTags => ShoppingTags.None;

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
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.Countertop, "FTF Paint Station");
            Material white = ModUtil.FindMaterial("Plastic - White", "Paint - White");
            Material metal = ModUtil.FindMaterial("Metal - Shiny", "Metal", "Plastic - Light Grey");
            const float top = 0.9f;
            Cylinder(prefab.transform, "Paint Tin", new Vector3(-0.15f, top + 0.14f, 0f), new Vector3(0.34f, 0.14f, 0.34f), metal);
            Cylinder(prefab.transform, "Paint", new Vector3(-0.15f, top + 0.285f, 0f), new Vector3(0.3f, 0.01f, 0.3f), white);
            string[][] swatches =
            {
                new[] { "Plastic - Red" },
                new[] { "Plastic - Blue", "Plastic - Dark Blue" },
                new[] { "Plastic - Yellow" },
                new[] { "Plastic - Green", "Plastic - Dark Green" },
            };
            for (int i = 0; i < swatches.Length; i++)
            {
                ModUtil.Box(prefab.transform, "Swatch " + i, new Vector3(0.22f, top + 0.02f, -0.3f + (0.2f * i)), new Vector3(0.16f, 0.03f, 0.16f),
                    ModUtil.FindMaterial(swatches[i]) ?? white);
            }
            Debug.Log($"[FTF] Paint station prefab built from the vanilla countertop (tin material {(metal != null ? metal.name : "missing")})");
            return prefab;
        }

        private static void Cylinder(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            if (material != null)
            {
                go.GetComponent<Renderer>().sharedMaterial = material;
            }
        }
    }
}
