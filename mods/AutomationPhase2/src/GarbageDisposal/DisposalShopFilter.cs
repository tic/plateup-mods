using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;

namespace AutomationPhase2.GarbageDisposal
{
    // The disposal only matters for leftover plates, which only exist with the picky eaters card
    // (RestaurantStatus.LeaveExtendedDirt). Without it, the disposal is taken out of the shop.
    public class FilterDisposalWithoutLeftovers : ShopBuilderFilter, IModSystem
    {
        private EntityQuery Options;

        protected override void Initialise()
        {
            base.Initialise();
            Options = GetEntityQuery(ComponentType.ReadWrite<CShopBuilderOption>());
        }

        protected override void Filter()
        {
            if (Mod.GarbageDisposalAppliance == null || HasStatus(RestaurantStatus.LeaveExtendedDirt))
            {
                return;
            }
            int disposal = Mod.GarbageDisposalAppliance.ID;
            using NativeArray<Entity> options = Options.ToEntityArray(Allocator.Temp);
            foreach (Entity e in options)
            {
                CShopBuilderOption option = EntityManager.GetComponentData<CShopBuilderOption>(e);
                if (!option.IsRemoved && option.Appliance == disposal)
                {
                    option.IsRemoved = true;
                    EntityManager.SetComponentData(e, option);
                }
            }
        }
    }
}
