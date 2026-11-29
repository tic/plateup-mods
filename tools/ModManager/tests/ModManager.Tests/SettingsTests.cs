using System.Text.Json.Nodes;
using ModManager.Core;
using ModManager.Core.Settings;

namespace ModManager.Tests;

public class PreferenceFileTests
{
    // Shaped like a real KitchenLib file: values are strings ("True", "2"), each entry has Key/Value/Type.
    private const string Sample = """
        [
          { "Key": "fov", "Value": "2", "Type": "PreferenceInt" },
          { "Key": "invertY", "Value": "True", "Type": "PreferenceBool" },
          { "Key": "fromAnotherVersion", "Value": "0.75", "Type": "PreferenceFloat", "Extra": 5 }
        ]
        """;

    [Fact]
    public void RoundTripKeepsUnknownKeysAndValueFormats()
    {
        using TempDir t = new();
        string path = t.Write("p.plateupsave", Sample);

        PreferenceFile f = PreferenceFile.Load(path);
        Assert.Equal("2", f.GetValue("fov"));
        Assert.Equal("True", f.GetValue("invertY"));
        f.Set("fov", "1", "PreferenceInt");
        f.Save(path);

        PreferenceFile again = PreferenceFile.Load(path);
        Assert.Equal("1", again.GetValue("fov"));
        Assert.Equal("True", again.GetValue("invertY"));
        Assert.Equal("0.75", again.GetValue("fromAnotherVersion"));
        Assert.Equal(["fov", "invertY", "fromAnotherVersion"], again.Keys);
        JsonArray raw = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        Assert.Equal(5, (int)raw[2]!["Extra"]!);
        Assert.All(raw, n => Assert.Equal(System.Text.Json.JsonValueKind.String, n!["Value"]!.GetValueKind()));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void ValuesAreWrittenAsJsonStrings()
    {
        PreferenceFile f = PreferenceFile.Empty();
        f.Set("n", "2", "PreferenceInt");
        f.Set("b", "True", "PreferenceBool");
        JsonArray arr = JsonNode.Parse(f.Serialize())!.AsArray();
        Assert.Equal(System.Text.Json.JsonValueKind.String, arr[0]!["Value"]!.GetValueKind());
        Assert.Equal("True", (string?)arr[1]!["Value"]);
        Assert.Equal("PreferenceBool", (string?)arr[1]!["Type"]);
    }

    [Fact]
    public void RejectsNonArray() => Assert.Throws<InvalidDataException>(() => PreferenceFile.Parse("{}"));
}

public class PreferencesStoreTests
{
    private static SettingsSchema Schema() => SettingsSchema.Parse(Fixture.Text("ModSettings.json"));

    [Fact]
    public void MissingFileGivesDeclaredDefaults()
    {
        using TempDir t = new();
        PreferencesStore store = new(t.Path);
        SettingGroup cam = Schema().Groups[1];
        Dictionary<string, string> v = store.LoadValues(cam);
        Assert.Equal("1", v["fov"]);
        Assert.Equal("2", v["trucks"]);
        Assert.Equal("1", v["gain"]);
        Assert.Equal("-1", v["devOverride"]);
        Assert.Equal("chef", v["nick"]);
        Assert.Equal("False", store.LoadValues(Schema().Groups[0])["firstPerson"]);
        Assert.Equal("True", store.LoadValues(Schema().Groups[0])["marker"]);
    }

    [Fact]
    public void SaveCreatesFileWithAllDefaultsPlusChanges()
    {
        using TempDir t = new();
        PreferencesStore store = new(t.Path);
        SettingGroup cam = Schema().Groups[1];
        store.Save(cam, new Dictionary<string, string> { ["fov"] = "2", ["trucks"] = "4" });

        string path = store.PathFor("tic.testmod.camera");
        Assert.True(File.Exists(path));
        PreferenceFile f = PreferenceFile.Load(path);
        Assert.Equal(cam.Settings.Select(s => s.Key), f.Keys);
        Assert.Equal("2", f.GetValue("fov"));
        Assert.Equal("4", f.GetValue("trucks"));
        Assert.Equal("1", f.GetValue("gain"));
        Assert.Equal("PreferenceInt", f.GetTypeName("fov"));
        Assert.Equal("PreferenceFloat", f.GetTypeName("gain"));
        Assert.Equal("PreferenceString", f.GetTypeName("nick"));
    }

    [Fact]
    public void SaveKeepsUnknownKeysInExistingFile()
    {
        using TempDir t = new();
        PreferencesStore store = new(t.Path);
        string path = store.PathFor("tic.testmod");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """[ { "Key": "legacyThing", "Value": "9", "Type": "PreferenceInt" }, { "Key": "firstPerson", "Value": "True", "Type": "PreferenceBool" } ]""");

        store.Save(Schema().Groups[0], new Dictionary<string, string> { ["firstPerson"] = "False" });

        PreferenceFile f = PreferenceFile.Load(path);
        Assert.Equal("9", f.GetValue("legacyThing"));
        Assert.Equal("False", f.GetValue("firstPerson"));
        Assert.Null(f.GetValue("marker"));
    }

