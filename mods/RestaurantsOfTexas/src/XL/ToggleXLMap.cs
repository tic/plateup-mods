using Kitchen;
using KitchenMods;
using Unity.Entities;

namespace RestaurantsOfTexas.XL
{
    // In the HQ, Act on anything holding a layout map (a map-table slot, the start pedestal, the seeded-run pedestal)
    // switches that map between the vanilla and the XL version of the same layout and seed. Every map on the table
    // therefore offers both sizes, whatever the player count. Follows the host's preference: there is no run yet.
    [UpdateInGroup(typeof(HighPriorityInteractionGroup))]
    public class ToggleXLMap : InteractionSystem, IModSystem
    {
        private CItemHolder _holder;

        protected override bool IsPossible(ref InteractionData data)
        {
            if (!Has<SFranchiseMarker>() || !RoTFeatures.Set.GetPreference(RoTFeatures.XLRestaurants))
            {
                return false;
            }
            if (!Require(data.Target, out _holder) || _holder.HeldItem == Entity.Null)
            {
                return false;
            }
            Entity map = _holder.HeldItem;
            return Has<CItemLayoutMap>(map) && Has<CRoTMapInfo>(map) && Has<CSetting>(map);
        }

        protected override void Perform(ref InteractionData data)
        {
            XLLayouts.ToggleMap(EntityManager, data.Target, _holder.HeldItem);
        }
    }
}
