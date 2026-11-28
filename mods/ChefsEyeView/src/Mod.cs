using System.Reflection;
using KitchenLib;
using UnityEngine;

namespace ChefsEyeView
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.chefseyeview";
        public const string MOD_NAME = "Chef's Eye View";
        public const string MOD_VERSION = "0.1.0";
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";
        public const string LogPrefix = "[CEV]";

        // KitchenLib's BaseMod runs Harmony PatchAll on this assembly. Every patch returns straight away unless first
        // person is active, so with the "First person" preference off the mod changes nothing.
        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            CEVFeatures.Set.LoadPreferences();
            CEVSettings.Load();
            Debug.Log($"{LogPrefix} Loaded {MOD_VERSION} (first person preference: {CEVFeatures.FirstPersonOn})");
        }
    }
}