    [Fact]
    public void InvalidValueThrowsAndTouchesNothing()
    {
        using TempDir t = new();
        PreferencesStore store = new(t.Path);
        SettingGroup cam = Schema().Groups[1];
        Assert.Throws<ArgumentException>(() => store.Save(cam, new Dictionary<string, string> { ["trucks"] = "9" }));
        Assert.False(File.Exists(store.PathFor("tic.testmod.camera")));
    }

    [Fact]
    public void ResetRestoresDefaults()
    {
        using TempDir t = new();
        PreferencesStore store = new(t.Path);
        SettingGroup cam = Schema().Groups[1];
        store.Save(cam, new Dictionary<string, string> { ["trucks"] = "4" });
        store.Reset(cam);
        Assert.Equal("2", store.LoadValues(cam)["trucks"]);
    }

    [Fact]
    public void SettingsServiceRefusesWhileGameRuns()
    {
        using TempDir t = new();
        SettingsService svc = new(new PreferencesStore(t.Path), new FakeProcess(running: true));
        Assert.Throws<GameRunningException>(() => svc.Save(Schema().Groups[1], new Dictionary<string, string> { ["trucks"] = "3" }));
    }

    [Fact]
    public void FallbackGroupsListStoredKeysForOldBuilds()
    {
        using TempDir t = new();
        PreferencesStore store = new(t.Path);
        string path = store.PathFor("tic.old.camera");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """[ { "Key": "fov", "Value": "2", "Type": "PreferenceInt" }, { "Key": "invertY", "Value": "True", "Type": "PreferenceBool" } ]""");
        Directory.CreateDirectory(store.PrefsRoot + "/tic.other");

        List<SettingGroup> groups = store.FallbackGroups("tic.old");
        SettingGroup g = Assert.Single(groups);
        Assert.Equal("tic.old.camera", g.PrefsId);
        Assert.Equal(["int", "bool"], g.Settings.Select(s => s.Type));
        Assert.Equal("2", store.LoadValues(g)["fov"]);
        Assert.Equal("True", store.LoadValues(g)["invertY"]);
        store.Save(g, new Dictionary<string, string> { ["fov"] = "5" });
        Assert.Equal("5", PreferenceFile.Load(path).GetValue("fov"));
    }
}

public class SettingsValidatorTests
{
    private static SettingDef Def(string key) =>
        SettingsSchema.Parse(Fixture.Text("ModSettings.json")).Groups.SelectMany(g => g.Settings).Single(s => s.Key == key);

    [Theory]
    [InlineData("fov", "2", true)]
    [InlineData("fov", "3", false)]
    [InlineData("fov", "x", false)]
    [InlineData("firstPerson", "True", true)]
    [InlineData("firstPerson", "true", true)]
    [InlineData("firstPerson", "2", false)]
    [InlineData("trucks", "2", true)]
    [InlineData("trucks", "4", true)]
    [InlineData("trucks", "5", false)]
    [InlineData("trucks", "1", false)]
    [InlineData("trucks", "2.5", false)]
    [InlineData("devOverride", "-1", true)]
    [InlineData("gain", "0.75", true)]
    [InlineData("gain", "0.8", false)]
    [InlineData("gain", "2.25", false)]
    [InlineData("nick", "12345678", true)]
    [InlineData("nick", "123456789", false)]
    public void Validates(string key, string value, bool ok) => Assert.Equal(ok, SettingsValidator.Validate(Def(key), value).Ok);

    [Fact]
    public void NormalizesBoolCase() => Assert.Equal("True", SettingsValidator.Validate(Def("firstPerson"), "true").Normalized);

    [Theory]
    [InlineData("menu", false, false, true)]
    [InlineData("advanced", false, false, false)]
    [InlineData("advanced", true, false, true)]
    [InlineData("dev", true, false, false)]
    [InlineData("dev", false, true, true)]
    public void Visibility(string vis, bool adv, bool dev, bool shown) =>
        Assert.Equal(shown, SettingsValidator.IsVisible(new SettingDef { Visibility = vis }, adv, dev));

    [Fact]
    public void DisplayAppliesChoiceLabelScaleAndUnit()
    {
        Assert.Equal("90", SettingsValidator.Display(Def("fov"), "2"));
        Assert.Equal("1 s", SettingsValidator.Display(Def("popup"), "10"));
        Assert.Equal("2.5 s", SettingsValidator.Display(Def("popup"), "25"));
    }

    [Fact]
    public void SchemaVisibilitySplit()
    {
        List<SettingDef> all = SettingsSchema.Parse(Fixture.Text("ModSettings.json")).Groups.SelectMany(g => g.Settings).ToList();
        Assert.Equal(3, all.Count(s => s.VisibilityKind == SettingVisibility.Menu));
        Assert.Equal(1, all.Count(s => s.VisibilityKind == SettingVisibility.Dev));
        Assert.True(Schema0().Groups[0].RunLocked);
    }

    private static SettingsSchema Schema0() => SettingsSchema.Parse(Fixture.Text("ModSettings.json"));
}
