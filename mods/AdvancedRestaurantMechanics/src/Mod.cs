using System.Reflection;
using AdvancedRestaurantMechanics.BookingDesk;
using AdvancedRestaurantMechanics.OrderDisplay;
using AdvancedRestaurantMechanics.TimeMachine;
using KitchenLib;
using KitchenLib.Utils;

namespace AdvancedRestaurantMechanics
{
    public class Mod : BaseMod
    {
        public const string MOD_GUID = "tic.advancedrestaurantmechanics";
        public const string MOD_NAME = "Advanced Restaurant Mechanics";
        public const string MOD_VERSION = "0.1.0";
        public const string MOD_AUTHOR = "tic";
        public const string MOD_GAMEVERSION = ">=1.1.0";

        public static TimeMachineAppliance TimeMachineAppliance { get; private set; }
        public static AIBookingDeskAppliance AIBookingDeskAppliance { get; private set; }
        public static OrderDisplayAppliance OrderDisplayAppliance { get; private set; }
        public const string OrderDisplayHudViewId = MOD_GUID + ".OrderDisplayHud";

        public Mod() : base(MOD_GUID, MOD_NAME, MOD_AUTHOR, MOD_VERSION, MOD_GAMEVERSION, Assembly.GetExecutingAssembly())
        {
        }

        protected override void OnPostActivate(KitchenMods.Mod mod)
        {
            ARMFeatures.Set.LoadPreferences();
            ARMFeatureMenu.Register<ARMFeatureMenu>(ARMFeatures.Set);

            TimeMachineAppliance = AddGameDataObject<TimeMachineAppliance>();
            AIBookingDeskAppliance = AddGameDataObject<AIBookingDeskAppliance>();
            OrderDisplayAppliance = AddGameDataObject<OrderDisplayAppliance>();
            // KitchenLib's ViewCreator keeps one COrderDisplayHud entity (CDoNotPersist, CPersistThroughSceneChanges) with
            // this view type, and its LocalViewRouter patch builds the view prefab as a GameObject with the component.
            ViewUtils.RegisterView(OrderDisplayHudViewId, typeof(COrderDisplayHud), typeof(OrderDisplayHudView));
        }
    }
}
