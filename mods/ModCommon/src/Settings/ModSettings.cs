using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using KitchenLib.Preferences;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using UnityEngine;

namespace ModCommon
{
    // A mod's settings, read from the settings.json that the build embeds as the manifest resource "ModSettings.json".
    // Every KitchenLib preference a mod has is created here, one PreferenceManager per group, so nothing can be
    // registered without being declared. See docs/MOD_MANAGER_PROPOSAL.md section 2 and ../../README.md.
    public sealed class ModSettings
    {
        public const string ResourceName = "ModSettings.json";

        private readonly Dictionary<string, Setting> _settings = new Dictionary<string, Setting>();
        private readonly List<GroupDef> _groups = new List<GroupDef>();
        private FeatureSet _features;

        private ModSettings(string modName)
        {
            ModName = modName;
        }

        // Short name used in log lines, for example "CEV" (logged as "[CEV] settings: ...").
        public string ModName { get; }
        public IReadOnlyList<GroupDef> Groups => _groups;

        // Reads the embedded settings.json, creates a PreferenceManager per group with the declared defaults, and loads
        // and saves each. Logs and rethrows when the resource is missing or unusable.
        public static ModSettings Load(Assembly assembly, string modName)
        {
            ModSettings result = new ModSettings(modName);
            try
            {
                result.Read(assembly);
            }
            catch (Exception e)
            {
                Debug.LogError($"[{modName}] settings: could not load {ResourceName} from {assembly.GetName().Name}: {e}");
                throw;
            }
            return result;
        }

        // The mod's FeatureSet (the group with kind "features").
        public FeatureSet Features => _features ?? throw Fail("this mod's settings.json has no features group");

        public BoolSetting Bool(string path) => Find<BoolSetting>(path, "bool");

        public ChoiceSetting Choice(string path) => Find<ChoiceSetting>(path, "choice");

        public IntSetting Int(string path) => Find<IntSetting>(path, "int");

        public FloatSetting Float(string path) => Find<FloatSetting>(path, "float");

        public StringSetting String(string path) => Find<StringSetting>(path, "string");

        // Builds the in-game pages (main menu and pause menu) from the "menu" settings, one page per menuPage. A mod
        // with a run lock uses the generic overload so a run-locked features page can show what is locked in.
        public void RegisterMenus() => SettingsPages.Register(this, null);

        public void RegisterMenus<TLock>() where TLock : struct, IComponentData, IFeatureLock =>
            SettingsPages.Register(this, em => FeatureLocks<TLock>.TryGet(em, out TLock l) ? l.Bits : (uint?)null);

        internal FeatureSet FeaturesOrNull => _features;

        internal Setting SettingAt(string path) => _settings[path];

        private T Find<T>(string path, string typeName) where T : Setting
        {
            if (!_settings.TryGetValue(path, out Setting setting))
            {
                throw Fail($"no setting \"{path}\" in settings.json");
            }
            if (setting is not T typed)
            {
                throw Fail($"setting \"{path}\" is declared as {setting.Def.Type}, not {typeName}");
            }
            return typed;
        }

        private Exception Fail(string message)
        {
            string text = $"[{ModName}] settings: {message}";
            Debug.LogError(text);
            return new InvalidOperationException(text);
        }

        private void Read(Assembly assembly)
        {
            using Stream stream = assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"the assembly has no embedded resource {ResourceName}");
            using StreamReader reader = new StreamReader(stream);
            JObject root = JObject.Parse(reader.ReadToEnd());
            foreach (JToken groupToken in (JArray)root["groups"])
            {
                GroupDef group = ParseGroup((JObject)groupToken);
                _groups.Add(group);
                PreferenceManager manager = new PreferenceManager(group.PrefsId);
                List<Feature> features = group.IsFeatures ? new List<Feature>() : null;
                foreach (SettingDef def in group.Settings)
                {
                    Setting setting = Create(group, def, manager);
                    _settings.Add(setting.Path, setting);
                    features?.Add(new Feature
                    {
                        Key = def.Key,
                        Name = def.Label,
                        Description = def.Description,
                        DefaultOn = (bool)def.Default,
                        Bit = def.Bit,
                        Setting = (BoolSetting)setting,
                    });
                }
                manager.Load();
                manager.Save();
                if (features != null)
                {
                    _features = new FeatureSet(ModName, features);
                }
            }
        }

        private static Setting Create(GroupDef group, SettingDef def, PreferenceManager manager)
        {
            switch (def.Type)
            {
                case "bool":
                    return new BoolSetting(group, def, manager);
                case "choice":
                    return new ChoiceSetting(group, def, manager);
                case "int":
                    return new IntSetting(group, def, manager);
                case "float":
                    return new FloatSetting(group, def, manager);
                case "string":
                    return new StringSetting(group, def, manager);
                default:
                    throw new InvalidOperationException($"{group.Id}.{def.Key}: unknown type \"{def.Type}\"");
            }
        }

        private static GroupDef ParseGroup(JObject o)
        {
            GroupDef group = new GroupDef
            {
                Id = (string)o["id"],
                PrefsId = (string)o["prefsId"],
                Title = (string)o["title"],
                IsFeatures = (string)o["kind"] == "features",
                RunLocked = (bool?)o["runLocked"] ?? false,
                MenuPage = (string)o["menuPage"],
                MenuInfo = (string)o["menuInfo"],
                MenuCompact = (bool?)o["menuCompact"] ?? false,
            };
            foreach (JToken t in (JArray)o["settings"])
            {
                group.Settings.Add(ParseSetting((JObject)t));
            }
            return group;
        }

        private static SettingDef ParseSetting(JObject o)
        {
            SettingDef def = new SettingDef
            {
                Key = (string)o["key"],
                Type = (string)o["type"],
                Visibility = (string)o["visibility"],
                Label = (string)o["label"],
                Description = (string)o["description"],
                Bit = (int?)o["bit"] ?? -1,
                Min = (double?)o["min"] ?? 0,
                Max = (double?)o["max"] ?? 0,
                Step = (double?)o["step"] ?? 1,
                Scale = (double?)o["scale"] ?? 1,
                Unit = (string)o["unit"],
                MaxLength = (int?)o["maxLength"] ?? 0,
            };
            JToken d = o["default"];
            switch (def.Type)
            {
                case "bool":
                    def.Default = (bool)d;
                    break;
                case "string":
                    def.Default = (string)d;
                    break;
                case "float":
                    def.Default = (float)d;
                    break;
                default:
                    def.Default = (int)d;
                    break;
            }
            if (def.Type == "choice")
            {
                def.Choices = new List<ChoiceDef>();
                foreach (JToken c in (JArray)o["choices"])
                {
                    def.Choices.Add(new ChoiceDef { Value = (int)c["value"], Label = (string)c["label"] });
                }
            }
            return def;
        }
    }
}
