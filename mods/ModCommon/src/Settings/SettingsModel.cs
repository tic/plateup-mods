using System.Collections.Generic;

namespace ModCommon
{
    // The parsed form of a mod's settings.json (see docs/MOD_MANAGER_PROPOSAL.md section 2). The build has already
    // validated the file, so ModSettings.Load only reports what it cannot trust at runtime.
    public sealed class ChoiceDef
    {
        public int Value;
        public string Label;
    }

    public sealed class SettingDef
    {
        public string Key;
        public string Type;
        public string Visibility;
        public string Label;
        public string Description;
        public int Bit = -1;
        public object Default;
        public List<ChoiceDef> Choices;
        public double Min;
        public double Max;
        public double Step = 1;
        public double Scale = 1;
        public string Unit;
        public int MaxLength;

        public bool IsMenu => Visibility == "menu";
    }

    public sealed class GroupDef
    {
        public string Id;
        public string PrefsId;
        public string Title;
        public bool IsFeatures;
        public bool RunLocked;
        public string MenuPage;
        public string MenuInfo;
        public bool MenuCompact;
        public List<SettingDef> Settings = new List<SettingDef>();
    }
}
