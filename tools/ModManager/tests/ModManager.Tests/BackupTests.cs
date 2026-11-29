using System.IO.Compression;
using ModManager.Core;
using ModManager.Core.Backups;

namespace ModManager.Tests;

public class BackupTests
{
    private static BackupService Service(FakeWorld w, FakeProcess? p = null, Func<DateTimeOffset>? clock = null) =>
        new(w.BackupDir, w.DataDir, p ?? new FakeProcess(), () => [], () => "26000811", clock);

    private static HashSet<string> Entries(string zip)
    {
        using ZipArchive z = ZipFile.OpenRead(zip);
        return z.Entries.Select(e => e.FullName).ToHashSet();
    }

    [Fact]
    public void ExclusionRules()
    {
        Assert.True(BackupService.IsExcluded("Player.log"));
        Assert.True(BackupService.IsExcluded("Player-prev.log"));
        Assert.True(BackupService.IsExcluded("ModData/TestHarness/state.json"));
        Assert.True(BackupService.IsExcluded("ModData\\TestHarness\\x\\y.json"));
        Assert.False(BackupService.IsExcluded("ModData/tic.arm/timemachine.txt"));
        Assert.False(BackupService.IsExcluded("Progress/hq.json"));
    }

    [Fact]
    public void FullBackupContainsAllCategoriesAndExcludesLogsAndHarness()
    {
        using FakeWorld w = new();
        w.SeedData();
        BackupEntry b = Service(w).Create("manual test", auto: false, "label", BackupCategories.All);

        HashSet<string> e = Entries(b.Path);
        Assert.Contains("backup.json", e);
        Assert.Contains("Progress/hq.json", e);
        Assert.Contains("Full/1/run.json", e);
        Assert.Contains("Full/2/run.json", e);
        Assert.Contains("Profile/p.json", e);
        Assert.Contains("UserData/u.json", e);
        Assert.Contains("ModData/tic.arm/timemachine.txt", e);
        Assert.Contains("steam_autocloud.vdf", e);
        Assert.DoesNotContain("Player.log", e);
        Assert.DoesNotContain("Player-prev.log", e);
        Assert.DoesNotContain(e, n => n.StartsWith("ModData/TestHarness", StringComparison.Ordinal));
        Assert.Equal("manual", b.Meta.Kind);
        Assert.Equal("label", b.Meta.Label);
        Assert.Equal("26000811", b.Meta.GameBuildId);
        Assert.Equal(5, b.Meta.Categories.Count);
    }

    [Fact]
    public void SelectedCategoriesOnly()
    {
        using FakeWorld w = new();
        w.SeedData();
        BackupEntry b = Service(w).Create("m", auto: false, null, [BackupCategory.RunSlots, BackupCategory.Progress]);
        HashSet<string> e = Entries(b.Path);
        Assert.Contains("Full/1/run.json", e);
        Assert.Contains("Progress/hq.json", e);
        Assert.DoesNotContain("Profile/p.json", e);
        Assert.DoesNotContain("ModData/tic.arm/timemachine.txt", e);
        Assert.DoesNotContain("UserData/u.json", e);
    }

    [Fact]
    public void RestoreReplacesWholeCategoryFoldersOnly()
    {
        using FakeWorld w = new();
        w.SeedData();
        BackupService svc = Service(w);
        BackupEntry b = svc.Create("m", auto: false, null, BackupCategories.All);

        // Change things after the backup.
        File.WriteAllText(w.Root.Combine("data", "Full", "1", "run.json"), "changed");
        File.WriteAllText(w.Root.Combine("data", "Full", "3.json"), "new slot file");
        Directory.CreateDirectory(w.Root.Combine("data", "Full", "9"));
        File.WriteAllText(w.Root.Combine("data", "Full", "9", "extra.json"), "extra");
        File.WriteAllText(w.Root.Combine("data", "Progress", "hq.json"), "hq changed");
        File.WriteAllText(w.Root.Combine("data", "steam_autocloud.vdf"), "cloud changed");

        RestoreResult r = svc.Restore(b.Path, [BackupCategory.RunSlots]);

        Assert.Equal([BackupCategory.RunSlots], r.Restored);
        Assert.Equal("slot1", File.ReadAllText(w.Root.Combine("data", "Full", "1", "run.json")));
        Assert.False(File.Exists(w.Root.Combine("data", "Full", "3.json")));
        Assert.False(Directory.Exists(w.Root.Combine("data", "Full", "9")));
        Assert.Equal("hq changed", File.ReadAllText(w.Root.Combine("data", "Progress", "hq.json")));
        Assert.Equal("cloud changed", File.ReadAllText(w.Root.Combine("data", "steam_autocloud.vdf")));
        Assert.NotNull(r.PreRestoreBackup);
        Assert.Contains("restore", BackupService.ReadMeta(r.PreRestoreBackup!)!.Reason);
        Assert.Contains("cloud", r.CloudNote);
    }

