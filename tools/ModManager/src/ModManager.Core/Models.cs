namespace ModManager.Core;

public sealed class ModRequirement
{
    public long Workshop { get; set; }
    public string? Name { get; set; }
}

/// <summary>mods/&lt;Mod&gt;/mod.json</summary>
public sealed class ModJson
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Version { get; set; } = "";
    public bool Dev { get; set; }
    public List<ModRequirement> Requires { get; set; } = [];
    public string? GameVersion { get; set; }
}

public sealed class ReleaseManagerEntry
{
    public string Version { get; set; } = "";
    public string Sha256 { get; set; } = "";
}

public sealed class ReleaseModEntry
{
    public string Id { get; set; } = "";
    public string Folder { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Version { get; set; } = "";
    public bool Dev { get; set; }
    public List<ModRequirement> Requires { get; set; } = [];
    public string Asset { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
}

/// <summary>The release.json asset of a GitHub Release.</summary>
public sealed class ReleaseJson
{
    public string Tag { get; set; } = "";
    public ReleaseManagerEntry? Manager { get; set; }
    public List<ReleaseModEntry> Mods { get; set; } = [];
}

/// <summary>A mod as offered by a channel.</summary>
public sealed record CatalogMod(
    string Id,
    string Folder,
    string Name,
    string? Description,
    SemVer? Version,
    bool Dev,
    IReadOnlyList<ModRequirement> Requires,
    Uri DownloadUrl,
    string? Sha256,
    string? BlobSha,
    string Reference);

public sealed record Catalog(
    ChannelKind Channel,
    string Reference,
    IReadOnlyList<CatalogMod> Mods,
    string? ReleaseNotes,
    ReleaseManagerEntry? Manager,
    Uri? ManagerDownloadUrl);

/// <summary>A mod DLL found in the game's Mods folder (or the manager's disabled folder).</summary>
public sealed record InstalledMod(
    string Folder,
    string DllPath,
    bool Disabled,
    SemVer? Version,
    string? InformationalVersion,
    string Sha256,
    string BlobSha);

public enum ModState
{
    NotInstalled,
    UpToDate,
    UpdateAvailable,
    DiffersFromChannel,
    OlderAvailable,
    Disabled,
    ChangedOutsideManager,
    NotInCatalog,
}

public sealed record ModStatus(ModState State, string Text);

/// <summary>Rules from proposal section 3: Stable compares versions, Development compares git blob SHAs.</summary>
public static class StatusCalculator
{
    public static ModStatus Compute(ChannelKind channel, CatalogMod? remote, InstalledMod? local, InstallRecord? record)
    {
        if (local is null)
        {
            return remote is null
                ? new ModStatus(ModState.NotInCatalog, "not installed")
                : new ModStatus(ModState.NotInstalled, remote.Version is null ? "available" : $"{remote.Version} available");
        }
        if (local.Disabled)
        {
            return new ModStatus(ModState.Disabled, "disabled");
        }
        if (remote is null)
        {
            return new ModStatus(ModState.NotInCatalog, "not in this channel");
        }
        if (record is not null && !Hashing.HashEquals(record.Sha256, local.Sha256))
        {
            return new ModStatus(ModState.ChangedOutsideManager, "changed outside manager");
        }
        if (channel == ChannelKind.Development)
        {
            return Hashing.HashEquals(local.BlobSha, remote.BlobSha)
                ? new ModStatus(ModState.UpToDate, "up to date")
                : new ModStatus(ModState.UpdateAvailable, "newer commit on master");
        }
        if (Hashing.HashEquals(local.Sha256, remote.Sha256))
        {
            return new ModStatus(ModState.UpToDate, "up to date");
        }
        int cmp = SemVer.Compare(remote.Version, local.Version);
        return cmp switch
        {
            > 0 => new ModStatus(ModState.UpdateAvailable, $"{local.Version} -> {remote.Version}"),
            < 0 => new ModStatus(ModState.OlderAvailable, $"Stable is older ({remote.Version})"),
            _ => new ModStatus(ModState.DiffersFromChannel, "differs from Stable"),
        };
    }
}
