using System.Text.RegularExpressions;
using ModManager.Core.Backups;
using ModManager.Core.Channels;

namespace ModManager.Core;

public static partial class ModScanner
{
    /// <summary>Finds every Mods\Folder\Folder.dll in the game folder and in the manager's disabled folder.</summary>
    public static List<InstalledMod> Scan(GameInstall game, ManagerPaths paths)
    {
        List<InstalledMod> result = [];
        ScanDir(game.ModsDir, disabled: false, result);
        ScanDir(paths.DisabledDir, disabled: true, result);
        return result;
    }

    private static void ScanDir(string root, bool disabled, List<InstalledMod> into)
    {
        if (!Directory.Exists(root))
        {
            return;
        }
        foreach (string dir in Directory.GetDirectories(root))
        {
            string folder = Path.GetFileName(dir);
            string dll = Path.Combine(dir, folder + ".dll");
            if (File.Exists(dll))
            {
                into.Add(Describe(folder, dll, disabled));
            }
        }
    }

    public static InstalledMod Describe(string folder, string dllPath, bool disabled)
    {
        byte[] bytes = File.ReadAllBytes(dllPath);
        string? info = null;
        try
        {
            using MemoryStream ms = new(bytes);
            info = PeReader.ReadInformationalVersion(ms);
        }
        catch (BadImageFormatException)
        {
            // Not a managed assembly: no version.
        }
        return new InstalledMod(folder, dllPath, disabled, SemVer.ParseOrNull(info), info, Hashing.Sha256(bytes), Hashing.GitBlobSha(bytes));
    }

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_.-]*$")]
    private static partial Regex SafeName();

    /// <summary>Folder names come from a remote catalog, so they must not be able to escape the Mods folder.</summary>
    public static string RequireSafeFolder(string folder) =>
        SafeName().IsMatch(folder) && !folder.Contains("..", StringComparison.Ordinal)
            ? folder
            : throw new ArgumentException($"Unsafe mod folder name '{folder}'.", nameof(folder));
}

public static class Dependencies
{
    /// <summary>Required Workshop items that are not present in the Steam workshop folder.</summary>
    public static List<ModRequirement> Missing(GameInstall game, IEnumerable<ModRequirement> requires)
    {
        string? ws = game.WorkshopDir;
        return requires.Where(r => ws is null || !Directory.Exists(Path.Combine(ws, r.Workshop.ToString()))).ToList();
    }

    public static string WorkshopUrl(long id) => $"steam://url/CommunityFilePage/{id}";
}

/// <summary>Install, update, uninstall, enable and disable. Every write is blocked while PlateUp runs.</summary>
public sealed class ModInstaller(
    GameInstall game,
    ManagerPaths paths,
    StateStore state,
    IGameProcessCheck process,
    GitHubClient gh,
    BackupService backups,
    Func<DateTimeOffset>? clock = null)
{
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);

    /// <summary>Downloads, verifies, takes an automatic backup, then atomically replaces the mod DLL.</summary>
    public async Task InstallAsync(CatalogMod mod, ChannelKind channel, string? backupReason = null, CancellationToken ct = default)
    {
        RequireNotRunning();
        string folder = ModScanner.RequireSafeFolder(mod.Folder);
        byte[] data = await gh.GetBytesAsync(mod.DownloadUrl, ct).ConfigureAwait(false);
        Verify(mod, channel, data);

        backups.Create(backupReason ?? $"install {mod.Name} {mod.Version}", auto: true, label: null, BackupCategories.All);

        string dir = Path.Combine(game.ModsDir, folder);
        string dll = Path.Combine(dir, folder + ".dll");
        AtomicFile.WriteAllBytes(dll, data);
        DeleteIfExists(Path.Combine(dir, folder + ".pdb"));
        // A reinstall supersedes a disabled copy.
        string disabled = Path.Combine(paths.DisabledDir, folder);
        if (Directory.Exists(disabled))
        {
            Directory.Delete(disabled, recursive: true);
        }
        string sha = Hashing.Sha256(data);
        state.Update(s => s.Mods[mod.Id] = new InstallRecord
        {
            Folder = folder,
            Channel = channel.ToString(),
            Reference = mod.Reference,
            Version = mod.Version?.ToString() ?? "",
            Sha256 = sha,
            InstalledAtUtc = _clock(),
        });
    }

    private static void Verify(CatalogMod mod, ChannelKind channel, byte[] data)
    {
        if (channel == ChannelKind.Stable)
        {
            if (!Hashing.HashEquals(mod.Sha256, Hashing.Sha256(data)))
            {
                throw new InvalidDataException($"{mod.Name}: downloaded file does not match the SHA-256 in release.json.");
            }
        }
        else if (!Hashing.HashEquals(mod.BlobSha, Hashing.GitBlobSha(data)))
        {
            throw new InvalidDataException($"{mod.Name}: downloaded file does not match the git blob SHA of the checked commit.");
        }
    }

    /// <summary>Deletes the mod folder. Preferences and ModData are kept unless <paramref name="removeData"/> is set.</summary>
    public void Uninstall(string modId, string folder, bool removeData)
    {
        RequireNotRunning();
        folder = ModScanner.RequireSafeFolder(folder);
        backups.Create($"uninstall {folder}", auto: true, label: null, BackupCategories.All);
        foreach (string root in new[] { game.ModsDir, paths.DisabledDir })
        {
            string dir = Path.Combine(root, folder);
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        if (removeData)
        {
            RemoveModData(modId);
        }
        state.Update(s => s.Mods.Remove(modId));
    }

    private void RemoveModData(string modId)
    {
        string dataDir = backups.DataDir;
        string own = Path.Combine(dataDir, "ModData", modId);
        if (Directory.Exists(own))
        {
            Directory.Delete(own, recursive: true);
        }
        string prefs = Path.Combine(dataDir, "ModData", "KitchenLib", "Preferences");
        if (Directory.Exists(prefs))
        {
            foreach (string d in Directory.GetDirectories(prefs))
            {
                string name = Path.GetFileName(d);
                if (name == modId || name.StartsWith(modId + ".", StringComparison.Ordinal))
                {
                    Directory.Delete(d, recursive: true);
                }
            }
        }
    }

    public void Disable(string folder)
    {
        RequireNotRunning();
        folder = ModScanner.RequireSafeFolder(folder);
        MoveFolder(Path.Combine(game.ModsDir, folder), Path.Combine(paths.DisabledDir, folder));
    }

    public void Enable(string folder)
    {
        RequireNotRunning();
        folder = ModScanner.RequireSafeFolder(folder);
        MoveFolder(Path.Combine(paths.DisabledDir, folder), Path.Combine(game.ModsDir, folder));
    }

    private static void MoveFolder(string from, string to)
    {
        if (!Directory.Exists(from))
        {
            throw new DirectoryNotFoundException($"{from} does not exist.");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if (Directory.Exists(to))
        {
            Directory.Delete(to, recursive: true);
        }
        try
        {
            Directory.Move(from, to);
        }
        catch (IOException)
        {
            // Different volumes: copy then delete.
            CopyDirectory(from, to);
            Directory.Delete(from, recursive: true);
        }
    }

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from))
        {
            File.Copy(f, Path.Combine(to, Path.GetFileName(f)), overwrite: true);
        }
        foreach (string d in Directory.GetDirectories(from))
        {
            CopyDirectory(d, Path.Combine(to, Path.GetFileName(d)));
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private void RequireNotRunning()
    {
        if (process.IsRunning())
        {
            throw new GameRunningException();
        }
    }
}
