using System.Reflection;
using AutomationPhase2.FumeHood;
using AutomationPhase2.GarbageDisposal;
using AutomationPhase2.GrabberEditing;
using AutomationPhase2.GreaseTrap;
using AutomationPhase2.PlateReturn;
using KitchenLib;
using KitchenLib.UI.PlateUp.PreferenceMenus;
using KitchenLib.Utils;

namespace AutomationPhase2
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.automationphase2";
        public const string MOD_NAME = "Automation: Phase 2";
        // Stamped into the assembly from mod.json by Directory.Build.targets. MOD_VERSION is plain X.Y.Z (for KitchenLib); MOD_BUILD adds the +dev suffix.
        public static readonly string MOD_VERSION = ModCommon.ModInfo.Version(typeof(Mod).Assembly);
        public static readonly string MOD_BUILD = ModCommon.ModInfo.BuildVersion(typeof(Mod).Assembly);
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public static PlateReturnAppliance PlateReturnAppliance { get; private set; }
        public static FumeHoodAppliance FumeHoodAppliance { get; private set; }
        public static GreaseTrapAppliance GreaseTrapAppliance { get; private set; }
        public static FoodScrapsItem FoodScrapsItem { get; private set; }
        public static GarbageDisposalAppliance GarbageDisposalAppliance { get; private set; }

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            UnityEngine.Debug.Log("[AP2] Loaded " + MOD_BUILD);
            AP2Features.All.RegisterMenus<SAP2Features>();

            PlateReturnAppliance = AddGameDataObject<PlateReturnAppliance>();
            FumeHoodAppliance = AddGameDataObject<FumeHoodAppliance>();
            GreaseTrapAppliance = AddGameDataObject<GreaseTrapAppliance>();
            FoodScrapsItem = AddGameDataObject<FoodScrapsItem>();
            GarbageDisposalAppliance = AddGameDataObject<GarbageDisposalAppliance>();
            RegisterMenu<PlateReturnDevMenu>();

            // The smart grabber picker's view: one persistent channel entity that every client renders. See
            // GrabberEditing/SmartGrabberPicker.cs.
            ViewUtils.RegisterView(SmartGrabberPickerView.ViewTypeName, typeof(SAP2PickerChannel), typeof(SmartGrabberPickerView));
            // Plates carried by Plate Return couriers, drawn on every machine. See PlateReturn/CarriedPlates.cs.
            ViewUtils.RegisterView(CarriedPlatesView.ViewTypeName, typeof(SAP2CarryChannel), typeof(CarriedPlatesView));
            // The picker's menu runs inside the vanilla pause view; this adds it to that view's menus.
            PauseMenuPreferencesesMenu.RegisterUsableMenu(typeof(SmartGrabberPickerMenu));
        }
    }
}
