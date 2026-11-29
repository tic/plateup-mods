using KitchenMods;
using ModCommon;
using Unity.Entities;

namespace RestaurantsOfTexas
{
    // RoT's run lock. See ModCommon's IFeatureLock.
    public struct SRoTFeatures : IComponentData, IModComponent, IFeatureLock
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

    // How each feature is gated (see README):
    // - 8 players: in the HQ (no run yet) the player limit, lobby size, spawns and bunk beds follow the host's
    //   preference. Once a run starts, the player limit and the customer curve follow the run lock.
    // - Follow camera: runs on every client separately, so it follows that client's own preference.
    // - XL restaurants: offered on the HQ map table by the host's preference. A run is XL because of the map chosen.
    // - More blueprints: run lock, and only in an XL run.
    // New features go at the end of settings.json with the next free bit: bits are saved in runs, so never renumber.
    public static class RoTFeatures
    {
        // Declared in settings.json: labels, bits and defaults live there.
        public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly, "RoT");

        public static readonly FeatureSet Set = All.Features;

        public static readonly Feature EightPlayers = Set.Get("eightPlayers");

        public static readonly Feature FollowCamera = Set.Get("followCamera");

        public static readonly Feature XLRestaurants = Set.Get("xlRestaurants");

        public static readonly Feature MoreBlueprints = Set.Get("moreBlueprints");

        public static bool IsOn(EntityManager em, Feature feature) => FeatureLocks<SRoTFeatures>.IsOn(em, feature);
    }

    public class LockRoTFeatures : FeatureLockSystem<SRoTFeatures>, IModSystem
    {
        protected override FeatureSet Features => RoTFeatures.Set;
    }

    public class FilterRoTShop : FeatureShopFilter<SRoTFeatures>, IModSystem
    {
        protected override FeatureSet Features => RoTFeatures.Set;
    }
}
