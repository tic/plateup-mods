using System.Diagnostics;
using System.Text.Json;

namespace ModManager.Core;

public static class AtomicFile
{
    /// <summary>Writes to a temp file next to the target, then renames over it.</summary>
    public static void WriteAllBytes(string path, byte[] data)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, data);
        File.Move(tmp, path, overwrite: true);
    }

    public static void WriteAllText(string path, string text) => WriteAllBytes(path, new System.Text.UTF8Encoding(false).GetBytes(text));
}

/// <summary>The manager's own data folder (%LOCALAPPDATA%\PlateUpModManager by default).</summary>
public sealed record ManagerPaths(string DataDir)
{
    public string StatePath => Path.Combine(DataDir, "state.json");
    public string OptionsPath => Path.Combine(DataDir, "options.json");
    public string EtagCachePath => Path.Combine(DataDir, "etag-cache.json");
    public string DisabledDir => Path.Combine(DataDir, "disabled");

    public static ManagerPaths Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlateUpModManager"));

    public static string DefaultBackupDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "PlateUp Mod Manager", "Backups");
}

public sealed class ManagerOptions
{
    public ChannelKind Channel { get; set; } = ChannelKind.Stable;
    public string? GameFolder { get; set; }
    public string? BackupFolder { get; set; }
    public bool ShowDevMods { get; set; }
    public bool ShowDevSettings { get; set; }
    public bool ShowAdvancedSettings { get; set; }
    public bool CheckForUpdatesOnStartup { get; set; } = true;
}

public sealed class OptionsStore(string path)
{
    private static readonly JsonSerializerOptions Opts = new(Constants.Json)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public ManagerOptions Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<ManagerOptions>(File.ReadAllText(path), Opts) ?? new() : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public void Save(ManagerOptions options) => AtomicFile.WriteAllText(path, JsonSerializer.Serialize(options, Opts));
}

/// <summary>What the manager last installed for a mod. Used for "changed outside manager" detection.</summary>
public sealed class InstallRecord
{
    public string Folder { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Version { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public DateTimeOffset InstalledAtUtc { get; set; }
}

/// <summary>A mod seen in a catalog before, remembered so the Settings tab can name it while offline.</summary>
public sealed class KnownMod
{
    public string Id { get; set; } = "";
    public string Folder { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Dev { get; set; }
}

public sealed class StateFile
{
    public Dictionary<string, InstallRecord> Mods { get; set; } = [];
    public List<KnownMod> Known { get; set; } = [];
}

public sealed class StateStore(string path)
{
    public StateFile Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<StateFile>(File.ReadAllText(path), Constants.Json) ?? new() : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public void Save(StateFile state) => AtomicFile.WriteAllText(path, JsonSerializer.Serialize(state, Constants.Json));

    public InstallRecord? Get(string modId) => Load().Mods.GetValueOrDefault(modId);

    public void Update(Action<StateFile> change)
    {
        StateFile s = Load();
        change(s);
        Save(s);
    }
}

public interface IGameProcessCheck
{
    bool IsRunning();
}

public sealed class SystemGameProcessCheck : IGameProcessCheck
{
    public bool IsRunning()
    {
        Process[] procs = Process.GetProcessesByName("PlateUp");
        try
        {
            return procs.Length > 0;
        }
        finally
        {
            foreach (Process p in procs)
            {
                p.Dispose();
            }
        }
    }
}
