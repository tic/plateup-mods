using Kitchen.Modules;
using KitchenMods;
using ModCommon;
using Unity.Entities;
using UnityEngine;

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
    // New features go at the end: each one's bit is its position, and the bits are saved in runs.
    public static class RoTFeatures
    {
        public static readonly FeatureSet Set = new FeatureSet(Mod.MOD_GUID, "RoT");

        public static readonly Feature EightPlayers = Set.Add(
            "eightPlayers", "8 Players", "Up to 8 players, with more customers past 4");

        public static readonly Feature FollowCamera = Set.Add(
            "followCamera", "Follow Camera", "Camera follows your players (F6 / controller Select-View: bird's-eye view)");

        public static readonly Feature XLRestaurants = Set.Add(
            "xlRestaurants", "XL Restaurants", "Act on a map in the HQ to switch it to a 2x-size XL layout");

        public static readonly Feature MoreBlueprints = Set.Add(
            "moreBlueprints", "More Blueprints", "One extra blueprint each night in XL restaurants (not decor days)");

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

    public class RoTFeatureMenu : FeatureMenu<SRoTFeatures>
    {
        public RoTFeatureMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        protected override FeatureSet Features => RoTFeatures.Set;
    }
}
