using FoodTruckFrenzy.Lot;
using HarmonyLib;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;

namespace FoodTruckFrenzy.Economy
{
    // The shop's views show each letter's and reroll trigger's own truck's money (coordinator decision 3: the coin colour
    // reflects the owner truck's money; another team can tell whether a truck can afford a letter, not how much it has).
    // Vanilla's three host view systems send the shared SMoney (0 in a match) for every letter, so in a match they are
    // skipped and replaced here with the same vanilla view data (vanilla types, so it reaches every client), each with
    // the owner truck's money (FtfOwnership: the truck whose area the entity is in):
    //  - KM BlueprintView.UpdateBlueprintView: per CLinkedView + CApplianceBlueprint + CForSale, the letter's icon,
    //    price, copy flag, enchanting desks and staple colour, and PlayerMoney (the coin's colour);
    //  - KM ApplianceInfoView.UpdateView: the info card's price tag colour (PlayerMoney);
    //  - RM RerollBlueprintView.UpdateRerollBlueprintView: the reroll sign's price (the truck's CFtfRerollCost instead of
    //    the run's SRerollCost) and its colour.
    [UpdateInGroup(typeof(ViewSystemsGroup))]
    public class FtfBlueprintViews : IncrementalViewSystemBase<BlueprintView.ViewData>, IModSystem
    {
        private EntityQuery _letters;
        private EntityQuery _options;
        private EntityQuery _desks;

        protected override void Initialise()
        {
            base.Initialise();
            _letters = GetEntityQuery(typeof(CLinkedView), typeof(CApplianceBlueprint), typeof(CForSale), typeof(CPosition));
            _options = GetEntityQuery(typeof(CShopBuilderOption));
            _desks = GetEntityQuery(typeof(CEnchantBlueprintAfterDuration));
        }

        protected override void OnUpdate()
        {
            if (_letters.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            bool desks = !_desks.IsEmpty;
            using NativeArray<CShopBuilderOption> options = _options.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
            using NativeArray<Entity> letters = _letters.ToEntityArray(Allocator.Temp);
            foreach (Entity e in letters)
            {
                CApplianceBlueprint blueprint = EntityManager.GetComponentData<CApplianceBlueprint>(e);
                var data = new BlueprintView.ViewData
                {
                    IconPrefab = blueprint.Appliance,
                    PlayerMoney = OwnerMoney(lot, e),
                    Price = EntityManager.GetComponentData<CForSale>(e).Price,
                    IsCopy = blueprint.IsCopy,
                    AnyEnchantingDesk = desks,
                };
                foreach (CShopBuilderOption o in options)
                {
                    if (o.Appliance == blueprint.Appliance)
                    {
                        data.Staple = o.Staple;
                        break;
                    }
                }
                SendUpdate(EntityManager.GetComponentData<CLinkedView>(e).Identifier, data, MessageType.SpecificViewUpdate);
            }
        }

        private int OwnerMoney(FtfLot lot, Entity e)
        {
            int truck = FtfOwnership.TruckOf(EntityManager, lot, e);
            return truck >= 0 ? TruckMoney.Get(EntityManager, truck) : 0;
        }
    }

    [UpdateInGroup(typeof(ViewSystemsGroup))]
    public class FtfApplianceInfoViews : IncrementalViewSystemBase<ApplianceInfoView.ViewData>, IModSystem
    {
        private EntityQuery _infos;
        private EntityQuery _desks;

        protected override void Initialise()
        {
            base.Initialise();
            _infos = GetEntityQuery(typeof(CLinkedView), typeof(CApplianceInfo), typeof(CPosition));
            _desks = GetEntityQuery(typeof(CEnchantBlueprintAfterDuration));
        }

