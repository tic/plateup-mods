using Kitchen.Modules;
using KitchenMods;
using ModCommon;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy
{
    // FTF's run lock. See ModCommon's IFeatureLock.
    public struct SFTFFeatures : IComponentData, IModComponent, IFeatureLock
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

    public static class FTFFeatures
    {
        public static readonly FeatureSet Set = new FeatureSet(Mod.MOD_GUID, "FTF");

        // Dev stand-in for the real entry point (the FTF launch area outside HQ, milestone M1). While this is on, the
        // next run started from HQ is an FTF match. Off by default so the mod does nothing to normal runs.
        public static readonly Feature Match = Set.Add(
            "match", "Next run is an FTF match (dev)", "Dev stand-in until the FTF launch area exists: the next run uses FTF rules",
            defaultOn: false);

        public static bool IsOn(EntityManager em, Feature feature) => FeatureLocks<SFTFFeatures>.IsOn(em, feature);

        // True on the host during an FTF match.
        public static bool IsMatch(EntityManager em) => IsOn(em, Match);
    }

    public class LockFTFFeatures : FeatureLockSystem<SFTFFeatures>, IModSystem
    {
        protected override FeatureSet Features => FTFFeatures.Set;
    }

    public class FTFFeatureMenu : FeatureMenu<SFTFFeatures>
    {
        public FTFFeatureMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        protected override FeatureSet Features => FTFFeatures.Set;
    }
}
