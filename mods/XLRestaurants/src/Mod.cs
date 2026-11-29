using System.Reflection;
using KitchenLib;
using XLRestaurants.EightPlayers;

namespace XLRestaurants
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.xlrestaurants";
        public const string MOD_NAME = "XL Restaurants";
        // Stamped into the assembly from mod.json by Directory.Build.targets. MOD_VERSION is plain X.Y.Z (for KitchenLib); MOD_BUILD adds the +dev suffix.
        public static readonly string MOD_VERSION = ModCommon.ModInfo.Version(typeof(Mod).Assembly);
        public static readonly string MOD_BUILD = ModCommon.ModInfo.BuildVersion(typeof(Mod).Assembly);
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public static BunkBedAppliance BunkBed { get; private set; }

        // KitchenLib's BaseMod runs Harmony PatchAll on this assembly, which applies every [HarmonyPatch] class.
        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            UnityEngine.Debug.Log("[XLR] Loaded " + MOD_BUILD);
            XLRFeatures.All.RegisterMenus<SXLRFeatures>();

            BunkBed = AddGameDataObject<BunkBedAppliance>();
        }
    }
}
