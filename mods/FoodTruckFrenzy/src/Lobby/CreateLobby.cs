using System.Collections.Generic;
using FoodTruckFrenzy.Match;
using FoodTruckFrenzy.Recipes;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // Builds the lobby in the HQ parking lot once per HQ load (host), at LobbyLayout's places:
    //  - four parked trucks, each one entity that is also its start zone (vanilla CGroupSelector + GroupSelector view, see
    //    CFtfParkedTruck), with the default stripe colours red, blue, yellow, green (FtfTrucks.DefaultHue);
    //  - a recipe pedestal and a paint station per truck;
    //  - the recipe table: one vanilla dish pedestal per recipe in the pool, each holding its card, made exactly as FM
    //    CreateDishOptions.CreateFoodSource makes the HQ's dish options (CCreateItem DishPaper, CHeldBy, CHome, CDishChoice),
    //    plus RebuildKitchen.CNonKitchen as the harness's dish papers have (RebuildKitchen.KitchenItems leaves such items
    //    alone), and CFtfRecipeCard. No CDishSource on the pedestals: FM BeginRestaurant picks random dishes from those;
    //  - two vanilla Nameplate appliances as signs (settings and status), written by LobbyStartRule.
    // Everything is plain HQ state: the HQ is rebuilt on every load and never saved, so nothing is remembered.
    public class CreateLobby : FranchiseSystem, IModSystem
    {
        private EntityQuery _layouts;

        protected override void Initialise()
        {
            base.Initialise();
            _layouts = GetEntityQuery(typeof(SLayout), typeof(CLayoutRoomTile), typeof(CLayoutFeature));
            RequireSingletonForUpdate<SFtfParkingLot>();
        }

        protected override void OnUpdate()
        {
            if (Has<SFtfLobby>() || _layouts.IsEmpty)
            {
                return;
            }
            SFtfParkingLot lot = GetSingleton<SFtfParkingLot>();
            if (lot.Max.x <= lot.Min.x)
            {
                Set(new SFtfLobby { Disabled = true });
                Debug.LogWarning("[FTF] Lobby not built: there is no parking lot in this HQ");
                return;
            }
            using NativeArray<Entity> layouts = _layouts.ToEntityArray(Allocator.Temp);
            LayoutBlueprint bp = LayoutBlueprint.New;
            bp.FromEntity(EntityManager, layouts[0]);
            string why = "the lot could not be read back from the floor plan";
            LobbyLayout layout = null;
            if (!ParkingLotLayout.TryReadPlan(bp, out ParkingLotLayout.Plan plan, out _) || !LobbyLayout.TryCreate(bp, plan, out layout, out why))
            {
                Set(new SFtfLobby { Disabled = true });
                Debug.LogWarning($"[FTF] Lobby not built: {why}");
                return;
            }

            // Marked first (disabled until built), so a failure below is logged once instead of retried every frame.
            Set(new SFtfLobby { Disabled = true });
            var names = new List<string>();
            try
            {
                for (int k = 0; k < LobbyLayout.ParkedTrucks; k++)
                {
                    Entity truck = EntityManager.CreateEntity(typeof(CFtfParkedTruck), typeof(CGroupSelector), typeof(CSelectorActivated), typeof(CRequiresView));
                    EntityManager.SetComponentData(truck, new CFtfParkedTruck { Index = k, Hue = FtfTrucks.DefaultHue[k] });
                    EntityManager.SetComponentData(truck, new CGroupSelector { Bounds = layout.Zones[k] });
                    EntityManager.SetComponentData(truck, new CRequiresView { Type = ViewType.GroupSelector });

                    Entity pedestal = Create(AssetReference.DishPedestal, LobbyLayout.World(layout.Pedestals[k]), Vector3.forward);
                    EntityManager.AddComponentData(pedestal, new CItemHolder());
                    EntityManager.AddComponentData(pedestal, new CFtfTruckPedestal { Truck = k });
                    if (Mod.PaintStation != null)
                    {
                        Entity paint = Create(Mod.PaintStation.ID, LobbyLayout.World(layout.PaintStations[k]), Vector3.forward);
                        EntityManager.AddComponentData(paint, new CFtfPaintStation { Truck = k });
                    }
                }

                List<Dish> pool = RecipePool.Build();
                for (int i = 0; i < pool.Count; i++)
                {
                    if (i >= layout.TableSlots.Count)
                    {
                        Debug.LogWarning($"[FTF] Lobby: {pool.Count} recipes but only {layout.TableSlots.Count} table places; {pool.Count - i} left out");
                        break;
                    }
                    CreateCard(LobbyLayout.World(layout.TableSlots[i]), pool[i].ID);
                    names.Add(pool[i].Name);
                }

                Entity settings = Create(AssetReference.Nameplate, LobbyLayout.World(layout.SettingsSign), Vector3.forward);
                EntityManager.AddComponentData(settings, new CFtfLobbySign { Kind = LobbySign.Settings });
                Entity status = Create(AssetReference.Nameplate, LobbyLayout.World(layout.StatusSign), Vector3.forward);
                EntityManager.AddComponentData(status, new CFtfLobbySign { Kind = LobbySign.Status });
            }
            catch (System.Exception e)
            {
                // Stays disabled: one warning, not a rebuild every frame.
                Debug.LogWarning($"[FTF] Lobby not built: {e}");
                return;
            }

            Set(new SFtfLobby());
            Debug.Log($"[FTF] Lobby built: {LobbyLayout.ParkedTrucks} parked trucks, {names.Count} recipe cards ({string.Join(", ", names)}),"
                + $" zones at z {Describe(layout)}, signs at ({layout.SettingsSign.x},{layout.SettingsSign.y}) and ({layout.StatusSign.x},{layout.StatusSign.y})");
        }

        // A table pedestal holding the dish's card, linked both ways like FM CreateDishOptions.CreateFoodSource.
        private void CreateCard(Vector3 at, int dish)
        {
            Entity slot = Create(AssetReference.DishPedestal, at, Vector3.forward);
            EntityManager.AddComponentData(slot, new CFtfRecipeSlot { Dish = dish });
            Entity card = EntityManager.CreateEntity(typeof(CCreateItem), typeof(CHeldBy), typeof(CHome), typeof(RebuildKitchen.CNonKitchen), typeof(CFtfRecipeCard));
            EntityManager.SetComponentData(card, new CCreateItem { ID = AssetReference.DishPaper });
            EntityManager.SetComponentData(card, new CHeldBy { Holder = slot });
            EntityManager.SetComponentData(card, (CHome)slot);
            EntityManager.AddComponentData(card, new CDishChoice { Dish = dish });
            EntityManager.AddComponentData(slot, new CItemHolder { HeldItem = card });
        }

        private static string Describe(LobbyLayout layout)
        {
            var parts = new List<string>();
            foreach (Bounds b in layout.Zones)
            {
                parts.Add($"{b.min.z + 0.5f:0}..{b.max.z - 0.5f:0} (x {b.min.x + 0.5f:0}..{b.max.x - 0.5f:0})");
            }
            return string.Join(", ", parts);
        }
    }
}
