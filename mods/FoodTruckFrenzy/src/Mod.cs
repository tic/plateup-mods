using System.Reflection;
using FoodTruckFrenzy.Match;
using KitchenLib;

namespace FoodTruckFrenzy
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "gmf.foodtruckfrenzy";
        public const string MOD_NAME = "Food Truck Frenzy";
        public const string MOD_VERSION = "0.1.0";
        public const string MOD_AUTHOR = "gmf";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            FTFFeatures.Set.LoadPreferences();
            FTFFeatureMenu.Register<FTFFeatureMenu>(FTFFeatures.Set);
            FtfConfig.Load();
            RegisterMenu<FtfDevMenu>();
        }
    }
}
