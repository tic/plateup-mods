using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.References;
using KitchenLib.Utils;
using UnityEngine;

namespace AutomationPhase2.PlateReturn
{
    public class PlateReturnAppliance : CustomAppliance
    {
        // Height of the Workstation's chopping board surface (its HoldPoint).
        private const float BoardTop = 0.544f;

        // Slot layout copied from the vanilla "Table Dirt Attachment" so plates pile up the same way they do on tables.
        private static readonly (Vector3 Position, Quaternion Rotation)[] SlotLayout =
        {
            (new Vector3(0f, 0f, 0f), Quaternion.identity),
            (new Vector3(0.120f, 0.052f, 0.008f), new Quaternion(0f, 0f, 0.06f, 1f)),
            (new Vector3(-0.102f, 0.071f, -0.062f), new Quaternion(-0.05f, 0.07f, 0.08f, 0.99f)),
            (new Vector3(-0.007f, 0.147f, 0.061f), new Quaternion(-0.04f, 0.08f, -0.05f, 1f)),
        };

        public override string UniqueNameID => "PlateReturn";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Plate Return")
                .SetDescription("Customers return their dirty plates")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section
                    {
                        Title = "Self-Bussing",
                        Description = $"Leaving customers bring their plates here. Holds {PlateReturnRules.Capacity}",
                    },
                })
                .SetTags(new List<string>())),
        };

        // Same layout as a table's plate pile: the top item sits in CItemHolder (the only slot grabbers and conveyors
        // interact with) and the rest in a stack CItemStorage. UpdateForcedStackStorage moves a stored item up into
        // the holder whenever it empties.
        public override List<IApplianceProperty> Properties => new List<IApplianceProperty>
        {
            new CPlateReturn(),
            new CItemHolder(),
            new CItemStorage
            {
                Capacity = PlateReturnRules.Capacity - 1,
                IsStack = true,
                PreventManualCycling = true,
            },
        };

        // Vanilla "Dish Rack" (Dirty Plate Stack). Not in KitchenLib's ApplianceReferences.
        public const int DishRackId = 434150763;

        // Never in the shop: the Research Desk turns a Dish Rack blueprint into it (and back). See
        // AttachDependentProperties.
        public override bool IsPurchasable => false;
        public override bool IsPurchasableAsUpgrade => false;
        public override PriceTier PriceTier => PriceTier.VeryExpensive;
        public override RarityTier RarityTier => RarityTier.Common;
        public override ShoppingTags ShoppingTags => ShoppingTags.Basic | ShoppingTags.FrontOfHouse;

        public override void AttachDependentProperties(GameData gameData, GameDataObject gameDataObject)
        {
            if (Prefab == null)
            {
                Prefab = BuildPrefab(gameData);
            }
            base.AttachDependentProperties(gameData, gameDataObject);
            // Appliance.Upgrades is the research chain (ImproveBlueprintAfterDuration picks a random entry). Linking
            // both ways (after the base call, which may set this object's Upgrades) means researching never strands a blueprint on the Plate Return.
            if (gameDataObject is Appliance self && gameData.TryGet(DishRackId, out Appliance dishRack))
            {
                if (!dishRack.Upgrades.Contains(self))
                {
                    dishRack.Upgrades.Add(self);
                }
                if (!self.Upgrades.Contains(dishRack))
                {
                    self.Upgrades.Add(dishRack);
                }
            }
        }

        private static GameObject BuildPrefab(GameData gameData)
        {
            // Inactive, persistent parent so the cloned prefab never appears in a scene on its own.
            GameObject container = new GameObject("PlateReturn Prefabs");
            container.SetActive(false);
            Object.DontDestroyOnLoad(container);

            Appliance workstation = gameData.Get<Appliance>(ApplianceReferences.Workstation);
            GameObject prefab = Object.Instantiate(workstation.Prefab, container.transform);
            prefab.name = "Plate Return";

            GameObject knife = prefab.GetChild("Knife");
            if (knife != null)
            {
                Object.DestroyImmediate(knife);
            }

            Material red = FindMaterial("Plastic - Red");
            Renderer board = prefab.GetChild("ChoppingBoard")?.GetComponent<Renderer>();
            if (board != null && red != null)
            {
                board.sharedMaterials = Enumerable.Repeat(red, board.sharedMaterials.Length).ToArray();
            }

            GameObject stack = new GameObject("Plate Stack");
            stack.transform.SetParent(prefab.transform, false);
            stack.transform.localPosition = new Vector3(0f, BoardTop, 0f);

            List<GameObject> slots = new List<GameObject>();
            for (int i = 0; i < SlotLayout.Length; i++)
            {
                GameObject slot = new GameObject($"Storage {i + 1}");
                slot.transform.SetParent(stack.transform, false);
                slot.transform.localPosition = SlotLayout[i].Position;
                slot.transform.localRotation = Quaternion.Normalize(SlotLayout[i].Rotation);
                slot.SetActive(false);
                slots.Add(slot);
            }

            // ItemVariableStorageView renders each stored item's real prefab in a slot, which keeps leftover plates
            // visually distinct from plain dirty plates. Its configuration fields are private [SerializeField]s.
            // MoveHeldItemPosition puts the held (top) item in the next free slot, on top of the pile, as tables do.
            ItemVariableStorageView view = stack.AddComponent<ItemVariableStorageView>();
            SetPrivateField(view, "Storage", slots);
            SetPrivateField(view, "GenericStorage", new List<GameObject>());
            SetPrivateField(view, "MoveHeldItemPosition", true);
            view.HeldItemPosition = prefab.GetComponent<HoldPointContainer>()?.HoldPoint ?? prefab.GetChild("HoldPoint")?.transform;

            return prefab;
        }

        private static Material FindMaterial(string name)
        {
            return Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m.name == name);
        }

        private static void SetPrivateField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            field?.SetValue(target, value);
        }
    }
}
