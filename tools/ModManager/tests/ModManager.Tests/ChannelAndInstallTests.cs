using System.Net;
using System.Text;
using ModManager.Core;
using ModManager.Core.Backups;
using ModManager.Core.Channels;

namespace ModManager.Tests;

public class StableChannelTests
{
    private static Catalog Load() => StableChannel.Build(Fixture.Text("release_latest.json"), Fixture.Text("release.json"));

    [Fact]
    public void MapsReleaseToCatalog()
    {
        Catalog c = Load();
        Assert.Equal(ChannelKind.Stable, c.Channel);
        Assert.Equal("v2026.12.1", c.Reference);
        Assert.Equal(3, c.Mods.Count); // the entry without a release asset is skipped
        CatalogMod cev = c.Mods.Single(m => m.Id == "tic.chefseyeview");
        Assert.Equal("ChefsEyeView", cev.Folder);
        Assert.Equal(SemVer.Parse("0.3.0"), cev.Version);
        Assert.Equal(2898069883, cev.Requires.Single().Workshop);
        Assert.EndsWith("/v2026.12.1/ChefsEyeView.dll", cev.DownloadUrl.AbsoluteUri);
        Assert.True(c.Mods.Single(m => m.Id == "tic.testharness").Dev);
        Assert.Equal("1.1.0", c.Manager!.Version);
        Assert.EndsWith("PlateUpModManager.exe", c.ManagerDownloadUrl!.AbsoluteUri);
        Assert.Contains("Added", c.ReleaseNotes);
    }

    private static InstalledMod Local(string version, string sha, bool disabled = false) =>
        new("ChefsEyeView", "x", disabled, SemVer.Parse(version), version, sha, "blob");

    private static readonly string RemoteSha = new('1', 64);

    [Fact]
    public void StatusRules()
    {
        CatalogMod remote = Load().Mods.Single(m => m.Id == "tic.chefseyeview");
        ModStatus S(InstalledMod? l, InstallRecord? r = null) => StatusCalculator.Compute(ChannelKind.Stable, remote, l, r);

        Assert.Equal(ModState.NotInstalled, S(null).State);
        Assert.Equal(ModState.UpToDate, S(Local("0.3.0", RemoteSha)).State);
        Assert.Equal(ModState.UpdateAvailable, S(Local("0.2.0", "other")).State);
        Assert.Equal(ModState.UpdateAvailable, S(Local("0.2.0+dev.abc", "other")).State);
        Assert.Equal(ModState.OlderAvailable, S(Local("0.4.0", "other")).State);
        // Same version, different bytes (a +dev build of the released version).
        Assert.Equal(ModState.DiffersFromChannel, S(Local("0.3.0+dev.abc", "other")).State);
        Assert.Equal(ModState.Disabled, S(Local("0.2.0", "other", disabled: true)).State);
    }

    [Fact]
    public void ChangedOutsideManagerWhenRecordShaDiffers()
    {
        CatalogMod remote = Load().Mods.Single(m => m.Id == "tic.chefseyeview");
        InstallRecord rec = new() { Sha256 = "recorded" };
        Assert.Equal(ModState.ChangedOutsideManager, StatusCalculator.Compute(ChannelKind.Stable, remote, Local("0.2.0", "other"), rec).State);
        InstallRecord same = new() { Sha256 = "OTHER" };
        Assert.Equal(ModState.UpdateAvailable, StatusCalculator.Compute(ChannelKind.Stable, remote, Local("0.2.0", "other"), same).State);
    }

    [Fact]
    public async Task LoadAsyncMakesOneApiCallThenDownloadsReleaseJson()
    {
        FakeHandler h = new(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://api.github.com/repos/tic/plateup-mods/releases/latest" => FakeHandler.Text(Fixture.Text("release_latest.json"), "\"e1\""),
            var u when u.EndsWith("/release.json", StringComparison.Ordinal) => FakeHandler.Text(Fixture.Text("release.json")),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        StableChannel ch = new(new GitHubClient(new HttpClient(h), new MemoryEtagStore()));
        Catalog c = await ch.LoadAsync();
        Assert.Equal(3, c.Mods.Count);
        Assert.Single(h.Requests, r => r.StartsWith("https://api.github.com/", StringComparison.Ordinal));
    }
}

public class DevChannelTests
{
    private static Catalog Load() => DevChannel.BuildFromJson(
        "3f9c2a1d5b6e7f8091a2b3c4d5e6f708192a3b4c",
        Fixture.Text("dev_tree.json"),
        new Dictionary<string, string>
        {
            ["ChefsEyeView"] = Fixture.Text("dev_ChefsEyeView_mod.json"),
            ["FoodTruckFrenzy"] = Fixture.Text("dev_FoodTruckFrenzy_mod.json"),
            ["NoDll"] = Fixture.Text("dev_NoDll_mod.json"),
        });