        protected override void OnUpdate()
        {
            if (_infos.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            using NativeArray<Entity> infos = _infos.ToEntityArray(Allocator.Temp);
            foreach (Entity e in infos)
            {
                CApplianceInfo info = EntityManager.GetComponentData<CApplianceInfo>(e);
                Require(e, out CPlantInfo plant);
                int truck = FtfOwnership.TruckOf(EntityManager, lot, e);
                SendUpdate(EntityManager.GetComponentData<CLinkedView>(e).Identifier, new ApplianceInfoView.ViewData
                {
                    ID = info.ID,
                    PlayerMoney = truck >= 0 ? TruckMoney.Get(EntityManager, truck) : 0,
                    Mode = info.Mode,
                    Price = info.Price,
                    AnyEnchantingDesk = !_desks.IsEmpty,
                    PlantStrength = plant.Strength,
                    Modifiers = plant.Modifiers.Modifiers,
                });
            }
        }
    }

    [UpdateInGroup(typeof(ViewSystemsGroup))]
    public class FtfRerollViews : IncrementalViewSystemBase<RerollBlueprintView.ViewData>, IModSystem
    {
        private EntityQuery _triggers;

        protected override void Initialise()
        {
            base.Initialise();
            _triggers = GetEntityQuery(typeof(CLinkedView), typeof(CRerollShopAfterDuration), typeof(CPosition));
        }

        protected override void OnUpdate()
        {
            if (_triggers.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            using NativeArray<Entity> triggers = _triggers.ToEntityArray(Allocator.Temp);
            foreach (Entity e in triggers)
            {
                int truck = FtfOwnership.TruckOf(EntityManager, lot, e);
                SendUpdate(EntityManager.GetComponentData<CLinkedView>(e).Identifier, new RerollBlueprintView.ViewData
                {
                    PlayerMoney = truck >= 0 ? TruckMoney.Get(EntityManager, truck) : 0,
                    Price = truck >= 0 ? TruckMoney.RerollCost(EntityManager, truck) : 0,
                }, MessageType.SpecificViewUpdate);
            }
        }
    }

    [HarmonyPatch(typeof(BlueprintView.UpdateBlueprintView), "OnUpdate")]
    public static class SkipSharedBlueprintView
    {
        public static bool Prefix(BlueprintView.UpdateBlueprintView __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(ApplianceInfoView.UpdateView), "OnUpdate")]
    public static class SkipSharedApplianceInfoView
    {
        public static bool Prefix(ApplianceInfoView.UpdateView __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(RerollBlueprintView.UpdateRerollBlueprintView), "OnUpdate")]
    public static class SkipSharedRerollView
    {
        public static bool Prefix(RerollBlueprintView.UpdateRerollBlueprintView __instance) => !FTFFeatures.IsMatch(__instance.EntityManager);
    }

    // Takes what ShopRules removes out of the shop during an FTF match (sets CShopBuilderOption.IsRemoved, which vanilla
    // HandleNewShop and the staple count respect), the ModCommon FeatureShopFilter pattern. Vanilla CreateShopOptions
    // (OrderFirst in ShopOptionGroup) resets IsRemoved every frame, then the filters run. Logs the count once per match.
    [UpdateInGroup(typeof(ShopOptionGroup))]
    public class FtfShopFilter : ShopBuilderFilter, IModSystem
    {
        private EntityQuery _options;
        private int _loggedMatch;

        protected override void Initialise()
        {
            base.Initialise();
            _options = GetEntityQuery(ComponentType.ReadWrite<CShopBuilderOption>());
        }

        protected override void Filter()
        {
            if (!FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            int removed = 0;
            int total = 0;
            using NativeArray<Entity> options = _options.ToEntityArray(Allocator.Temp);
            foreach (Entity e in options)
            {
                CShopBuilderOption option = EntityManager.GetComponentData<CShopBuilderOption>(e);
                total++;
                if (option.IsRemoved)
                {
                    continue;
                }
                if (ShopRules.Judge(option.Appliance, out string _) == ShopVerdict.Remove)
                {
                    option.IsRemoved = true;
                    EntityManager.SetComponentData(e, option);
                    removed++;
                }
            }
            int matchId = Match.FtfMatchRecord.TryGet(EntityManager, out Match.SFtfMatch match) ? match.MatchId : 0;
            if (matchId != 0 && matchId != _loggedMatch && total > 0)
            {
                _loggedMatch = matchId;
                UnityEngine.Debug.Log($"[FTF] Shop filter: {removed} of {total} shop options removed in the match (ShopRules)");
            }
        }
    }
}
