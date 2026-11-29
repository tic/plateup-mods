using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using KitchenLib;
using KitchenLib.UI.PlateUp.PreferenceMenus;
using ModCommon;
using UnityEngine;

namespace FoodTruckFrenzy.Lobby
{
    // "Food Truck Frenzy Match" in the main and pause menus' preferences (roadmap "Match settings"): the setup timer (1, 2,
    // 3 or 5 minutes) and the final day. Stored in FtfConfig on the machine that changes them; only the host's values
    // count: FtfMatchStart.Prepare snapshots them into the match, and the lobby's settings sign shows them to everyone.
    public class MatchSettingsMenu : KLMenu
    {
        public MatchSettingsMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        public static void Register()
        {
            const string title = "Food Truck Frenzy Match";
            MainMenuPreferencesesMenu.RegisterMenu(title, typeof(MatchSettingsMenu));
            PauseMenuPreferencesesMenu.RegisterMenu(title, typeof(MatchSettingsMenu));
        }

        public override void Setup(int player_id)
        {
            AddLabel("Food Truck Frenzy Match");
            AddInfo("The host's settings apply. Shown on the sign in the HQ parking lot.");

            // Both settings are declared in settings.json (config.setupMinutes, config.finalDay); this page is built by
            // hand but reads and writes through their handles.
            New<SpacerElement>();
            AddLabel("Setup timer");
            ChoiceSetting setupSetting = FtfConfig.SetupMinutesSetting;
            var setupValues = new List<int>();
            var setupNames = new List<string>();
            foreach (ChoiceDef choice in setupSetting.Def.Choices)
            {
                setupValues.Add(choice.Value);
                setupNames.Add(choice.Label);
            }
            var setup = new Option<int>(setupValues, setupSetting.Value, setupNames);
            setup.OnChanged += (_, value) => setupSetting.Set(value);
            AddSelect(setup);

            New<SpacerElement>();
            AddLabel("Final day");
            IntSetting finalDaySetting = FtfConfig.FinalDaySetting;
            var days = new List<int>();
            for (int d = (int)finalDaySetting.Def.Min; d <= (int)finalDaySetting.Def.Max; d++)
            {
                days.Add(d);
            }
            var finalDay = new Option<int>(days, finalDaySetting.Value, days.ConvertAll(d => $"Day {d}"));
            finalDay.OnChanged += (_, value) => finalDaySetting.Set(value);
            AddSelect(finalDay);

            New<SpacerElement>();
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestPreviousMenu());
        }
    }
}
