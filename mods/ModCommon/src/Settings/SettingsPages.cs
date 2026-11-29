using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using KitchenLib;
using KitchenLib.UI.PlateUp.PreferenceMenus;
using Unity.Entities;
using UnityEngine;

namespace ModCommon
{
    // One in-game page: the "menu" settings of every group that names it as menuPage, in declaration order.
    internal sealed class SettingsPage
    {
        public string Title;
        public string Info;
        public bool Compact;
        // Set when the page holds a run-locked features group, which shows what the current run has locked in.
        public FeatureSet LockedFeatures;
        public Func<EntityManager, uint?> LockBits;
        public List<Setting> Items = new List<Setting>();
    }

    internal static class SettingsPages
    {
        // KitchenLib creates a menu from its Type with a (Transform, ModuleList) constructor, so each page needs a type
        // of its own. A page picks one of the SettingsPage0..5 classes by index.
        private static readonly Type[] PageTypes =
        {
            typeof(SettingsPage0), typeof(SettingsPage1), typeof(SettingsPage2),
            typeof(SettingsPage3), typeof(SettingsPage4), typeof(SettingsPage5),
        };

        private static readonly List<SettingsPage> Pages = new List<SettingsPage>();

        public static SettingsPage At(int index) => Pages[index];

        public static void Register(ModSettings settings, Func<EntityManager, uint?> lockBits)
        {
            List<SettingsPage> pages = new List<SettingsPage>();
            foreach (GroupDef group in settings.Groups)
            {
                if (group.MenuPage == null)
                {
                    continue;
                }
                SettingsPage page = pages.Find(p => p.Title == group.MenuPage);
                if (page == null)
                {
                    page = new SettingsPage { Title = group.MenuPage, Compact = group.MenuCompact };
                    pages.Add(page);
                }
                page.Info ??= group.MenuInfo;
                if (group.IsFeatures && group.RunLocked && lockBits != null)
                {
                    page.LockedFeatures = settings.FeaturesOrNull;
                    page.LockBits = lockBits;
                }
                foreach (SettingDef def in group.Settings)
                {
                    if (def.IsMenu)
                    {
                        page.Items.Add(settings.SettingAt(group.Id + "." + def.Key));
                    }
                }
            }
            if (Pages.Count + pages.Count > PageTypes.Length)
            {
                throw new InvalidOperationException($"[{settings.ModName}] settings: at most {PageTypes.Length} menu pages are supported");
            }
            foreach (SettingsPage page in pages)
            {
                Type type = PageTypes[Pages.Count];
                Pages.Add(page);
                MainMenuPreferencesesMenu.RegisterMenu(page.Title, type);
                PauseMenuPreferencesesMenu.RegisterMenu(page.Title, type);
            }
        }
    }

    // The menu behind each generated page: label, an info line (what is locked in this run, or the page's own text),
    // then a label and selector for each item, and a Back button.
    public abstract class SettingsPageMenu : KLMenu
    {
        private readonly int _index;

        protected SettingsPageMenu(Transform container, ModuleList moduleList, int index)
            : base(container, moduleList)
        {
            _index = index;
        }

        public override void Setup(int player_id)
        {
            SettingsPage page = SettingsPages.At(_index);
            AddLabel(page.Title);

            World world = World.DefaultGameObjectInjectionWorld;
            uint? bits = page.LockBits != null && world != null ? page.LockBits(world.EntityManager) : null;
            if (page.LockedFeatures != null)
            {
                AddInfo(bits.HasValue
                    ? "This run: " + Summary(page.LockedFeatures, bits.Value)
                    : "Host's settings apply. They are locked when a run starts; changes apply from the next run.");
            }
            else if (page.Info != null)
            {
                AddInfo(page.Info);
            }
            if (page.Compact)
            {
                New<SpacerElement>();
            }

            foreach (Setting item in page.Items)
            {
                if (!page.Compact)
                {
                    New<SpacerElement>();
                }
                AddLabel(item.Def.Label);
                AddItem(item);
            }

            New<SpacerElement>();
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestPreviousMenu());
        }

