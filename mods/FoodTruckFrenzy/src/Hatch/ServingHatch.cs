using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.References;
using KitchenLib.Utils;
using ModCommon;
using UnityEngine;

namespace FoodTruckFrenzy.Hatch
{
    // The serving hatch (user decision 2026-11-26): a thin delivery shelf on the outside of the truck's wall, on each
    // truck's WindowTile, the ring tile outside the vanilla hatch wall piece. The inside tile at the window is plain kitchen
    // floor: a player standing there reaches the shelf through the window (vanilla's Hatch feature does not make the
    // two tiles reachable for KC TileManager.CanReach; HatchReach opens that one pair); a player on the ring beside it can serve too. The window customer stands in the
    // shelf's own tile, right at it (WriteHatchSeats). To vanilla it is a one-place table:
    //  - CApplianceTable, individual, every side blocked: AssembleTableSets gives it a table set of its own (and never
    //    joins it to a neighbour), CreateChairs puts no chair next to it, FindTablePlaces finds no place. FTF writes the
    //    one place itself (WriteHatchSeats), outside the truck on the window tile.
    //  - CItemHolder: players put the dish on it like on any counter. UpdateTableDirtyStatus indexes CItemHolder on every
    //    table part, so a table without one would throw.
    //  - CImmovable: PickUpAppliance / PickUpAndDropAppliance refuse it (no moving, selling or crane), and
    //    MarkOutsideAppliancesForDestruction skips it. CFixedRotation: RotateAppliances refuses it.
    //  - CNoTableConsumables (milestone F): KM CreateAttachedEffects, its only reader, attaches no effect of an item put on
    //    the hatch (candles, napkins: CEffectCreator.AffectTables) to the hatch's table set, so nothing placed on a hatch
    //    changes its window customer's patience.
    // Not in the shop (IsPurchasable false, PreventSale). Created per truck by CreateServingHatches.
    public class ServingHatch : CustomAppliance
    {
        public override string UniqueNameID => "FtfServingHatch";

        public override List<(Locale, ApplianceInfo)> InfoList => new List<(Locale, ApplianceInfo)>
        {
            (Locale.English, LocalisationBuilder.NewBuilder<ApplianceInfo>()
                .SetName("Serving Hatch")
                .SetDescription("Put the order here for the customer at the window")
                .SetSections(new List<Appliance.Section>
                {
                    new Appliance.Section
                    {
                        Title = "To Go",
                        Description = "The customer at the window takes their food from here and leaves at once",
                    },
                })
                .SetTags(new List<string>())),
        };

        public override List<IApplianceProperty> Properties => new List<IApplianceProperty>
        {
            new CItemHolder(),
            new CApplianceTable
            {
                IsIndividualTable = true,
                PreventSittingUp = true,
                PreventSittingDown = true,
                PreventSittingLeft = true,
                PreventSittingRight = true,
            },
            new CImmovable(),
            new CFixedRotation(),
            new CNoTableConsumables(),
        };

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

        private const float FallbackTop = 0.9f;
        private const float TrimHeight = 0.05f;
        // The shelf: against the truck's wall at the inside edge of its (outside) tile. The prefab's +z points away from
        // the truck (CreateServingHatches turns it to the truck's Forward), so the wall is at local z -0.5.
        public const float ShelfInset = 0.3f;
        private const float ShelfDepth = 0.34f;
        private const float ShelfWidth = 0.92f;
        private const float BoardThickness = 0.05f;

        // A vanilla countertop clone (it brings the appliance view, the hold point and the components vanilla expects),
        // its own meshes switched off, its collider and navmesh obstacle removed (the window customer stands in this tile,
        // right at the shelf), drawn instead as a thin delivery shelf on the outside of the truck's wall: a board in the
        // countertop's material at the countertop's height, a red edge (so players tell it from a counter) and two dark
        // brackets. The hold point moves onto the board.
        private static GameObject BuildPrefab(GameData gameData)
        {
            GameObject prefab = ModUtil.ClonePrefab(gameData, ApplianceReferences.Countertop, "FTF Serving Shelf");
            float top = TopHeight(prefab);
            Material wood = null;
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                wood = wood != null ? wood : r.sharedMaterial;
                r.enabled = false;
            }
            int removed = 0;
            foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
                removed++;
            }
            foreach (UnityEngine.AI.NavMeshObstacle o in prefab.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true))
            {
                Object.DestroyImmediate(o);
                removed++;
            }
            Material red = ModUtil.FindMaterial("Plastic - Red", "Plastic - Orange", "Plastic - Yellow");
            Material dark = ModUtil.FindMaterial("Plastic - Dark Grey", "Plastic - Black", "Metal - Black");
            float z = -ShelfInset;
            ModUtil.Box(prefab.transform, "Shelf Board", new Vector3(0f, top - (BoardThickness / 2f), z), new Vector3(ShelfWidth, BoardThickness, ShelfDepth), wood);
            ModUtil.Box(prefab.transform, "Shelf Edge", new Vector3(0f, top - (TrimHeight / 2f), z + (ShelfDepth / 2f) + 0.01f), new Vector3(ShelfWidth + 0.02f, TrimHeight, 0.02f), red);
            foreach (float x in new[] { -0.35f, 0.35f })
            {
                ModUtil.Box(prefab.transform, "Shelf Bracket", new Vector3(x, top - 0.2f, -0.5f + 0.11f), new Vector3(0.04f, 0.3f, 0.18f), dark);
            }
            HoldPointContainer holder = prefab.GetComponentInChildren<HoldPointContainer>(true);
            if (holder != null && holder.HoldPoint != null)
            {
                holder.HoldPoint.position = prefab.transform.TransformPoint(new Vector3(0f, top, z));
            }
            Debug.Log($"[FTF] Serving hatch prefab built (a shelf) from the vanilla countertop: top at {top:0.000}, {removed} colliders/obstacles removed,"
                + $" hold point {(holder != null && holder.HoldPoint != null ? "moved onto the shelf" : "missing")}, wood {(wood != null ? wood.name : "missing")}");
            return prefab;
        }

        // Highest point of the prefab's visible meshes in its root's local space, from the mesh bounds (prefab renderers
        // aren't in a scene, so Renderer.bounds isn't reliable). Same measurement as AP2's grease trap.
        private static float TopHeight(GameObject prefab)
        {
            float top = float.NegativeInfinity;
            foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(false))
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
                    top = Mathf.Max(top, prefab.transform.InverseTransformPoint(r.transform.TransformPoint(corner)).y);
                }
            }
            return float.IsInfinity(top) || top <= 0.1f ? FallbackTop : top;
        }
    }
}
