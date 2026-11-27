using FoodTruckFrenzy.Match;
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

        // Dev entry beside the real one (the HQ lobby, milestone G). While this is on, a run started from HQ
        // in the normal way loads the FTF match lot instead of the chosen layout (Lot/FtfMatchStart.cs, StartDevMatch).
        // Off by default so the mod does nothing to normal runs.
        public static readonly Feature Match = Set.Add(
            "match", "Next run is an FTF match (dev)", "Dev: the next run started from the HQ in the normal way is an FTF match on the test lot (the lobby in the parking lot needs no toggle)",
            defaultOn: false);

        private static World _matchWorld;
        private static EntityQuery _matchQuery;

        // True on the host during an FTF match: the run's layout carries SFtfLot, which only FtfMatchStart.Prepare adds
        // (from the dev toggle or, later, the lobby). The toggle itself is read in HQ when the run starts, not here, so
        // a lobby-launched match counts as well. False on clients, which don't run the simulation.
        public static bool IsMatch(EntityManager em)
        {
            if (em.World == null || !em.World.IsCreated)
            {
                return false;
            }
            if (_matchWorld != em.World)
            {
                _matchWorld = em.World;
                _matchQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SFtfLot>());
            }
            return !_matchQuery.IsEmpty;
        }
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
