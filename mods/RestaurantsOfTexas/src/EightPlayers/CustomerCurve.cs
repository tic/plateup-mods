using HarmonyLib;
using Kitchen;
using KitchenMods;
using ModCommon;
using RestaurantsOfTexas.XL;

namespace RestaurantsOfTexas.EightPlayers
{
    // Vanilla DifficultyHelpers.CustomerPlayersRateModifier: 1 -> 0.8, 2 -> 1, 3 -> 1.25, 4+ -> 1.5. Past 4 players,
    // keep adding 0.25 per player (8 players -> 2.5). Patience, fire spread and money stay at their 4+ values.
    [HarmonyPatch(typeof(DifficultyHelpers), nameof(DifficultyHelpers.CustomerPlayersRateModifier))]
    public static class CustomerCurvePatch
    {
        // Set every frame from the run lock by TrackRunLock. A static, because DifficultyHelpers has no world.
        public static bool Enabled;

        public static void Postfix(int player_count, ref float __result)
        {
            if (Enabled && player_count > PlayerLimit.Vanilla)
            {
                __result = 1.5f + (0.25f * (player_count - PlayerLimit.Vanilla));
            }
        }
    }

    // Copies what the run lock says into the statics that patched static game code reads (the customer curve, the
    // player limit, the extra blueprint). With no lock (HQ, menus, clients) the statics fall back to "not locked".
    public class TrackRunLock : GenericSystemBase, IModSystem
    {
        protected override void OnUpdate()
        {
            bool locked = FeatureLocks<SRoTFeatures>.TryGet(EntityManager, out SRoTFeatures l);
            CustomerCurvePatch.Enabled = locked && FeatureSet.IsOn(l.Bits, RoTFeatures.EightPlayers);
            PlayerLimit.Locked = locked
                ? (FeatureSet.IsOn(l.Bits, RoTFeatures.EightPlayers) ? PlayerLimit.Raised : PlayerLimit.Vanilla)
                : 0;
            MoreBlueprintsPatch.Enabled = locked
                && FeatureSet.IsOn(l.Bits, RoTFeatures.MoreBlueprints)
                && XLLayouts.IsXLRun(EntityManager);
        }
    }
}
