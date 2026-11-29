using System.Collections.Generic;
using KitchenMods;
using ModCommon;
using Unity.Entities;

namespace AdvancedRestaurantMechanics
{
    // ARM's run lock. See ModCommon's IFeatureLock.
    public struct SARMFeatures : IComponentData, IModComponent, IFeatureLock
    {
        public uint LockedBits;
        public int LockedRunId;

        public uint Bits
        {
            readonly get => LockedBits;
            set => LockedBits = value;
        }

        public int RunId
        {
            readonly get => LockedRunId;
            set => LockedRunId = value;
        }
    }

    public static class ARMFeatures
    {
        // Declared in settings.json: labels, bits and defaults live there. Appliances stay here.
        public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "ARM");

        public static readonly FeatureSet Set = All.Features;

        public static readonly Feature TimeMachine = Set.Appliances("timeMachine", () => Ids(Mod.TimeMachineAppliance));

        public static readonly Feature AIBookingDesk = Set.Appliances("aiBookingDesk", () => Ids(Mod.AIBookingDeskAppliance));

        public static readonly Feature OrderDisplay = Set.Appliances("orderDisplay", () => Ids(Mod.OrderDisplayAppliance));

        public static bool IsOn(EntityManager em, Feature feature) => FeatureLocks<SARMFeatures>.IsOn(em, feature);

        public static bool TryGetLock(EntityManager em, out SARMFeatures value) => FeatureLocks<SARMFeatures>.TryGet(em, out value);

        private static IEnumerable<int> Ids(KitchenLib.Customs.CustomGameDataObject gdo)
        {
            if (gdo != null)
            {
                yield return gdo.ID;
            }
        }
    }

    public class LockARMFeatures : FeatureLockSystem<SARMFeatures>, IModSystem
    {
        protected override FeatureSet Features => ARMFeatures.Set;
    }

    public class FilterARMShop : FeatureShopFilter<SARMFeatures>, IModSystem
    {
        protected override FeatureSet Features => ARMFeatures.Set;
    }
}
