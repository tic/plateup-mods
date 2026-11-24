using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Kitchen;

namespace RestaurantsOfTexas.EightPlayers
{
    // The player limit. During a run it is the run lock's (set by TrackRunLock), so changing the preference mid-run
    // does nothing until the next run. Before a run exists (HQ, menus) it is this machine's preference. On the host
    // that is the host's choice, which is what decides who can join.
    public static class PlayerLimit
    {
        public const int Vanilla = 4;
        public const int Raised = 8;

        // 0 when no run lock exists.
        public static int Locked;

        public static int Current => Locked > 0
            ? Locked
            : (RoTFeatures.Set.GetPreference(RoTFeatures.EightPlayers) ? Raised : Vanilla);
    }

    // PlayerManager.MaxPlayers is a readonly instance field (4) read only by GetLeastUnusedIndex, which hands out
    // player indices. Overwrite the field before each call. Reflection can write readonly instance fields, and the
    // JIT never folds them into constants.
    [HarmonyPatch(typeof(PlayerManager), "GetLeastUnusedIndex")]
    public static class PlayerManagerLimitPatch
    {
        private static readonly FieldInfo MaxPlayersField = AccessTools.Field(typeof(PlayerManager), nameof(PlayerManager.MaxPlayers));

        public static void Prefix(PlayerManager __instance)
        {
            int limit = PlayerLimit.Current;
            if (__instance.MaxPlayers != limit)
            {
                MaxPlayersField.SetValue(__instance, limit);
            }
        }
    }

    // PlayerInfoManager (the row of player cards with the "join" prompt) compares PlayerModules.Count with a literal 4
    // in EnsureCorrectModules (prompt visibility) and ArrangeModules (row width). Swap each `Count` then `ldc.i4.4`
    // for the current limit.
    [HarmonyPatch]
    public static class PlayerInfoManagerLimitPatch
    {
        private static readonly MethodInfo CurrentGetter = AccessTools.PropertyGetter(typeof(PlayerLimit), nameof(PlayerLimit.Current));

        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PlayerInfoManager), "EnsureCorrectModules");
            yield return AccessTools.Method(typeof(PlayerInfoManager), "ArrangeModules");
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
            int replaced = 0;
            for (int i = 1; i < codes.Count; i++)
            {
                bool afterCount = codes[i - 1].opcode == OpCodes.Callvirt
                    && codes[i - 1].operand is MethodInfo m
                    && m.Name == "get_Count";
                if (afterCount && codes[i].opcode == OpCodes.Ldc_I4_4)
                {
                    codes[i] = new CodeInstruction(OpCodes.Call, CurrentGetter).MoveLabelsFrom(codes[i]);
                    replaced++;
                }
            }
            if (replaced == 0)
            {
                UnityEngine.Debug.LogWarning($"[RoT] PlayerInfoManager.{original.Name}: no player-count literal found, join UI stays at 4");
            }
            return codes;
        }
    }
}
