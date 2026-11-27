using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using KitchenLib;
using KitchenLib.UI.PlateUp.PreferenceMenus;
using Unity.Entities;
using UnityEngine;

namespace ModCommon
{
    // The "Mod Features" menu. In the main menu it holds the toggles for the next run. In the pause menu it also lists
    // what is locked in for the current run. Each mod derives a concrete menu (KitchenLib creates menus by type with a
    // (Transform, ModuleList) constructor) and calls Register from OnPostActivate.
    public abstract class FeatureMenu<TLock> : KLMenu where TLock : struct, IComponentData, IFeatureLock
    {
        protected FeatureMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        protected abstract FeatureSet Features { get; }

        public static void Register<TMenu>(FeatureSet features) where TMenu : FeatureMenu<TLock>
        {
            string title = $"{features.ModName} Features";
            MainMenuPreferencesesMenu.RegisterMenu(title, typeof(TMenu));
            PauseMenuPreferencesesMenu.RegisterMenu(title, typeof(TMenu));
        }

        public override void Setup(int player_id)
        {
            AddLabel($"{Features.ModName} Features");

            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && FeatureLocks<TLock>.TryGet(world.EntityManager, out TLock lockData))
            {
                AddInfo("This run: " + Summary(lockData.Bits));
            }
            else
            {
                AddInfo("Host's settings apply. They are locked when a run starts; changes apply from the next run.");
            }

            foreach (Feature feature in Features.All)
            {
                New<SpacerElement>();
                AddLabel(feature.Name);
                Feature captured = feature;
                Option<bool> option = new Option<bool>(new List<bool> { false, true }, Features.GetPreference(feature), new List<string> { "Off", "On" });
                option.OnChanged += (_, value) => Features.SetPreference(captured, value);
                AddSelect(option);
            }

            New<SpacerElement>();
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestPreviousMenu());
        }

        private string Summary(uint bits)
        {
            List<string> on = new List<string>();
            foreach (Feature feature in Features.All)
            {
                if (FeatureSet.IsOn(bits, feature))
                {
                    on.Add(feature.Name);
                }
            }
            return on.Count == 0 ? "nothing on" : string.Join(", ", on);
        }
    }
}
