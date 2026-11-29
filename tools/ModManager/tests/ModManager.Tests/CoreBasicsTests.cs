using System.Text;
using ModManager.Core;

namespace ModManager.Tests;

public class SemVerTests
{
    [Theory]
    [InlineData("0.2.0", "0.3.0", -1)]
    [InlineData("1.0.0", "0.9.9", 1)]
    [InlineData("1.2.3", "1.2.3", 0)]
    [InlineData("0.2.0+dev.3f9c2a1", "0.2.0", 0)]
    [InlineData("0.2.0+dev.3f9c2a1", "0.2.0+dev.zzz", 0)]
    [InlineData("0.2.0+dev.abc", "0.1.9", 1)]
    [InlineData("1.0.0-alpha", "1.0.0", -1)]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1", -1)]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta", -1)]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11", -1)]
    [InlineData("1.0.0-rc.1", "1.0.0-beta.11", 1)]
    [InlineData("1.10.0", "1.9.0", 1)]
    [InlineData("v1.2.3", "1.2.3", 0)]
    public void Compare(string a, string b, int expectedSign)
    {
        Assert.Equal(expectedSign, Math.Sign(SemVer.Compare(SemVer.Parse(a), SemVer.Parse(b))));
        Assert.Equal(-expectedSign, Math.Sign(SemVer.Compare(SemVer.Parse(b), SemVer.Parse(a))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("a.b.c")]
    [InlineData("1.2.3-")]
    public void RejectsInvalid(string text) => Assert.False(SemVer.TryParse(text, out _));

    [Fact]
    public void KeepsBuildMetadataForDisplayButNotPrecedence()
    {
        SemVer v = SemVer.Parse("0.2.0+dev.3f9c2a1");
        Assert.Equal("dev.3f9c2a1", v.Build);
        Assert.Equal("0.2.0", v.Precedence);
        Assert.Equal("0.2.0+dev.3f9c2a1", v.ToString());
    }

    [Fact]
    public void NullSortsLowest() => Assert.True(SemVer.Compare(null, SemVer.Parse("0.0.1")) < 0);
}

public class HashingTests
{
    // Expected values come from `git hash-object` run on the host for the same bytes.
    [Fact]
    public void GitBlobShaMatchesGitForText() =>
        Assert.Equal("ce013625030ba8dba906f756967f9e9ca394464a", Hashing.GitBlobSha(Encoding.ASCII.GetBytes("hello\n")));

    [Fact]
    public void GitBlobShaMatchesGitForEmpty() =>
        Assert.Equal("e69de29bb2d1d6434b8b29ae775ad8c2e48c5391", Hashing.GitBlobSha([]));

    [Fact]
    public void GitBlobShaMatchesGitForBinaryFixtureFile() =>
        Assert.Equal("2826b7b879fb19b877b2d881ed0a86a99a1bbf0b", Hashing.GitBlobSha(Fixture.Bytes("blob-binary.bin")));

    [Fact]
    public void GitBlobShaMatchesGitForTextFixtureFile() =>
        Assert.Equal("ce013625030ba8dba906f756967f9e9ca394464a", Hashing.GitBlobSha(Fixture.Bytes("blob-text.txt")));

    [Fact]
    public void Sha256OfKnownBytes() =>
        Assert.Equal("5891b5b522d5df086d0ff0b110fbd9d21bb4fc7163af34d08286a2e846f6be03", Hashing.Sha256(Encoding.ASCII.GetBytes("hello\n")));
}

public class PeReaderTests
{
    private static string ThisDll => typeof(PeReaderTests).Assembly.Location;

    [Fact]
    public void ReadsEmbeddedSettingsResourceWithoutLoadingTheAssembly()
    {
        string? text = PeReader.ReadManifestResourceText(ThisDll, Constants.SettingsResourceName);
        Assert.NotNull(text);
        Assert.Equal(Fixture.Text("ModSettings.json"), text);
    }

    [Fact]
    public void MissingResourceReturnsNull() => Assert.Null(PeReader.ReadManifestResource(ThisDll, "Nope.json"));

    [Fact]
    public void ReadsInformationalVersion() => Assert.Equal("0.2.0+dev.abc1234", PeReader.ReadInformationalVersion(ThisDll));

    [Fact]
    public void CoreDllHasNoSettingsResource()
    {
        string core = typeof(SemVer).Assembly.Location;
        Assert.Null(PeReader.ReadManifestResource(core, Constants.SettingsResourceName));
    }

    [Fact]
    public void SchemaReadsFromDll()
    {
        ModManager.Core.Settings.SettingsSchema? schema = ModManager.Core.Settings.SettingsSchema.ReadFromDll(ThisDll);
        Assert.NotNull(schema);
        Assert.Equal(2, schema!.Groups.Count);
        Assert.Equal("tic.testmod.camera", schema.Groups[1].PrefsId);
    }

    [Fact]
    public void ScannerDescribesInstalledDll()
    {
        using FakeWorld w = new();
        Directory.CreateDirectory(w.Game.ModsDir + "/TestMod");
        File.Copy(ThisDll, w.Game.ModsDir + "/TestMod/TestMod.dll");
        Directory.CreateDirectory(w.Paths.DisabledDir + "/Off");
        File.WriteAllText(w.Paths.DisabledDir + "/Off/Off.dll", "not a dll");

        List<InstalledMod> found = ModScanner.Scan(w.Game, w.Paths);
        InstalledMod on = Assert.Single(found, m => m.Folder == "TestMod");
        Assert.False(on.Disabled);
        Assert.Equal("0.2.0+dev.abc1234", on.InformationalVersion);
        Assert.Equal(SemVer.Parse("0.2.0"), on.Version! with { Build = null });
        InstalledMod off = Assert.Single(found, m => m.Folder == "Off");
        Assert.True(off.Disabled);
        Assert.Null(off.Version);
    }
}

public class GameLocatorTests
{
    [Fact]
    public void FindsGameThroughLibraryFoldersAndAppManifest()
    {
        using TempDir t = new();
        string steam = t.Combine("Steam");
        string lib2 = t.Combine("Lib2");
        string vdfLib2 = lib2.Replace("\\", "\\\\");
        t.Write("Steam/steamapps/libraryfolders.vdf",
            "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam.Replace("\\", "\\\\") + "\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"228980\"\t\t\"1\"\n\t\t}\n\t}\n"
            + "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + vdfLib2 + "\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"1599600\"\t\t\"1\"\n\t\t}\n\t}\n}\n");
        t.Write("Lib2/steamapps/appmanifest_1599600.acf",
            "\"AppState\"\n{\n\t\"appid\"\t\t\"1599600\"\n\t\"installdir\"\t\t\"PlateUp\"\n\t\"buildid\"\t\t\"26000811\"\n}\n");
        t.Write("Lib2/steamapps/common/PlateUp/PlateUp/PlateUp.exe", "x");

        GameInstall? g = GameLocator.Locate([steam]);
        Assert.NotNull(g);
        Assert.Equal(t.Combine("Lib2", "steamapps", "common", "PlateUp", "PlateUp"), g!.GameDir);
        Assert.True(g.IsValid);
        Assert.Equal("26000811", GameLocator.ReadBuildId(g));
        Assert.Equal(t.Combine("Lib2", "steamapps", "workshop", "content", "1599600"), g.WorkshopDir);
    }

    [Fact]
    public void ReturnsNullWhenNotInstalled()
    {
        using TempDir t = new();
        Directory.CreateDirectory(t.Combine("Steam", "steamapps"));
        Assert.Null(GameLocator.Locate([t.Combine("Steam")]));
    }

    [Fact]
    public void VdfParsesNestedAndEscapes()
    {
        VdfNode n = VdfNode.Parse("\"a\" { \"b\" \"C:\\\\x\\\\y\" \"c\" { \"d\" \"1\" } }");
        Assert.Equal("C:\\x\\y", n["a"]!["b"]!.Value);
        Assert.Equal("1", n["a"]!["c"]!["d"]!.Value);
    }

    [Fact]
    public void DependenciesReportMissingWorkshopItems()
    {
        using FakeWorld w = new();
        // Game folder is not inside a steamapps tree, so every dependency counts as missing.
        List<ModRequirement> missing = Dependencies.Missing(w.Game, [new ModRequirement { Workshop = 2898069883, Name = "KitchenLib" }]);
        Assert.Single(missing);
        Assert.Equal("steam://url/CommunityFilePage/2898069883", Dependencies.WorkshopUrl(missing[0].Workshop));
    }
}

public class ChangelogTests
{
    private const string Md = "# Changelog\n\n## [Unreleased]\n### Added\n- next\n\n## [0.3.0] - 2026-12-04\n### Added\n- three\n\n## [0.2.0] - 2026-11-01\n- two\n\n## [0.1.0] - 2026-10-01\n- one\n";

    [Fact]
    public void FindsUnreleased() => Assert.Contains("next", ChangelogParser.Unreleased(Md)!.Body);

    [Fact]
    public void BetweenReturnsNewerSectionsNewestFirst()
    {
        List<ChangelogParser.Section> s = ChangelogParser.Between(Md, SemVer.Parse("0.1.0"), SemVer.Parse("0.3.0"));
        Assert.Equal(["0.3.0", "0.2.0"], s.Select(x => x.Name));
    }
}