        private static string Summary(FeatureSet features, uint bits)
        {
            List<string> on = new List<string>();
            foreach (Feature feature in features.All)
            {
                if (FeatureSet.IsOn(bits, feature))
                {
                    on.Add(feature.Name);
                }
            }
            return on.Count == 0 ? "nothing on" : string.Join(", ", on);
        }

        private void AddItem(Setting item)
        {
            switch (item)
            {
                case BoolSetting b:
                    Option<bool> boolOption = new Option<bool>(new List<bool> { false, true }, b.Value, new List<string> { "Off", "On" });
                    boolOption.OnChanged += (_, value) => b.Set(value);
                    AddSelect(boolOption);
                    break;
                case ChoiceSetting c:
                    List<int> values = new List<int>();
                    List<string> names = new List<string>();
                    foreach (ChoiceDef choice in c.Def.Choices)
                    {
                        values.Add(choice.Value);
                        names.Add(choice.Label);
                    }
                    Option<int> choiceOption = new Option<int>(values, c.Value, names);
                    choiceOption.OnChanged += (_, value) => c.Set(value);
                    AddSelect(choiceOption);
                    break;
                case IntSetting i:
                    List<int> steps = new List<int>();
                    List<string> stepNames = new List<string>();
                    int step = Math.Max(1, (int)i.Def.Step);
                    for (int v = (int)i.Def.Min; v <= (int)i.Def.Max; v += step)
                    {
                        steps.Add(v);
                        stepNames.Add(Format(v * i.Def.Scale, i.Def));
                    }
                    int selected = steps[0];
                    foreach (int v in steps)
                    {
                        if (Math.Abs(v - i.Value) < Math.Abs(selected - i.Value))
                        {
                            selected = v;
                        }
                    }
                    Option<int> intOption = new Option<int>(steps, selected, stepNames);
                    intOption.OnChanged += (_, value) => i.Set(value);
                    AddSelect(intOption);
                    break;
                case FloatSetting f:
                    List<float> floats = new List<float>();
                    List<string> floatNames = new List<string>();
                    int count = (int)Math.Round((f.Def.Max - f.Def.Min) / f.Def.Step);
                    for (int n = 0; n <= count; n++)
                    {
                        float v = (float)(f.Def.Min + n * f.Def.Step);
                        floats.Add(v);
                        floatNames.Add(Format(v, f.Def));
                    }
                    float floatSelected = floats[0];
                    foreach (float v in floats)
                    {
                        if (Math.Abs(v - f.Value) < Math.Abs(floatSelected - f.Value))
                        {
                            floatSelected = v;
                        }
                    }
                    Option<float> floatOption = new Option<float>(floats, floatSelected, floatNames);
                    floatOption.OnChanged += (_, value) => f.Set(value);
                    AddSelect(floatOption);
                    break;
                default:
                    throw new InvalidOperationException($"{item.Path}: a {item.Def.Type} setting cannot be a menu item");
            }
        }

        private static string Format(double value, SettingDef def) =>
            value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + (def.Unit == null ? string.Empty : " " + def.Unit);
    }

    public sealed class SettingsPage0 : SettingsPageMenu
    {
        public SettingsPage0(Transform container, ModuleList moduleList)
            : base(container, moduleList, 0)
        {
        }
    }

    public sealed class SettingsPage1 : SettingsPageMenu
    {
        public SettingsPage1(Transform container, ModuleList moduleList)
            : base(container, moduleList, 1)
        {
        }
    }

    public sealed class SettingsPage2 : SettingsPageMenu
    {
        public SettingsPage2(Transform container, ModuleList moduleList)
            : base(container, moduleList, 2)
        {
        }
    }

    public sealed class SettingsPage3 : SettingsPageMenu
    {
        public SettingsPage3(Transform container, ModuleList moduleList)
            : base(container, moduleList, 3)
        {
        }
    }

    public sealed class SettingsPage4 : SettingsPageMenu
    {
        public SettingsPage4(Transform container, ModuleList moduleList)
            : base(container, moduleList, 4)
        {
        }
    }

    public sealed class SettingsPage5 : SettingsPageMenu
    {
        public SettingsPage5(Transform container, ModuleList moduleList)
            : base(container, moduleList, 5)
        {
        }
    }
}
