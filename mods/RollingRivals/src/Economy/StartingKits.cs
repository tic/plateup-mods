using System.Collections.Generic;
using System.Linq;
using RollingRivals.Lot;
using RollingRivals.Match;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using KitchenLib.References;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Economy
{
    // One thing in a starting kit: an appliance, or an ingredient provider (Ingredient != 0: the appliance is the
    // ingredient's dedicated provider or vanilla's default provider, holding that ingredient).
    public struct KitItem
    {
        public int Appliance;
        public int Ingredient;
    }

    // Each truck's starting kit (roadmap "The truck and its space": the dish's vanilla starting items plus a counter, a
    // hob, a bin and a to-go box dispenser). Pure: built from GameData only, so the kit system, the fit check in
    // RecipePool and the inventory dump agree.
    //
    // The standard appliances stand in for what a vanilla map's own kitchen gives (the layout placements RR clears).
    // The dish's items mirror RM HandleNewDish for one dish against those four (coordinator decision 4: what they already
    // cover is not given twice):
    //  - for each of the dish's RequiredProcesses that no standard appliance registers (ProcessValidity other than
    //    DoesNotRegister): the process's BasicEnablingAppliance, EnablingApplianceCount times, once per appliance;
    //  - for each of its MinimumIngredients not blocked by its BlockProviders and not already provided by a standard
    //    appliance: the item's DedicatedProvider (once per provider), else vanilla's default provider holding the item,
    //    as RM HandleNewIngredients and OpenIngredientParcel make it;
    //  - weak variants under the HeatWeakStartingAppliances status, as vanilla (RR strips HQ heat, so normally never).
    public static class StartingKits
    {
        // The to-go box dispenser is the plate's dedicated provider, what vanilla GrantNecessaryAppliances posts.
        public static int DispenserId =>
            GameData.Main.TryGet(AssetReference.Plate, out Item plate) && plate.DedicatedProvider != null ? plate.DedicatedProvider.ID : ApplianceReferences.PlateStack;

        // v0.2: on every truck's apron from the start (TruckKits), though neither is sold in a match (ShopRules rule 6).
        public const int BlueprintCabinet = -571205127;
        public const int ResearchDesk = 1139247360;

        public static List<KitItem> Standard() => new List<KitItem>
        {
            new KitItem { Appliance = DispenserId },
            new KitItem { Appliance = AssetReference.Counter },
            new KitItem { Appliance = ApplianceReferences.Hob },
            new KitItem { Appliance = ApplianceReferences.Bin },
            // v0.2.1-A: a second counter, on kit tile 5 (the hatch row's wall end, clear of the hatch).
            new KitItem { Appliance = AssetReference.Counter },
        };

        public static List<KitItem> For(Dish dish, bool weak = false)
        {
            List<KitItem> kit = Standard();
            var covered = new HashSet<int>();
            var provided = new HashSet<int>();
            var given = new HashSet<int>();
            foreach (KitItem k in kit)
            {
                if (!GameData.Main.TryGet(k.Appliance, out Appliance a))
                {
                    continue;
                }
                given.Add(a.ID);
                foreach (Appliance.ApplianceProcesses p in a.Processes ?? new List<Appliance.ApplianceProcesses>())
                {
                    if (p.Process != null && p.Validity != ProcessValidity.DoesNotRegister)
                    {
                        covered.Add(p.Process.ID);
                    }
                }
                if (a.GetProperty(out CItemProvider ip))
                {
                    provided.Add(ip.DefaultProvidedItem);
                }
            }
            if (dish == null)
            {
                return kit;
            }
            foreach (Process process in (dish.RequiredProcesses ?? new HashSet<Process>()).Where(p => p != null).OrderBy(p => p.ID))
            {
                if (covered.Contains(process.ID))
                {
                    continue;
                }
                GameDataObject enabling = process.BasicEnablingAppliance;
                if (enabling == null)
                {
                    continue;
                }
                if (weak && enabling is Appliance app && app.WeakVariant != null)
                {
                    enabling = app.WeakVariant;
                }
                if (!given.Add(enabling.ID))
                {
                    continue;
                }
                for (int i = 0; i < Mathf.Max(1, process.EnablingApplianceCount); i++)
                {
                    kit.Add(new KitItem { Appliance = enabling.ID });
                }
            }
            var blocked = new HashSet<int>((dish.BlockProviders ?? new HashSet<Item>()).Where(i => i != null).Select(i => i.ID));
            int defaultProvider = GameData.Main.ReferableObjects.DefaultProvider.ID;
            foreach (Item item in (dish.MinimumIngredients ?? new HashSet<Item>()).Where(i => i != null).OrderBy(i => i.ID))
            {
                if (blocked.Contains(item.ID) || provided.Contains(item.ID))
                {
                    continue;
                }
                Appliance dedicated = item.DedicatedProvider;
                if (weak && dedicated != null && dedicated.WeakVariant != null)
                {
                    dedicated = dedicated.WeakVariant;
                }
                if (dedicated != null && !given.Add(dedicated.ID))
                {
                    continue;
                }
                kit.Add(new KitItem { Appliance = dedicated != null ? dedicated.ID : defaultProvider, Ingredient = item.ID });
            }
            return kit;
        }

        // How many kit appliances a truck holds: its kit tiles (RrTruckSpace.KitTiles) for the current LotDimensions.
        public static int Capacity
        {
            get
            {
                if (_capacity < 0)
                {
                    RrLot.TryRead(LotDesign.Build(2), out RrLot lot, out _);
                    _capacity = lot?.Trucks[0].KitTiles.Distinct().Count() ?? 0;
                }
                return _capacity;
            }
        }

        private static int _capacity = -1;

        // A dish whose kit doesn't fit the truck leaves the pool (roadmap: the truck does not grow for it).
        public static bool Fits(Dish dish) => For(dish).Count <= Capacity;

        public static string Describe(List<KitItem> kit) => string.Join(", ", kit.Select(k => Name(k.Appliance) + (k.Ingredient != 0 ? $"[{Name(k.Ingredient)}]" : "")));

        public static string Name(int id) =>
            GameData.Main.TryGet(id, out GameDataObject gdo) && gdo != null ? gdo.name : id.ToString();
    }

    // Places every truck's starting kit, unpacked, once per match (SRrEconomy.KitsGiven), on the truck's kit tiles in
    // order (RrTruckSpace.KitTiles): the standard appliances (two counters since v0.2.1-A) on their own tiles, then the dish's appliances and
    // ingredient providers. Every truck gets one, crewed or not (like its hatch), so a truck crewed later can cook.
    // Appliances are made the way vanilla opens a parcel (RM OpenApplianceParcel: CCreateAppliance + CPosition;
    // OpenIngredientParcel: plus CItemProvider.InfiniteItemProvider for the ingredient), each tile claimed in TileManager
    // as CreateNewKitchen does. A tile that is taken is skipped; what doesn't fit is logged and left out.
    //
    // Each night after that (SIsNightFirstUpdate), a truck still in the match with no to-go dispenser in its area gets a
    // new one, with a warning: this replaces vanilla GrantNecessaryAppliances' plate grant, which is off in a match
    // (EconomyPatches). Since the user's decision of 2026-11-26 the dispenser can't be lost (KeepDispensersRequired), so
    // this is only a fail-soft.
    public class TruckKits : RestaurantSystem, IModSystem
    {
        private EntityQuery _trucks;
        private EntityQuery _hatches;
        private EntityQuery _providers;

        protected override void Initialise()
        {
            base.Initialise();
            _trucks = GetEntityQuery(typeof(CRrTruck));
            _hatches = GetEntityQuery(typeof(CRrHatch));
            _providers = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CItemProvider), typeof(CPosition), typeof(CAppliance) },
                None = new ComponentType[] { typeof(CHeldBy) },
            });
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null || _hatches.CalculateEntityCount() < match.TruckCount)
            {
                return;
            }
            SRrEconomy economy = GetOrDefault<SRrEconomy>();
            if (!economy.KitsGiven)
            {
                GiveKits(lot);
                economy.KitsGiven = true;
                Set(economy);
                return;
            }
            if (Has<SIsNightFirstUpdate>() && GetOrDefault<SDay>().Day > 0)
            {
                EnsureDispensers(lot);
            }
        }

        private void GiveKits(RrLot lot)
        {
            bool weak = GetOrDefault<SGlobalStatusList>().Has(RestaurantStatus.HeatWeakStartingAppliances);
            Dictionary<LayoutPosition, int> occupied = TruckTiles.Occupancy(EntityManager, ignoreLetters: true);
            using NativeArray<CRrTruck> trucks = _trucks.ToComponentDataArray<CRrTruck>(Allocator.Temp);
            foreach (CRrTruck truck in trucks)
            {
                RrTruckSpace space = lot.Truck(truck.Index);
                if (space == null)
                {
                    continue;
                }
                GameData.Main.TryGet(truck.Dish, out Dish dish);
                List<KitItem> kit = StartingKits.For(dish, weak);
                int placed = 0;
                int tile = 0;
                var missing = new List<string>();
                foreach (KitItem item in kit)
                {
                    while (tile < space.KitTiles.Length && TruckTiles.IsOccupied(occupied, space.KitTiles[tile]))
                    {
                        tile++;
                    }
                    if (tile >= space.KitTiles.Length || !GameData.Main.TryGet(item.Appliance, out Appliance _))
                    {
                        missing.Add(StartingKits.Name(item.Appliance));
                        continue;
                    }
                    Place(space.KitTiles[tile], item, space);
                    TruckTiles.Occupy(occupied, space.KitTiles[tile], 1);
                    placed++;
                    tile++;
                }
                // v0.2 (playtest 1): every truck also starts with a Blueprint Cabinet and a Research Desk on its apron.
                foreach ((LayoutPosition at, int id) in new[] { (space.CabinetTile, StartingKits.BlueprintCabinet), (space.DeskTile, StartingKits.ResearchDesk) })
                {
                    if (TruckTiles.IsOccupied(occupied, at) || !GameData.Main.TryGet(id, out Appliance _))
                    {
                        missing.Add(StartingKits.Name(id));
                        continue;
                    }
                    Place(at, new KitItem { Appliance = id }, space);
                    TruckTiles.Occupy(occupied, at, 1);
                }
                Debug.Log($"[RR] Starting kit truck {truck.Index} (dish {(dish != null ? dish.name : truck.Dish.ToString())}): placed {placed} of {kit.Count}: {StartingKits.Describe(kit)}");
                if (missing.Count > 0)
                {
                    Debug.LogWarning($"[RR] Starting kit truck {truck.Index}: no tile or no GameData for {string.Join(", ", missing)}; left out");
                }
            }
        }

        private void Place(LayoutPosition tile, KitItem item, RrTruckSpace space)
        {
            Vector3 pos = RrTruckSpace.World(tile);
            // Facing the crew's walkway (the truck's middle column), as a player would turn it.
            Vector3 towards = Vector3.Project(RrTruckSpace.World(space.HatchStand) - pos, space.RightWorld);
            if (towards.sqrMagnitude < 0.01f)
            {
                towards = Vector3.Project(RrTruckSpace.World(space.HatchStand) - pos, space.ForwardWorld);
            }
            Quaternion facing = towards.sqrMagnitude > 0.01f ? Quaternion.LookRotation(towards.normalized, Vector3.up) : Quaternion.identity;
            Entity e = EntityManager.CreateEntity();
            EntityManager.AddComponentData(e, new CCreateAppliance { ID = item.Appliance });
            EntityManager.AddComponentData(e, new CPosition(pos, facing));
            if (item.Ingredient != 0)
            {
                EntityManager.AddComponentData(e, CItemProvider.InfiniteItemProvider(item.Ingredient));
            }
            TileManager.SetOccupant(pos, e);
        }

        private void EnsureDispensers(RrLot lot)
        {
            var has = new HashSet<int>();
            using (NativeArray<Entity> providers = _providers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity p in providers)
                {
                    CItemProvider provider = EntityManager.GetComponentData<CItemProvider>(p);
                    if (ShopRules.IsServingware(provider.ProvidedItem))
                    {
                        int t = lot.Locate(EntityManager.GetComponentData<CPosition>(p).Position, out RrArea area);
                        if (t >= 0 && area != RrArea.Ring)
                        {
                            has.Add(t);
                        }
                    }
                }
            }
            Dictionary<LayoutPosition, int> occupied = TruckTiles.Occupancy(EntityManager, ignoreLetters: true);
            foreach (RrTruckSpace space in lot.Trucks)
            {
                Entity truck = RrTrucks.Find(EntityManager, space.Index);
                if (has.Contains(space.Index) || truck == Entity.Null || RrTrucks.IsEliminated(EntityManager, truck) || HoldsDispenser(space.Index))
                {
                    continue;
                }
                LayoutPosition? tile = TruckTiles.IsOccupied(occupied, space.DispenserTile) ? TruckTiles.FreeTile(TileManager, space, occupied) : space.DispenserTile;
                if (tile == null)
                {
                    Debug.LogWarning($"[RR] Truck {space.Index} has no to-go dispenser and no free tile for a new one");
                    continue;
                }
                Place(tile.Value, new KitItem { Appliance = StartingKits.DispenserId }, space);
                TruckTiles.Occupy(occupied, tile.Value, 1);
                // A last resort since the dispenser is unsellable (KeepDispensersRequired): nothing should lead here.
                Debug.LogWarning($"[RR] Truck {space.Index} had no to-go dispenser in its truck or apron: a new one at ({tile.Value.x},{tile.Value.y})");
            }
        }

        // A crew member of the truck is carrying a dispenser (milestone E tags carried appliances with CRrCarriedBy).
        private bool HoldsDispenser(int truck)
        {
            using EntityQuery carried = EntityManager.CreateEntityQuery(typeof(CRrCarriedBy), typeof(CItemProvider));
            using NativeArray<Entity> items = carried.ToEntityArray(Allocator.Temp);
            foreach (Entity e in items)
            {
                if (EntityManager.GetComponentData<CRrCarriedBy>(e).Truck == truck
                    && ShopRules.IsServingware(EntityManager.GetComponentData<CItemProvider>(e).ProvidedItem))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