    [Fact]
    public void MapsTreeToCatalogPinnedToCommit()
    {
        Catalog c = Load();
        Assert.Equal(ChannelKind.Development, c.Channel);
        Assert.Equal(2, c.Mods.Count); // NoDll has no bin/NoDll.dll in the tree
        CatalogMod cev = c.Mods.Single(m => m.Folder == "ChefsEyeView");
        Assert.Equal("ce013625030ba8dba906f756967f9e9ca394464a", cev.BlobSha);
        Assert.Equal(
            "https://raw.githubusercontent.com/tic/plateup-mods/3f9c2a1d5b6e7f8091a2b3c4d5e6f708192a3b4c/mods/ChefsEyeView/bin/ChefsEyeView.dll",
            cev.DownloadUrl.AbsoluteUri);
        Assert.Equal(cev.Reference, c.Reference);
    }

    [Fact]
    public void StatusComparesBlobShaNotVersion()
    {
        CatalogMod remote = Load().Mods.Single(m => m.Folder == "ChefsEyeView");
        InstalledMod same = new("ChefsEyeView", "x", false, SemVer.Parse("0.1.0"), "0.1.0", "s", "CE013625030ba8dba906f756967f9e9ca394464a");
        InstalledMod diff = new("ChefsEyeView", "x", false, SemVer.Parse("0.3.0"), "0.3.0", "s", "deadbeef");
        Assert.Equal(ModState.UpToDate, StatusCalculator.Compute(ChannelKind.Development, remote, same, null).State);
        Assert.Equal(ModState.UpdateAvailable, StatusCalculator.Compute(ChannelKind.Development, remote, diff, null).State);
        Assert.Equal(ModState.NotInstalled, StatusCalculator.Compute(ChannelKind.Development, remote, null, null).State);
    }

    [Fact]
    public async Task LoadAsyncUsesTwoApiCallsAndPinsRawDownloadsToCommit()
    {
        FakeHandler h = new(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://api.github.com/repos/tic/plateup-mods/commits/master" => FakeHandler.Text(Fixture.Text("dev_commit.json")),
            var u when u.Contains("/git/trees/3f9c2a1d5b6e7f8091a2b3c4d5e6f708192a3b4c?recursive=1", StringComparison.Ordinal) => FakeHandler.Text(Fixture.Text("dev_tree.json")),
            var u when u.EndsWith("/mods/ChefsEyeView/mod.json", StringComparison.Ordinal) => FakeHandler.Text(Fixture.Text("dev_ChefsEyeView_mod.json")),
            var u when u.EndsWith("/mods/FoodTruckFrenzy/mod.json", StringComparison.Ordinal) => FakeHandler.Text(Fixture.Text("dev_FoodTruckFrenzy_mod.json")),
            var u when u.EndsWith("/mods/NoDll/mod.json", StringComparison.Ordinal) => FakeHandler.Text(Fixture.Text("dev_NoDll_mod.json")),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        DevChannel ch = new(new GitHubClient(new HttpClient(h), new MemoryEtagStore()));
        Catalog c = await ch.LoadAsync();
        Assert.Equal(2, c.Mods.Count);
        Assert.Equal(2, h.Requests.Count(r => r.StartsWith("https://api.github.com/", StringComparison.Ordinal)));
        Assert.All(h.Requests.Where(r => r.StartsWith("https://raw.", StringComparison.Ordinal)), r => Assert.Contains("/3f9c2a1d5b6e7f8091a2b3c4d5e6f708192a3b4c/", r));
    }
}

public class GitHubClientTests
{
    [Fact]
    public async Task SendsIfNoneMatchAndServes304FromCache()
    {
        int calls = 0;
        string? seen = null;
        FakeHandler h = new(req =>
        {
            calls++;
            if (req.Headers.TryGetValues("If-None-Match", out IEnumerable<string>? v))
            {
                seen = v.Single();
                return new HttpResponseMessage(HttpStatusCode.NotModified);
            }
            return FakeHandler.Text("{\"a\":1}", "\"etag1\"");
        });
        GitHubClient gh = new(new HttpClient(h), new MemoryEtagStore());
        Uri u = new("https://api.github.com/x");
        Assert.Equal("{\"a\":1}", await gh.GetStringAsync(u, useEtag: true));
        Assert.Equal("{\"a\":1}", await gh.GetStringAsync(u, useEtag: true));
        Assert.Equal(2, calls);
        Assert.Equal("\"etag1\"", seen);
    }

