using System.Collections.Generic;
using Kitchen.Modules;
using KitchenMods;
using ModCommon;
using Unity.Entities;
using UnityEngine;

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
        public static readonly FeatureSet Set = new FeatureSet(Mod.MOD_GUID, "ARM");

        public static readonly Feature TimeMachine = Set.Add(
            "timeMachine", "Time Machine", "Pay to restart the day during service",
            appliances: () => Ids(Mod.TimeMachineAppliance));

        public static readonly Feature AIBookingDesk = Set.Add(
            "aiBookingDesk", "AI Booking Desk", "A desk that books customers by itself for a fee",
            appliances: () => Ids(Mod.AIBookingDeskAppliance));

        public static readonly Feature OrderDisplay = Set.Add(
            "orderDisplay", "Order Display", "Shows a tally of placed orders to players in its room",
            appliances: () => Ids(Mod.OrderDisplayAppliance));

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

    public class ARMFeatureMenu : FeatureMenu<SARMFeatures>
    {
        public ARMFeatureMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        protected override FeatureSet Features => ARMFeatures.Set;
    }
}
