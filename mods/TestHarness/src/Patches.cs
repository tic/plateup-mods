using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace TestHarness
{
    // Installed only when the harness is active.
    // - GameCreator.Update postfix: the main-thread pump. GameCreator is the game's root MonoBehaviour and updates
    //   every frame from boot, before any ECS world exists.
    // - Achievements and leaderboards: no-ops, so test runs never unlock Steam achievements or post scores.
    internal static class Patches
    {
        public static void Install(Harmony harmony)
        {
            Patch(harmony, AccessTools.Method(typeof(GameCreator), "Update"), postfix: nameof(PumpPostfix));

            // Platforms.Platform.UnlockAchievement(string, IEnumerable<PlatformUser>) is virtual and SteamPlatform does
            // not override it; GrantUserAchievement and SubmitScore are SteamPlatform overrides. Looked up by name so
            // the harness doesn't reference SteamPlatform.dll.
            Patch(harmony, AccessTools.Method(typeof(Platforms.Platform), "UnlockAchievement"), prefix: nameof(BlockPrefix));
            Type steam = AccessTools.TypeByName("Platforms.Steam.SteamPlatform");
            if (steam != null)
            {
                Patch(harmony, AccessTools.DeclaredMethod(steam, "GrantUserAchievement"), prefix: nameof(BlockTaskPrefix));
                Patch(harmony, AccessTools.DeclaredMethod(steam, "SubmitScore"), prefix: nameof(BlockTaskPrefix));
            }
            else
            {
                Debug.LogWarning($"{Harness.Prefix} SteamPlatform type not found; only Platform.UnlockAchievement is blocked");
            }

            // KitchenLib's ModUpdateManager (a FranchiseFirstFrameSystem) shows "A mod has been updated!" / "Some mods are
            // out of date!" popups over the HQ on the first HQ frame. They cover screenshots and keep a popup open.
            // Skipping it also skips its Workshop/changelog web requests; its cache file is left untouched.
            Type updates = AccessTools.TypeByName("KitchenLib.Systems.ModUpdateManager");
            if (updates != null)
            {
                Patch(harmony, AccessTools.DeclaredMethod(updates, "LookForUpdates"), prefix: nameof(BlockPrefix));
            }
        }

        private static void Patch(Harmony harmony, MethodBase target, string prefix = null, string postfix = null)
        {
            if (target == null)
            {
                Debug.LogWarning($"{Harness.Prefix} Patch target missing ({prefix ?? postfix})");
                return;
            }
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(Patches), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(Patches), postfix));
            Debug.Log($"{Harness.Prefix} Patched {target.DeclaringType?.Name}.{target.Name}");
        }

        private static void PumpPostfix()
        {
            Harness.Tick();
        }

        private static bool BlockPrefix(MethodBase __originalMethod)
        {
            LogBlocked(__originalMethod);
            return false;
        }

        // For Task-returning methods: skip the original and hand back a completed task so callers can await it.
        private static bool BlockTaskPrefix(MethodBase __originalMethod, ref Task __result)
        {
            LogBlocked(__originalMethod);
            __result = Task.CompletedTask;
            return false;
        }

        // Vanilla re-requests some achievements every few seconds, so log the first 3 blocks per method, then every 100th.
        private static readonly System.Collections.Generic.Dictionary<string, int> BlockCounts = new System.Collections.Generic.Dictionary<string, int>();

        private static void LogBlocked(MethodBase method)
        {
            string key = method.DeclaringType?.Name + "." + method.Name;
            BlockCounts.TryGetValue(key, out int n);
            BlockCounts[key] = ++n;
            if (n <= 3 || n % 100 == 0)
            {
                Debug.Log($"{Harness.Prefix} Blocked {key} (#{n})");
            }
        }
    }
}