    [Fact]
    public async Task RateLimitIsReported()
    {
        FakeHandler h = new(_ =>
        {
            HttpResponseMessage r = new(HttpStatusCode.Forbidden);
            r.Headers.Add("X-RateLimit-Remaining", "0");
            r.Headers.Add("X-RateLimit-Reset", "1900000000");
            return r;
        });
        GitHubClient gh = new(new HttpClient(h), new MemoryEtagStore());
        GitHubRateLimitException ex = await Assert.ThrowsAsync<GitHubRateLimitException>(() => gh.GetStringAsync(new Uri("https://api.github.com/x"), true));
        Assert.NotNull(ex.ResetsAt);
    }

    [Fact]
    public void FileEtagStorePersists()
    {
        using TempDir t = new();
        string p = t.Combine("etag.json");
        new FileEtagStore(p).Set("u", new EtagEntry("\"e\"", "body"));
        EtagEntry? got = new FileEtagStore(p).Get("u");
        Assert.Equal("body", got!.Body);
    }
}

public class InstallerTests
{
    private static readonly byte[] DllBytes = Encoding.ASCII.GetBytes("pretend this is a mod dll");

    private sealed class Rig : IDisposable
    {
        public FakeWorld World { get; } = new();
        public FakeProcess Process { get; } = new();
        public StateStore State { get; }
        public ModInstaller Installer { get; }
        public FakeHandler Handler { get; }

        public Rig(byte[]? served = null)
        {
            Handler = new FakeHandler(_ => FakeHandler.Bytes(served ?? DllBytes));
            State = new StateStore(World.Paths.StatePath);
            BackupService backups = new(World.BackupDir, World.DataDir, Process, () => ModScanner.Scan(World.Game, World.Paths));
            Installer = new ModInstaller(World.Game, World.Paths, State, Process, new GitHubClient(new HttpClient(Handler), new MemoryEtagStore()), backups);
            World.SeedData();
        }

        public CatalogMod Stable(string? sha = null) => new("tic.cev", "ChefsEyeView", "Chef's Eye View", null, SemVer.Parse("0.3.0"), false, [],
            new Uri("https://example.test/ChefsEyeView.dll"), sha ?? Hashing.Sha256(DllBytes), null, "v1");

        public string Dll => Path.Combine(World.Game.ModsDir, "ChefsEyeView", "ChefsEyeView.dll");

        public void Dispose() => World.Dispose();
    }

    [Fact]
    public async Task InstallVerifiesBacksUpWritesAndRecords()
    {
        using Rig r = new();
        Directory.CreateDirectory(Path.GetDirectoryName(r.Dll)!);
        File.WriteAllText(Path.ChangeExtension(r.Dll, ".pdb"), "stale");

        await r.Installer.InstallAsync(r.Stable(), ChannelKind.Stable);

        Assert.Equal(DllBytes, File.ReadAllBytes(r.Dll));
        Assert.False(File.Exists(Path.ChangeExtension(r.Dll, ".pdb")));
        InstallRecord rec = r.State.Get("tic.cev")!;
        Assert.Equal(Hashing.Sha256(DllBytes), rec.Sha256);
        Assert.Equal("Stable", rec.Channel);
        Assert.Equal("v1", rec.Reference);
        BackupEntry auto = Assert.Single(new BackupService(r.World.BackupDir, r.World.DataDir, r.Process).List());
        Assert.Equal("auto", auto.Meta.Kind);
        Assert.Contains("install", auto.Meta.Reason);
    }

