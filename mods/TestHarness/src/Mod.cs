using System.Reflection;
using KitchenLib;

namespace TestHarness
{
    // Test-only mod. Without -harness on the game's command line it does nothing at all: no listener, no patches, no
    // systems (the harness has no IModSystem types; it runs from a GameCreator.Update postfix that is only installed
    // when active). Never upload it to the Workshop.
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.testharness";
        public const string MOD_NAME = "Test Harness";
        // Stamped into the assembly from mod.json by Directory.Build.targets. MOD_VERSION is plain X.Y.Z (for KitchenLib); MOD_BUILD adds the +dev suffix.
        public static readonly string MOD_VERSION = ModCommon.ModInfo.Version(typeof(Mod).Assembly);
        public static readonly string MOD_BUILD = ModCommon.ModInfo.BuildVersion(typeof(Mod).Assembly);
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            UnityEngine.Debug.Log("[TestHarness] Loaded " + MOD_BUILD);
            Harness.Boot();
        }
    }
}
