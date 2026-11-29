using System.Reflection;
using FoodTruckFrenzy.Hatch;
using FoodTruckFrenzy.Match;
using KitchenLib;

namespace FoodTruckFrenzy
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.foodtruckfrenzy";
        public const string MOD_NAME = "Food Truck Frenzy";
        // Stamped into the assembly from mod.json by Directory.Build.targets. MOD_VERSION is plain X.Y.Z (for KitchenLib); MOD_BUILD adds the +dev suffix.
        public static readonly string MOD_VERSION = ModCommon.ModInfo.Version(typeof(Mod).Assembly);
        public static readonly string MOD_BUILD = ModCommon.ModInfo.BuildVersion(typeof(Mod).Assembly);
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        // The serving hatch appliance (Hatch/ServingHatch.cs). Registered on every machine, so clients have its GDO and
        // prefab and see it through the vanilla appliance view.
        public static ServingHatch ServingHatch { get; private set; }

        // The HQ lobby's paint station (Lobby/PaintStation.cs), registered on every machine for the same reason.
        public static Lobby.PaintStation PaintStation { get; private set; }

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            UnityEngine.Debug.Log("[FTF] Loaded " + MOD_BUILD);
            FtfConfig.All.RegisterMenus<SFTFFeatures>();
            ServingHatch = AddGameDataObject<ServingHatch>();
            PaintStation = AddGameDataObject<Lobby.PaintStation>();
            RegisterMenu<FtfDevMenu>();
            Lobby.MatchSettingsMenu.Register();
            // The HQ lobby's channel (Lobby/LobbyChannel.cs): the parked trucks' stripe colours.
            KitchenLib.Utils.ViewUtils.RegisterView(Lobby.FtfLobbyView.ViewTypeName, typeof(Lobby.SFtfLobbyChannel), typeof(Lobby.FtfLobbyView));
            // The match HUD (Hud/): one view per machine, fed by the host's SendFtfHud.
            KitchenLib.Utils.ViewUtils.RegisterView(Hud.FtfHudView.ViewTypeName, typeof(SFtfHudChannel), typeof(Hud.FtfHudView));
        }
    }
}
