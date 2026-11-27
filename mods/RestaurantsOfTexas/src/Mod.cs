using System.Reflection;
using KitchenLib;
using RestaurantsOfTexas.EightPlayers;

namespace RestaurantsOfTexas
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "gmf.restaurantsoftexas";
        public const string MOD_NAME = "Restaurants of Texas";
        public const string MOD_VERSION = "0.1.0";
        public const string MOD_AUTHOR = "gmf";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public static BunkBedAppliance BunkBed { get; private set; }

        // KitchenLib's BaseMod runs Harmony PatchAll on this assembly, which applies every [HarmonyPatch] class.
        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            RoTFeatures.Set.LoadPreferences();
            RoTFeatureMenu.Register<RoTFeatureMenu>(RoTFeatures.Set);
            FollowCamera.FollowCameraSettings.Load();

            BunkBed = AddGameDataObject<BunkBedAppliance>();
        }
    }
}
