using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ModManager.Core.Channels;

namespace ModManager.Core;

public sealed record SelfUpdateInfo(SemVer Current, SemVer Latest, string Sha256, Uri DownloadUrl);

/// <summary>
/// Manager self-update from Stable: compare semver, download, verify SHA-256, rename the running exe aside,
/// put the new one in place. The caller restarts the process.
/// </summary>
public sealed class SelfUpdater(GitHubClient gh)
{
    public const string OldSuffix = ".old.exe";

    /// <summary>The running manager's version, from its assembly (build metadata is ignored for comparison).</summary>
    public static SemVer CurrentVersion()
    {
        Assembly asm = Assembly.GetEntryAssembly() ?? typeof(SelfUpdater).Assembly;
        string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return SemVer.ParseOrNull(info) ?? SemVer.ParseOrNull(asm.GetName().Version?.ToString(3)) ?? new SemVer(0, 0, 0, null, null);
    }

    /// <summary>Returns update info if the catalog's manager version is higher than <paramref name="current"/>.</summary>
    public static SelfUpdateInfo? Check(Catalog stable, SemVer current)
    {
        if (stable.Manager is null || stable.ManagerDownloadUrl is null || !SemVer.TryParse(stable.Manager.Version, out SemVer? latest) || latest is null)
        {
            return null;
        }
        return SemVer.Compare(latest, current) > 0
            ? new SelfUpdateInfo(current, latest, stable.Manager.Sha256, stable.ManagerDownloadUrl)
            : null;
    }

    /// <summary>
    /// Downloads and verifies the new exe, renames <paramref name="exePath"/> to PlateUpModManager.old.exe and moves the
    /// new file into place. Returns the path to start. On a verification failure nothing on disk changes.
    /// </summary>
    public async Task<string> ApplyAsync(SelfUpdateInfo info, string exePath, CancellationToken ct = default)
    {
        byte[] data = await gh.GetBytesAsync(info.DownloadUrl, ct).ConfigureAwait(false);
        return Apply(data, info.Sha256, exePath);
    }

    public static string Apply(byte[] data, string expectedSha256, string exePath)
    {
        if (!Hashing.HashEquals(Hashing.Sha256(data), expectedSha256))
        {
            throw new InvalidDataException("The downloaded manager does not match the SHA-256 in release.json.");
        }
        string dir = Path.GetDirectoryName(exePath)!;
        string tmp = Path.Combine(dir, Path.GetFileNameWithoutExtension(exePath) + ".new");
        string old = OldPath(exePath);
        File.WriteAllBytes(tmp, data);
        try
        {
            if (File.Exists(old))
            {
                File.Delete(old);
            }
            // Windows lets a running exe be renamed, but not overwritten or deleted.
            File.Move(exePath, old);
            File.Move(tmp, exePath);
        }
        catch
        {
            if (!File.Exists(exePath) && File.Exists(old))
            {
                File.Move(old, exePath);
            }
            if (File.Exists(tmp))
            {
                File.Delete(tmp);
            }
            throw;
        }
        return exePath;
    }

    public static string OldPath(string exePath) =>
        Path.Combine(Path.GetDirectoryName(exePath)!, Path.GetFileNameWithoutExtension(exePath) + OldSuffix);

    /// <summary>Deletes the leftover .old.exe from a previous update. Call at startup.</summary>
    public static void CleanupOld(string exePath)
    {
        try
        {
            string old = OldPath(exePath);
            if (File.Exists(old))
            {
                File.Delete(old);
            }
        }
        catch (IOException)
        {
            // Still locked by the exiting old process: try again next start.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>Reads sections of a Keep a Changelog file.</summary>
public static partial class ChangelogParser
{
    [GeneratedRegex(@"^## \[(?<name>[^\]]+)\](?:\s*-\s*(?<date>\S+))?\s*$")]
    private static partial Regex Heading();

    public sealed record Section(string Name, string Body);

    public static List<Section> Sections(string markdown)
    {
        List<Section> result = [];
        string? name = null;
        StringBuilder body = new();
        foreach (string line in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            Match m = Heading().Match(line);
            if (m.Success)
            {
                if (name is not null)
                {
                    result.Add(new Section(name, body.ToString().Trim()));
                }
                name = m.Groups["name"].Value;
                body.Clear();
            }
            else if (name is not null)
            {
                body.AppendLine(line);
            }
        }
        if (name is not null)
        {
            result.Add(new Section(name, body.ToString().Trim()));
        }
        return result;
    }

    /// <summary>Released sections newer than <paramref name="installed"/> and up to <paramref name="latest"/> (inclusive), newest first.</summary>
    public static List<Section> Between(string markdown, SemVer? installed, SemVer latest) =>
        Sections(markdown)
            .Where(s => SemVer.TryParse(s.Name, out SemVer? v) && v is not null
                && SemVer.Compare(v, latest) <= 0 && (installed is null || SemVer.Compare(v, installed) > 0))
            .ToList();

    public static Section? Unreleased(string markdown) =>
        Sections(markdown).FirstOrDefault(s => string.Equals(s.Name, "Unreleased", StringComparison.OrdinalIgnoreCase));
}
