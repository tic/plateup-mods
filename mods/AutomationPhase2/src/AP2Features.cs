using System.Collections.Generic;
using KitchenMods;
using ModCommon;
using Unity.Entities;

namespace AutomationPhase2
{
    // AP2's run lock. See ModCommon's IFeatureLock.
    public struct SAP2Features : IComponentData, IModComponent, IFeatureLock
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

    public static class AP2Features
    {
        // Declared in settings.json: labels, bits and defaults live there. Appliances stay here.
        public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "AP2");

        public static readonly FeatureSet Set = All.Features;

        public static readonly Feature PlateReturn = Set.Appliances("plateReturn", () => Ids(Mod.PlateReturnAppliance));

        public static readonly Feature TrashGrabbing = Set.Get("trashGrabbing");

        public static readonly Feature GrabberEditing = Set.Get("grabberEditing");

        public static readonly Feature FumeHood = Set.Appliances("fumeHood", () => Ids(Mod.FumeHoodAppliance));

        public static readonly Feature GreaseTrap = Set.Appliances("greaseTrap", () => Ids(Mod.GreaseTrapAppliance));

        public static readonly Feature GarbageDisposal = Set.Appliances("garbageDisposal", () => Ids(Mod.GarbageDisposalAppliance));

        public static readonly Feature SmartGrabberPicker = Set.Get("smartGrabberPicker");

        public static bool IsOn(EntityManager em, Feature feature) => FeatureLocks<SAP2Features>.IsOn(em, feature);

        private static IEnumerable<int> Ids(KitchenLib.Customs.CustomGameDataObject gdo)
        {
            if (gdo != null)
            {
                yield return gdo.ID;
            }
        }
    }

    public class LockAP2Features : FeatureLockSystem<SAP2Features>, IModSystem
    {
        protected override FeatureSet Features => AP2Features.Set;
    }

    public class FilterAP2Shop : FeatureShopFilter<SAP2Features>, IModSystem
    {
        protected override FeatureSet Features => AP2Features.Set;
    }
}