    [Fact]
    public void RestoreKeepsTestHarnessData()
    {
        using FakeWorld w = new();
        w.SeedData();
        BackupService svc = Service(w);
        BackupEntry b = svc.Create("m", auto: false, null, BackupCategories.All);
        File.WriteAllText(w.Root.Combine("data", "ModData", "tic.arm", "timemachine.txt"), "changed");

        svc.Restore(b.Path, [BackupCategory.ModData]);

        Assert.Equal("arm1", File.ReadAllText(w.Root.Combine("data", "ModData", "tic.arm", "timemachine.txt")));
        Assert.Equal("harness", File.ReadAllText(w.Root.Combine("data", "ModData", "TestHarness", "state.json")));
    }

    [Fact]
    public void RestoreSetsModifiedTimeToNow()
    {
        using FakeWorld w = new();
        w.SeedData();
        File.SetLastWriteTime(w.Root.Combine("data", "Profile", "p.json"), new DateTime(2020, 1, 1));
        BackupService svc = Service(w);
        BackupEntry b = svc.Create("m", auto: false, null, [BackupCategory.Profiles]);
        svc.Restore(b.Path, [BackupCategory.Profiles]);
        Assert.True(File.GetLastWriteTime(w.Root.Combine("data", "Profile", "p.json")) > DateTime.Now.AddMinutes(-5));
    }

    [Fact]
    public void RestoreSkipsCategoryMissingFromZip()
    {
        using FakeWorld w = new();
        w.SeedData();
        BackupService svc = Service(w);
        BackupEntry b = svc.Create("m", auto: false, null, [BackupCategory.Progress]);
        RestoreResult r = svc.Restore(b.Path, [BackupCategory.Profiles]);
        Assert.Empty(r.Restored);
        Assert.Equal("profile1", File.ReadAllText(w.Root.Combine("data", "Profile", "p.json")));
    }

    [Fact]
    public void RestoreRefusedWhileGameRuns()
    {
        using FakeWorld w = new();
        w.SeedData();
        FakeProcess p = new();
        BackupService svc = Service(w, p);
        BackupEntry b = svc.Create("m", auto: false, null, BackupCategories.All);
        p.Running = true;
        Assert.Throws<GameRunningException>(() => svc.Restore(b.Path, BackupCategories.All));
        // Backups themselves are allowed while the game runs.
        svc.Create("m2", auto: false, null, BackupCategories.All);
    }

    [Fact]
    public void AutoRetentionKeepsNewestTenAndNeverDeletesManual()
    {
        using FakeWorld w = new();
        w.SeedData();
        DateTimeOffset t = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        BackupService svc = Service(w, clock: () => t = t.AddMinutes(1));
        BackupEntry manual = svc.Create("old manual", auto: false, null, [BackupCategory.Profiles]);
        for (int i = 0; i < 14; i++)
        {
            svc.Create($"auto {i}", auto: true, null, [BackupCategory.Profiles]);
        }
        List<BackupEntry> list = svc.List();
        Assert.Equal(10, list.Count(b => b.Meta.Kind == "auto"));
        Assert.Contains(list, b => b.Path == manual.Path);
        Assert.Equal("auto 13", list[0].Meta.Reason);
        Assert.DoesNotContain(list, b => b.Meta.Reason == "auto 3");
        Assert.Contains(list, b => b.Meta.Reason == "auto 4");
    }

    [Fact]
    public void DescribesModDifferences()
    {
        BackupMeta meta = new() { Mods = [new BackupModInfo { Folder = "ChefsEyeView", Version = "0.2.0", Sha256 = "aa" }] };
        List<string> notes = BackupService.DescribeModDifferences(meta,
            [new InstalledMod("ChefsEyeView", "x", false, SemVer.Parse("0.3.0"), "0.3.0", "bb", "cc")]);
        Assert.Equal("taken with ChefsEyeView 0.2.0, you have 0.3.0", Assert.Single(notes));
        Assert.Empty(BackupService.DescribeModDifferences(meta,
            [new InstalledMod("ChefsEyeView", "x", false, SemVer.Parse("0.2.0"), "0.2.0", "aa", "cc")]));
    }
}
