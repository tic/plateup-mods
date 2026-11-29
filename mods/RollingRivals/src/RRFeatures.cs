using RollingRivals.Match;
using KitchenMods;
using ModCommon;
using Unity.Entities;

namespace RollingRivals
{
    // RR's run lock. See ModCommon's IFeatureLock.
    public struct SRRFeatures : IComponentData, IModComponent, IFeatureLock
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

    public static class RRFeatures
    {
        public static readonly FeatureSet Set = RrConfig.All.Features;

        // Dev entry beside the real one (the HQ lobby, milestone G). While this is on, a run started from HQ
        // in the normal way loads the RR match lot instead of the chosen layout (Lot/RrMatchStart.cs, StartDevMatch).
        // Off by default so the mod does nothing to normal runs.
        public static readonly Feature Match = Set.Get("match");

        private static World _matchWorld;
        private static EntityQuery _matchQuery;

        // True on the host during an RR match: the run's layout carries SRrLot, which only RrMatchStart.Prepare adds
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
                _matchQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SRrLot>());
            }
            return !_matchQuery.IsEmpty;
        }
    }

    public class LockRRFeatures : FeatureLockSystem<SRRFeatures>, IModSystem
    {
        protected override FeatureSet Features => RRFeatures.Set;
    }
}
