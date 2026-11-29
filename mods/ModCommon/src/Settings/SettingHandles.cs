using System;
using KitchenLib.Preferences;

namespace ModCommon
{
    // Typed access to one declared setting. Every handle reads the live KitchenLib preference object (never a cached
    // copy), so a change made by anything else that holds the same manager, such as the TestHarness's Prefs, shows up.
    public abstract class Setting
    {
        protected Setting(GroupDef group, SettingDef def, PreferenceManager manager)
        {
            Group = group;
            Def = def;
            Manager = manager;
        }

        public GroupDef Group { get; }
        public SettingDef Def { get; }
        // "group.key", the name the setting is looked up by.
        public string Path => Group.Id + "." + Def.Key;
        protected PreferenceManager Manager { get; }
    }

    public sealed class BoolSetting : Setting
    {
        private readonly PreferenceBool _pref;

        internal BoolSetting(GroupDef group, SettingDef def, PreferenceManager manager)
            : base(group, def, manager)
        {
            _pref = new PreferenceBool(def.Key, (bool)def.Default);
            manager.RegisterPreference(_pref);
        }

        public bool Value => _pref.Value;

        public void Set(bool value)
        {
            _pref.Set(value);
            Manager.Save();
        }
    }

    // An index-valued int that the menu shows with labels. A stored value that is not one of the choices reads as the default.
    public sealed class ChoiceSetting : Setting
    {
        private readonly PreferenceInt _pref;

        internal ChoiceSetting(GroupDef group, SettingDef def, PreferenceManager manager)
            : base(group, def, manager)
        {
            _pref = new PreferenceInt(def.Key, Convert.ToInt32(def.Default));
            manager.RegisterPreference(_pref);
        }

        public int Value
        {
            get
            {
                int stored = _pref.Value;
                foreach (ChoiceDef choice in Def.Choices)
                {
                    if (choice.Value == stored)
                    {
                        return stored;
                    }
                }
                return Convert.ToInt32(Def.Default);
            }
        }

        public void Set(int value)
        {
            _pref.Set(value);
            Manager.Save();
        }
    }

    public sealed class IntSetting : Setting
    {
        private readonly PreferenceInt _pref;

        internal IntSetting(GroupDef group, SettingDef def, PreferenceManager manager)
            : base(group, def, manager)
        {
            _pref = new PreferenceInt(def.Key, Convert.ToInt32(def.Default));
            manager.RegisterPreference(_pref);
        }

        // Clamped to the declared min and max.
        public int Value => (int)Math.Max(Def.Min, Math.Min(Def.Max, _pref.Value));

        public void Set(int value)
        {
            _pref.Set((int)Math.Max(Def.Min, Math.Min(Def.Max, value)));
            Manager.Save();
        }
    }

    public sealed class FloatSetting : Setting
    {
        private readonly PreferenceFloat _pref;

        internal FloatSetting(GroupDef group, SettingDef def, PreferenceManager manager)
            : base(group, def, manager)
        {
            _pref = new PreferenceFloat(def.Key, Convert.ToSingle(def.Default));
            manager.RegisterPreference(_pref);
        }

        // Clamped to the declared min and max.
        public float Value => (float)Math.Max(Def.Min, Math.Min(Def.Max, _pref.Value));

        public void Set(float value)
        {
            _pref.Set((float)Math.Max(Def.Min, Math.Min(Def.Max, value)));
            Manager.Save();
        }
    }

    public sealed class StringSetting : Setting
    {
        private readonly PreferenceString _pref;

        internal StringSetting(GroupDef group, SettingDef def, PreferenceManager manager)
            : base(group, def, manager)
        {
            _pref = new PreferenceString(def.Key, (string)def.Default);
            manager.RegisterPreference(_pref);
        }

        // Cut to the declared maxLength.
        public string Value => Cut(_pref.Value);

        public void Set(string value)
        {
            _pref.Set(Cut(value));
            Manager.Save();
        }

        private string Cut(string value)
        {
            value ??= string.Empty;
            return value.Length > Def.MaxLength ? value.Substring(0, Def.MaxLength) : value;
        }
    }
}