    [Fact]
    public async Task BadShaIsRejectedWithoutTouchingTheGameFolder()
    {
        using Rig r = new();
        await Assert.ThrowsAsync<InvalidDataException>(() => r.Installer.InstallAsync(r.Stable(sha: new string('0', 64)), ChannelKind.Stable));
        Assert.False(File.Exists(r.Dll));
        Assert.Null(r.State.Get("tic.cev"));
    }

    [Fact]
    public async Task DevInstallChecksGitBlobSha()
    {
        using Rig r = new();
        CatalogMod dev = r.Stable() with { Sha256 = null, BlobSha = Hashing.GitBlobSha(DllBytes) };
        await r.Installer.InstallAsync(dev, ChannelKind.Development);
        Assert.True(File.Exists(r.Dll));
        await Assert.ThrowsAsync<InvalidDataException>(() => r.Installer.InstallAsync(dev with { BlobSha = "00" }, ChannelKind.Development));
    }

    [Fact]
    public async Task RefusesWhileGameRuns()
    {
        using Rig r = new();
        r.Process.Running = true;
        await Assert.ThrowsAsync<GameRunningException>(() => r.Installer.InstallAsync(r.Stable(), ChannelKind.Stable));
        Assert.Throws<GameRunningException>(() => r.Installer.Disable("ChefsEyeView"));
        Assert.Throws<GameRunningException>(() => r.Installer.Uninstall("tic.cev", "ChefsEyeView", false));
    }

    [Fact]
    public async Task DisableAndEnableMoveTheFolderOutsideTheGameFolder()
    {
        using Rig r = new();
        await r.Installer.InstallAsync(r.Stable(), ChannelKind.Stable);

        r.Installer.Disable("ChefsEyeView");
        Assert.False(File.Exists(r.Dll));
        Assert.True(File.Exists(Path.Combine(r.World.Paths.DisabledDir, "ChefsEyeView", "ChefsEyeView.dll")));
        Assert.True(ModScanner.Scan(r.World.Game, r.World.Paths).Single().Disabled);

        r.Installer.Enable("ChefsEyeView");
        Assert.True(File.Exists(r.Dll));
        Assert.False(ModScanner.Scan(r.World.Game, r.World.Paths).Single().Disabled);
    }

    [Fact]
    public async Task UninstallKeepsDataUnlessAskedToRemoveIt()
    {
        using Rig r = new();
        string modData = r.World.Root.Combine("data", "ModData", "tic.cev", "x.txt");
        string prefs = r.World.Root.Combine("data", "ModData", "KitchenLib", "Preferences", "tic.cev.camera", "tic.cev.camera.plateupsave");
        Directory.CreateDirectory(Path.GetDirectoryName(modData)!);
        File.WriteAllText(modData, "d");
        Directory.CreateDirectory(Path.GetDirectoryName(prefs)!);
        File.WriteAllText(prefs, "[]");

        await r.Installer.InstallAsync(r.Stable(), ChannelKind.Stable);
        r.Installer.Uninstall("tic.cev", "ChefsEyeView", removeData: false);
        Assert.False(Directory.Exists(Path.GetDirectoryName(r.Dll)));
        Assert.True(File.Exists(modData));
        Assert.True(File.Exists(prefs));
        Assert.Null(r.State.Get("tic.cev"));

        await r.Installer.InstallAsync(r.Stable(), ChannelKind.Stable);
        r.Installer.Uninstall("tic.cev", "ChefsEyeView", removeData: true);
        Assert.False(File.Exists(modData));
        Assert.False(File.Exists(prefs));
        Assert.True(File.Exists(r.World.Root.Combine("data", "ModData", "tic.arm", "timemachine.txt")));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../evil")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("")]
    public async Task UnsafeFolderNamesAreRejected(string folder)
    {
        using Rig r = new();
        await Assert.ThrowsAsync<ArgumentException>(() => r.Installer.InstallAsync(r.Stable() with { Folder = folder }, ChannelKind.Stable));
    }

    [Fact]
    public async Task ChangedOutsideManagerIsDetectedAfterInstall()
    {
        using Rig r = new();
        await r.Installer.InstallAsync(r.Stable(), ChannelKind.Stable);
        File.WriteAllText(r.Dll, "deployed by build.sh");
        InstalledMod local = ModScanner.Describe("ChefsEyeView", r.Dll, false);
        ModStatus s = StatusCalculator.Compute(ChannelKind.Stable, r.Stable(), local, r.State.Get("tic.cev"));
        Assert.Equal(ModState.ChangedOutsideManager, s.State);
    }
}

public class SelfUpdateTests
{
    private static Catalog CatalogWith(string version, string sha) =>
        new(ChannelKind.Stable, "v1", [], null, new ReleaseManagerEntry { Version = version, Sha256 = sha }, new Uri("https://example.test/PlateUpModManager.exe"));

