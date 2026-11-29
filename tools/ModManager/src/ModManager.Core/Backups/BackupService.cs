using System.IO.Compression;
using System.Text.Json;

namespace ModManager.Core.Backups;

public enum BackupCategory
{
    Progress,
    RunSlots,
    Profiles,
    ModData,
    UserData,
}

public static class BackupCategories
{
    public static readonly IReadOnlyList<BackupCategory> All = Enum.GetValues<BackupCategory>();

    /// <summary>Folder under the game data directory.</summary>
    public static string Folder(BackupCategory c) => c switch
    {
        BackupCategory.Progress => "Progress",
        BackupCategory.RunSlots => "Full",
        BackupCategory.Profiles => "Profile",
        BackupCategory.ModData => "ModData",
        BackupCategory.UserData => "UserData",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    public static string Display(BackupCategory c) => c switch
    {
        BackupCategory.Progress => "HQ & progress",
        BackupCategory.RunSlots => "Run slots",
        BackupCategory.Profiles => "Profiles",
        BackupCategory.ModData => "Mod settings & data",
        BackupCategory.UserData => "UserData",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };
}

public sealed class BackupModInfo
{
    public string Folder { get; set; } = "";
    public string? Version { get; set; }
    public string Sha256 { get; set; } = "";
}

/// <summary>backup.json inside each zip.</summary>
public sealed class BackupMeta
{
    public DateTimeOffset Time { get; set; }
    /// <summary>"manual" or "auto".</summary>
    public string Kind { get; set; } = "manual";
    public string Reason { get; set; } = "";
    public string? Label { get; set; }
    public List<string> Categories { get; set; } = [];
    public string? GameBuildId { get; set; }
    public List<BackupModInfo> Mods { get; set; } = [];
}

public sealed record BackupEntry(string Path, BackupMeta Meta, long SizeBytes);

public sealed record RestoreResult(List<BackupCategory> Restored, string? PreRestoreBackup, string CloudNote);

/// <summary>Zip backups of the PlateUp data folder with selective restore.</summary>
public sealed class BackupService(
    string backupDir,
    string dataDir,
    IGameProcessCheck process,
    Func<IEnumerable<InstalledMod>>? installedMods = null,
    Func<string?>? gameBuildId = null,
    Func<DateTimeOffset>? clock = null)
{
    public const string MetaEntry = "backup.json";
    public const string AutoCloudFile = "steam_autocloud.vdf";
    public const string CloudNote = "If Steam asks about a cloud conflict, choose the local files.";

    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);

    public string DataDir => dataDir;

    public string BackupDir => backupDir;

