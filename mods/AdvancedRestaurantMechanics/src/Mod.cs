using System.Reflection;
using AdvancedRestaurantMechanics.BookingDesk;
using AdvancedRestaurantMechanics.OrderDisplay;
using AdvancedRestaurantMechanics.Sync;
using AdvancedRestaurantMechanics.TimeMachine;
using KitchenLib;
using KitchenLib.Utils;

namespace AdvancedRestaurantMechanics
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.advancedrestaurantmechanics";
        public const string MOD_NAME = "Advanced Restaurant Mechanics";
        // Stamped into the assembly from mod.json by Directory.Build.targets. MOD_VERSION is plain X.Y.Z (for KitchenLib); MOD_BUILD adds the +dev suffix.
        public static readonly string MOD_VERSION = ModCommon.ModInfo.Version(typeof(Mod).Assembly);
        public static readonly string MOD_BUILD = ModCommon.ModInfo.BuildVersion(typeof(Mod).Assembly);
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public static TimeMachineAppliance TimeMachineAppliance { get; private set; }
        public static AIBookingDeskAppliance AIBookingDeskAppliance { get; private set; }
        public static OrderDisplayAppliance OrderDisplayAppliance { get; private set; }
        public const string OrderDisplayHudViewId = MOD_GUID + ".OrderDisplayHud";
        public const string SyncViewId = MOD_GUID + ".Sync";

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            UnityEngine.Debug.Log("[ARM] Loaded " + MOD_BUILD);
            ARMFeatures.All.RegisterMenus<SARMFeatures>();

            TimeMachineAppliance = AddGameDataObject<TimeMachineAppliance>();
            AIBookingDeskAppliance = AddGameDataObject<AIBookingDeskAppliance>();
            OrderDisplayAppliance = AddGameDataObject<OrderDisplayAppliance>();
            // KitchenLib's ViewCreator keeps one COrderDisplayHud entity (CDoNotPersist, CPersistThroughSceneChanges) with
            // this view type, and its LocalViewRouter patch builds the view prefab as a GameObject with the component.
            ViewUtils.RegisterView(OrderDisplayHudViewId, typeof(COrderDisplayHud), typeof(OrderDisplayHudView));
            // Carries Time Machine, AI Booking Desk and booked-customer view state to every client (Sync/ArmSync.cs).
            ViewUtils.RegisterView(SyncViewId, typeof(CArmSync), typeof(ArmSyncView));
        }
    }
}
