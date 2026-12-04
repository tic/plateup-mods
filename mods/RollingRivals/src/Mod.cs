using System.Reflection;
using RollingRivals.Hatch;
using RollingRivals.Match;
using KitchenLib;

namespace RollingRivals
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.rollingrivals";
        public const string MOD_NAME = "Rolling Rivals";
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
            UnityEngine.Debug.Log("[RR] Loaded " + MOD_BUILD);
            RrConfig.All.RegisterMenus<SRRFeatures>();
            ServingHatch = AddGameDataObject<ServingHatch>();
            PaintStation = AddGameDataObject<Lobby.PaintStation>();
            RegisterMenu<RrDevMenu>();
            // The dev stats panel (Match/RrDevStats.cs), off unless the dev menu or devStatsPanel turns it on.
            RrDevStatsPanel.Create();
            Lobby.MatchSettingsMenu.Register();
            // A client's Abandon confirm page in the pause view (Match/Abandon.cs).
            KitchenLib.UI.PlateUp.PreferenceMenus.PauseMenuPreferencesesMenu.RegisterUsableMenu(typeof(RrAbandonMenu));
            // The HQ lobby's channel (Lobby/LobbyChannel.cs): the parked trucks' stripe colours.
            KitchenLib.Utils.ViewUtils.RegisterView(Lobby.RrLobbyView.ViewTypeName, typeof(Lobby.SRrLobbyChannel), typeof(Lobby.RrLobbyView));
            // The match HUD (Hud/): one view per machine, fed by the host's SendRrHud.
            KitchenLib.Utils.ViewUtils.RegisterView(Hud.RrHudView.ViewTypeName, typeof(SRrHudChannel), typeof(Hud.RrHudView));
            // AP2's smart grabber picker shows only the grabber's truck's items in a match (Recipes/GrabberPickerScope.cs).
            Recipes.GrabberPickerScope.Register();
        }
    }
}