    [Theory]
    [InlineData("1.1.0", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.0.0", "1.0.1", false)]
    [InlineData("1.0.1", "1.0.0+abc123", true)]
    [InlineData("1.0.0", "1.0.0+abc123", false)]
    public void ChecksSemverIgnoringBuildMetadata(string latest, string current, bool update) =>
        Assert.Equal(update, SelfUpdater.Check(CatalogWith(latest, "aa"), SemVer.Parse(current)) is not null);

    [Fact]
    public void NoManagerEntryMeansNoUpdate() =>
        Assert.Null(SelfUpdater.Check(new Catalog(ChannelKind.Stable, "v1", [], null, null, null), SemVer.Parse("1.0.0")));

    [Fact]
    public void SwapRenamesRunningExeAndCleanupRemovesOld()
    {
        using TempDir t = new();
        string exe = t.Write("PlateUpModManager.exe", "old version");
        byte[] fresh = Encoding.ASCII.GetBytes("new version");

        string started = SelfUpdater.Apply(fresh, Hashing.Sha256(fresh).ToUpperInvariant(), exe);

        Assert.Equal(exe, started);
        Assert.Equal("new version", File.ReadAllText(exe));
        Assert.Equal("old version", File.ReadAllText(t.Combine("PlateUpModManager.old.exe")));
        Assert.False(File.Exists(t.Combine("PlateUpModManager.new")));

        SelfUpdater.CleanupOld(exe);
        Assert.False(File.Exists(t.Combine("PlateUpModManager.old.exe")));
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public void ShaMismatchChangesNothing()
    {
        using TempDir t = new();
        string exe = t.Write("PlateUpModManager.exe", "old version");
        Assert.Throws<InvalidDataException>(() => SelfUpdater.Apply(Encoding.ASCII.GetBytes("evil"), new string('0', 64), exe));
        Assert.Equal("old version", File.ReadAllText(exe));
        Assert.False(File.Exists(t.Combine("PlateUpModManager.old.exe")));
    }

    [Fact]
    public async Task ApplyAsyncDownloadsVerifiesAndSwaps()
    {
        using TempDir t = new();
        string exe = t.Write("PlateUpModManager.exe", "old");
        byte[] fresh = Encoding.ASCII.GetBytes("fresh exe");
        SelfUpdater up = new(new GitHubClient(new HttpClient(new FakeHandler(_ => FakeHandler.Bytes(fresh))), new MemoryEtagStore()));
        SelfUpdateInfo? info = SelfUpdater.Check(CatalogWith("2.0.0", Hashing.Sha256(fresh)), SemVer.Parse("1.0.0"));
        await up.ApplyAsync(info!, exe);
        Assert.Equal("fresh exe", File.ReadAllText(exe));
    }
}

public class OptionsAndStateTests
{
    [Fact]
    public void OptionsRoundTripAndDefaults()
    {
        using TempDir t = new();
        OptionsStore store = new(t.Combine("options.json"));
        ManagerOptions d = store.Load();
        Assert.Equal(ChannelKind.Stable, d.Channel);
        Assert.True(d.CheckForUpdatesOnStartup);
        Assert.False(d.ShowDevMods);
        d.Channel = ChannelKind.Development;
        d.GameFolder = "X:/game";
        store.Save(d);
        ManagerOptions back = store.Load();
        Assert.Equal(ChannelKind.Development, back.Channel);
        Assert.Equal("X:/game", back.GameFolder);
    }
}
