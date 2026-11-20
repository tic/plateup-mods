using System.Reflection;
using KitchenLib;

namespace PlateReturn
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "gmf.platereturn";
        public const string MOD_NAME = "Plate Return";
        public const string MOD_VERSION = "0.1.0";
        public const string MOD_AUTHOR = "gmf";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            AddGameDataObject<PlateReturnAppliance>();
            RegisterMenu<PlateReturnDevMenu>();
        }
    }
}