    /// <summary>Files that are never backed up: Player*.log and ModData\TestHarness.</summary>
    public static bool IsExcluded(string relativePath)
    {
        string p = relativePath.Replace('\\', '/').TrimStart('/');
        string name = p[(p.LastIndexOf('/') + 1)..];
        if (name.StartsWith("Player", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return p.StartsWith("ModData/TestHarness/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(p, "ModData/TestHarness", StringComparison.OrdinalIgnoreCase);
    }

    public BackupEntry Create(string reason, bool auto, string? label, IEnumerable<BackupCategory> categories)
    {
        List<BackupCategory> cats = categories.Distinct().ToList();
        Directory.CreateDirectory(backupDir);
        DateTimeOffset now = _clock();
        string baseName = $"{now.ToLocalTime():yyyyMMdd-HHmmss}-{(auto ? "auto" : "manual")}";
        string path = Path.Combine(backupDir, baseName + ".zip");
        for (int i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(backupDir, $"{baseName}-{i}.zip");
        }

        BackupMeta meta = new()
        {
            Time = now,
            Kind = auto ? "auto" : "manual",
            Reason = reason,
            Label = label,
            Categories = cats.Select(c => c.ToString()).ToList(),
            GameBuildId = gameBuildId?.Invoke(),
            Mods = (installedMods?.Invoke() ?? []).Where(m => !m.Disabled).Select(m => new BackupModInfo
            {
                Folder = m.Folder,
                Version = m.InformationalVersion,
                Sha256 = m.Sha256,
            }).ToList(),
        };

        string tmp = path + ".tmp";
        using (FileStream fs = new(tmp, FileMode.Create, FileAccess.Write))
        using (ZipArchive zip = new(fs, ZipArchiveMode.Create))
        {
            ZipArchiveEntry metaEntry = zip.CreateEntry(MetaEntry, CompressionLevel.Optimal);
            using (StreamWriter w = new(metaEntry.Open()))
            {
                w.Write(JsonSerializer.Serialize(meta, Constants.Json));
            }
            foreach (BackupCategory c in cats)
            {
                AddTree(zip, BackupCategories.Folder(c));
            }
            string cloud = Path.Combine(dataDir, AutoCloudFile);
            if (File.Exists(cloud))
            {
                AddFile(zip, cloud, AutoCloudFile);
            }
        }
        File.Move(tmp, path);
        if (auto)
        {
            ApplyRetention();
        }
        return new BackupEntry(path, meta, new FileInfo(path).Length);
    }

    private void AddTree(ZipArchive zip, string folder)
    {
        string root = Path.Combine(dataDir, folder);
        if (!Directory.Exists(root))
        {
            return;
        }
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(dataDir, file).Replace('\\', '/');
            if (!IsExcluded(rel))
            {
                AddFile(zip, file, rel);
            }
        }
    }

    private static void AddFile(ZipArchive zip, string file, string entryName)
    {
        ZipArchiveEntry e = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        e.LastWriteTime = new DateTimeOffset(File.GetLastWriteTime(file));
        using Stream dest = e.Open();
        // The game may have the file open: allow shared access (backups are allowed while it runs).
        using FileStream src = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        src.CopyTo(dest);
    }

    public List<BackupEntry> List()
    {
        List<BackupEntry> result = [];
        if (!Directory.Exists(backupDir))
        {
            return result;
        }
        foreach (string zipPath in Directory.GetFiles(backupDir, "*.zip"))
        {
            BackupMeta? meta = ReadMeta(zipPath);
            if (meta is not null)
            {
                result.Add(new BackupEntry(zipPath, meta, new FileInfo(zipPath).Length));
            }
        }
        return result.OrderByDescending(b => b.Meta.Time).ToList();
    }

    public static BackupMeta? ReadMeta(string zipPath)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(zipPath);
            ZipArchiveEntry? e = zip.GetEntry(MetaEntry);
            if (e is null)
            {
                return null;
            }
            using StreamReader r = new(e.Open());
            return JsonSerializer.Deserialize<BackupMeta>(r.ReadToEnd(), Constants.Json);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
        {
            return null;
        }
    }

    /// <summary>Keeps the newest <paramref name="keep"/> automatic backups. Manual backups are never deleted.</summary>
    public void ApplyRetention(int keep = Constants.AutoBackupRetention)
    {
        foreach (BackupEntry old in List().Where(b => b.Meta.Kind == "auto").Skip(keep))
        {
            File.Delete(old.Path);
        }
    }

    /// <summary>
    /// Replaces each chosen category folder completely with the zip's contents. Takes an automatic backup first.
    /// A chosen category the zip does not contain is left untouched. steam_autocloud.vdf is never restored.
    /// </summary>
    public RestoreResult Restore(string zipPath, IEnumerable<BackupCategory> categories)
    {
        if (process.IsRunning())
        {
            throw new GameRunningException();
        }
        BackupMeta meta = ReadMeta(zipPath) ?? throw new InvalidDataException("Not a PlateUp Mod Manager backup.");
        BackupEntry pre = Create("restore", auto: true, label: null, BackupCategories.All);
        DateTime now = _clock().LocalDateTime;
        List<BackupCategory> restored = [];
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        string fullData = Path.GetFullPath(dataDir) + Path.DirectorySeparatorChar;
        foreach (BackupCategory c in categories.Distinct())
        {
            string folder = BackupCategories.Folder(c);
            string prefix = folder + "/";
            List<ZipArchiveEntry> entries = zip.Entries
                .Where(e => e.FullName.StartsWith(prefix, StringComparison.Ordinal) && !e.FullName.EndsWith('/') && !IsExcluded(e.FullName))
                .ToList();
            if (!meta.Categories.Contains(c.ToString()) && entries.Count == 0)
            {
                continue;
            }
            ClearCategory(folder);
            foreach (ZipArchiveEntry e in entries)
            {
                string dest = Path.GetFullPath(Path.Combine(dataDir, e.FullName));
                if (!dest.StartsWith(fullData, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Backup entry escapes the data folder: {e.FullName}");
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                e.ExtractToFile(dest, overwrite: true);
                // Steam Auto-Cloud syncs by modified time: make the restored files the newest.
                File.SetLastWriteTime(dest, now);
            }
            restored.Add(c);
        }
        return new RestoreResult(restored, pre.Path, CloudNote);
    }

    /// <summary>Removes everything in a category folder except excluded paths (ModData\TestHarness).</summary>
    private void ClearCategory(string folder)
    {
        string root = Path.Combine(dataDir, folder);
        if (!Directory.Exists(root))
        {
            return;
        }
        foreach (string f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList())
        {
            if (!IsExcluded(Path.GetRelativePath(dataDir, f)))
            {
                File.Delete(f);
            }
        }
        foreach (string d in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).ToList())
        {
            if (!Directory.EnumerateFileSystemEntries(d).Any())
            {
                Directory.Delete(d);
            }
        }
    }

    /// <summary>Human-readable notes comparing the mods a backup was taken with to the installed ones. Informational only.</summary>
    public static List<string> DescribeModDifferences(BackupMeta meta, IEnumerable<InstalledMod> installed)
    {
        List<string> notes = [];
        Dictionary<string, InstalledMod> byFolder = installed.Where(m => !m.Disabled).ToDictionary(m => m.Folder);
        foreach (BackupModInfo m in meta.Mods)
        {
            if (!byFolder.TryGetValue(m.Folder, out InstalledMod? now))
            {
                notes.Add($"taken with {m.Folder} {m.Version}, which is not installed now");
            }
            else if (now.Sha256 != m.Sha256)
            {
                notes.Add($"taken with {m.Folder} {m.Version}, you have {now.InformationalVersion}");
            }
        }
        return notes;
    }
}
