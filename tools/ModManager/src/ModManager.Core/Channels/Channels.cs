using System.Text.Json;
using System.Text.RegularExpressions;

namespace ModManager.Core.Channels;

internal sealed class GhAsset
{
    public string Name { get; set; } = "";
    public string BrowserDownloadUrl { get; set; } = "";
}

internal sealed class GhRelease
{
    public string TagName { get; set; } = "";
    public string? Body { get; set; }
    public List<GhAsset> Assets { get; set; } = [];
}

internal sealed class GhCommit
{
    public string Sha { get; set; } = "";
}

internal sealed class GhTreeEntry
{
    public string Path { get; set; } = "";
    public string Type { get; set; } = "";
    public string Sha { get; set; } = "";
}

internal sealed class GhTree
{
    public bool Truncated { get; set; }
    public List<GhTreeEntry> Tree { get; set; } = [];
}

public interface IChannel
{
    ChannelKind Kind { get; }

    Task<Catalog> LoadAsync(CancellationToken ct = default);
}

/// <summary>Stable: releases/latest (1 API call), then the release.json asset.</summary>
public sealed class StableChannel(GitHubClient gh, string repo = Constants.Repo) : IChannel
{
    public ChannelKind Kind => ChannelKind.Stable;

    public async Task<Catalog> LoadAsync(CancellationToken ct = default)
    {
        string json = await gh.GetStringAsync(new Uri($"https://api.github.com/repos/{repo}/releases/latest"), useEtag: true, ct).ConfigureAwait(false);
        GhRelease rel = JsonSerializer.Deserialize<GhRelease>(json, Constants.GitHubJson) ?? throw new InvalidDataException("Empty release response.");
        GhAsset manifest = rel.Assets.FirstOrDefault(a => a.Name == Constants.ReleaseJsonAssetName)
            ?? throw new InvalidDataException($"Release {rel.TagName} has no {Constants.ReleaseJsonAssetName} asset.");
        string releaseJson = await gh.GetStringAsync(new Uri(manifest.BrowserDownloadUrl), useEtag: false, ct).ConfigureAwait(false);
        return Build(rel, JsonSerializer.Deserialize<ReleaseJson>(releaseJson, Constants.Json) ?? throw new InvalidDataException("Empty release.json."));
    }

    /// <summary>Maps a release and its release.json to a catalog. Public so tests can use recorded responses.</summary>
    public static Catalog Build(string releaseApiJson, string releaseJson) =>
        Build(
            JsonSerializer.Deserialize<GhRelease>(releaseApiJson, Constants.GitHubJson)!,
            JsonSerializer.Deserialize<ReleaseJson>(releaseJson, Constants.Json)!);

    private static Catalog Build(GhRelease rel, ReleaseJson rj)
    {
        List<CatalogMod> mods = [];
        foreach (ReleaseModEntry m in rj.Mods)
        {
            GhAsset? asset = rel.Assets.FirstOrDefault(a => a.Name == m.Asset);
            if (asset is null)
            {
                continue;
            }
            mods.Add(new CatalogMod(m.Id, m.Folder, m.Name, m.Description, SemVer.ParseOrNull(m.Version), m.Dev, m.Requires,
                new Uri(asset.BrowserDownloadUrl), m.Sha256, null, rj.Tag));
        }
        GhAsset? exe = rel.Assets.FirstOrDefault(a => a.Name == Constants.ManagerAssetName);
        return new Catalog(ChannelKind.Stable, rj.Tag, mods, rel.Body, rj.Manager, exe is null ? null : new Uri(exe.BrowserDownloadUrl));
    }
}

/// <summary>Development: commits/master + git tree (2 API calls), then raw mod.json files pinned to that commit.</summary>
public sealed partial class DevChannel(GitHubClient gh, string repo = Constants.Repo, string branch = "master") : IChannel
{
    [GeneratedRegex(@"^mods/([^/]+)/mod\.json$")]
    private static partial Regex ModJsonPath();

    public ChannelKind Kind => ChannelKind.Development;

    public async Task<Catalog> LoadAsync(CancellationToken ct = default)
    {
        string commitJson = await gh.GetStringAsync(new Uri($"https://api.github.com/repos/{repo}/commits/{branch}"), useEtag: true, ct).ConfigureAwait(false);
        string sha = JsonSerializer.Deserialize<GhCommit>(commitJson, Constants.GitHubJson)?.Sha ?? throw new InvalidDataException("No commit sha.");
        string treeJson = await gh.GetStringAsync(new Uri($"https://api.github.com/repos/{repo}/git/trees/{sha}?recursive=1"), useEtag: true, ct).ConfigureAwait(false);
        GhTree tree = JsonSerializer.Deserialize<GhTree>(treeJson, Constants.GitHubJson) ?? throw new InvalidDataException("Empty tree.");
        if (tree.Truncated)
        {
            throw new InvalidDataException("GitHub truncated the repository tree; the Development channel cannot be computed.");
        }
        Dictionary<string, string> modJsons = [];
        foreach (GhTreeEntry e in tree.Tree.Where(t => t.Type == "blob" && ModJsonPath().IsMatch(t.Path)))
        {
            string folder = ModJsonPath().Match(e.Path).Groups[1].Value;
            modJsons[folder] = await gh.GetStringAsync(RawUri(sha, e.Path), useEtag: false, ct).ConfigureAwait(false);
        }
        return Build(sha, tree, modJsons);
    }

    /// <summary>"What's new" for a Development update: the Unreleased section of the mod's CHANGELOG.md at the checked commit.</summary>
    public async Task<string?> GetUnreleasedNotesAsync(CatalogMod mod, CancellationToken ct = default)
    {
        try
        {
            string md = await gh.GetStringAsync(RawUri(mod.Reference, $"mods/{mod.Folder}/CHANGELOG.md", repo), useEtag: false, ct).ConfigureAwait(false);
            return ChangelogParser.Unreleased(md)?.Body;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    public static Uri RawUri(string commit, string path, string repo = Constants.Repo) =>
        new($"https://raw.githubusercontent.com/{repo}/{commit}/{path}");

    /// <summary>Maps a commit tree and the raw mod.json texts (by folder) to a catalog.</summary>
    public static Catalog BuildFromJson(string commitSha, string treeApiJson, IReadOnlyDictionary<string, string> modJsonByFolder) =>
        Build(commitSha, JsonSerializer.Deserialize<GhTree>(treeApiJson, Constants.GitHubJson)!, modJsonByFolder);

    private static Catalog Build(string commitSha, GhTree tree, IReadOnlyDictionary<string, string> modJsonByFolder)
    {
        List<CatalogMod> mods = [];
        foreach ((string folder, string text) in modJsonByFolder)
        {
            ModJson mj = JsonSerializer.Deserialize<ModJson>(text, Constants.Json) ?? new ModJson();
            GhTreeEntry? dll = tree.Tree.FirstOrDefault(t => t.Path == $"mods/{folder}/bin/{folder}.dll");
            if (dll is null || string.IsNullOrEmpty(mj.Id))
            {
                continue;
            }
            mods.Add(new CatalogMod(mj.Id, folder, mj.Name, mj.Description, SemVer.ParseOrNull(mj.Version), mj.Dev, mj.Requires,
                RawUri(commitSha, dll.Path), null, dll.Sha, commitSha));
        }
        return new Catalog(ChannelKind.Development, commitSha, mods, null, null, null);
    }
}
