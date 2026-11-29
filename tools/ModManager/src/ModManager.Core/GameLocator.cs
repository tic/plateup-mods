using System.Text;

namespace ModManager.Core;

/// <summary>Minimal Valve KeyValues (VDF/ACF) node.</summary>
public sealed class VdfNode
{
    public string? Value { get; init; }
    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public VdfNode? this[string key] => Children.TryGetValue(key, out VdfNode? n) ? n : null;

    public static VdfNode Parse(string text)
    {
        int pos = 0;
        VdfNode root = new();
        ParseBody(text, ref pos, root, topLevel: true);
        return root;
    }

    private static void ParseBody(string s, ref int pos, VdfNode into, bool topLevel)
    {
        while (true)
        {
            string? key = NextToken(s, ref pos, out bool isBrace);
            if (key is null)
            {
                if (!topLevel)
                {
                    throw new FormatException("Unexpected end of VDF.");
                }
                return;
            }
            if (isBrace)
            {
                if (key == "}" && !topLevel)
                {
                    return;
                }
                throw new FormatException("Unexpected brace in VDF.");
            }
            string? next = NextToken(s, ref pos, out bool nextBrace);
            if (next is null)
            {
                throw new FormatException("Unexpected end of VDF after key.");
            }
            if (nextBrace && next == "{")
            {
                VdfNode child = new();
                ParseBody(s, ref pos, child, topLevel: false);
                into.Children[key] = child;
            }
            else
            {
                into.Children[key] = new VdfNode { Value = next };
            }
        }
    }

    private static string? NextToken(string s, ref int pos, out bool isBrace)
    {
        isBrace = false;
        while (pos < s.Length)
        {
            char c = s[pos];
            if (char.IsWhiteSpace(c))
            {
                pos++;
            }
            else if (c == '/' && pos + 1 < s.Length && s[pos + 1] == '/')
            {
                while (pos < s.Length && s[pos] != '\n')
                {
                    pos++;
                }
            }
            else
            {
                break;
            }
        }
        if (pos >= s.Length)
        {
            return null;
        }
        if (s[pos] is '{' or '}')
        {
            isBrace = true;
            return s[pos++].ToString();
        }
        if (s[pos] != '"')
        {
            int start = pos;
            while (pos < s.Length && !char.IsWhiteSpace(s[pos]) && s[pos] is not ('{' or '}'))
            {
                pos++;
            }
            return s[start..pos];
        }
        pos++;
        StringBuilder sb = new();
        while (pos < s.Length && s[pos] != '"')
        {
            if (s[pos] == '\\' && pos + 1 < s.Length)
            {
                pos++;
                sb.Append(s[pos] switch { 'n' => '\n', 't' => '\t', _ => s[pos] });
            }
            else
            {
                sb.Append(s[pos]);
            }
            pos++;
        }
        pos++;
        return sb.ToString();
    }
}

/// <summary>Where the game and its data live. All roots are injectable so tests use temp directories.</summary>
public sealed record GameInstall(string GameDir)
{
    public string ModsDir => Path.Combine(GameDir, "Mods");

    public bool IsValid => File.Exists(Path.Combine(GameDir, "PlateUp.exe"));

    /// <summary>Steam workshop content folder for PlateUp, derived from the game folder layout.</summary>
    public string? WorkshopDir
    {
        get
        {
            // <lib>\steamapps\common\PlateUp\PlateUp  ->  <lib>\steamapps\workshop\content\1599600
            DirectoryInfo? d = new DirectoryInfo(GameDir);
            while (d is not null && !string.Equals(d.Name, "steamapps", StringComparison.OrdinalIgnoreCase))
            {
                d = d.Parent;
            }
            return d is null ? null : Path.Combine(d.FullName, "workshop", "content", Constants.PlateUpAppId);
        }
    }
}

public static class GameLocator
{
    /// <summary>Candidate Steam roots that need no registry access.</summary>
    public static IEnumerable<string> DefaultSteamRoots()
    {
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrEmpty(pf86))
        {
            yield return Path.Combine(pf86, "Steam");
        }
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrEmpty(pf))
        {
            yield return Path.Combine(pf, "Steam");
        }
    }

    public static string DefaultDataDir(string userProfile) =>
        Path.Combine(userProfile, "AppData", "LocalLow", "It's Happening", "PlateUp");

    /// <summary>All Steam library folders: the root itself plus every path in libraryfolders.vdf.</summary>
    public static IEnumerable<string> LibraryFolders(string steamRoot)
    {
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(steamRoot) && seen.Add(steamRoot))
        {
            yield return steamRoot;
        }
        string vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf))
        {
            yield break;
        }
        VdfNode? folders = VdfNode.Parse(File.ReadAllText(vdf))["libraryfolders"];
        if (folders is null)
        {
            yield break;
        }
        foreach (VdfNode entry in folders.Children.Values)
        {
            // New format: entry has a "path" child. Old format: the entry value is the path.
            string? path = entry["path"]?.Value ?? entry.Value;
            if (!string.IsNullOrWhiteSpace(path) && seen.Add(path))
            {
                yield return path;
            }
        }
    }

    /// <summary>Finds the PlateUp game folder (the one holding PlateUp.exe) in the given Steam roots.</summary>
    public static GameInstall? Locate(IEnumerable<string> steamRoots)
    {
        foreach (string root in steamRoots)
        {
            foreach (string lib in LibraryFolders(root))
            {
                GameInstall? g = FindInLibrary(lib);
                if (g is not null)
                {
                    return g;
                }
            }
        }
        return null;
    }

    public static GameInstall? FindInLibrary(string libraryPath)
    {
        string manifest = Path.Combine(libraryPath, "steamapps", $"appmanifest_{Constants.PlateUpAppId}.acf");
        if (!File.Exists(manifest))
        {
            return null;
        }
        string? installDir = VdfNode.Parse(File.ReadAllText(manifest))["AppState"]?["installdir"]?.Value;
        if (string.IsNullOrWhiteSpace(installDir))
        {
            return null;
        }
        string common = Path.Combine(libraryPath, "steamapps", "common", installDir);
        foreach (string candidate in new[] { common, Path.Combine(common, "PlateUp") })
        {
            GameInstall g = new(candidate);
            if (g.IsValid)
            {
                return g;
            }
        }
        return null;
    }

    /// <summary>The Steam build id from the app manifest of the library holding the game, if known.</summary>
    public static string? ReadBuildId(GameInstall game)
    {
        DirectoryInfo? d = new DirectoryInfo(game.GameDir);
        while (d is not null && !string.Equals(d.Name, "steamapps", StringComparison.OrdinalIgnoreCase))
        {
            d = d.Parent;
        }
        if (d is null)
        {
            return null;
        }
        string manifest = Path.Combine(d.FullName, $"appmanifest_{Constants.PlateUpAppId}.acf");
        return File.Exists(manifest) ? VdfNode.Parse(File.ReadAllText(manifest))["AppState"]?["buildid"]?.Value : null;
    }
}
