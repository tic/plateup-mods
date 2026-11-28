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
        public const string MOD_VERSION = "0.1.0";
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            Harness.Boot();
        }
    }
}
