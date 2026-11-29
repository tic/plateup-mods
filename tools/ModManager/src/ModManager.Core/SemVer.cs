using System.Text.RegularExpressions;

namespace ModManager.Core;

/// <summary>Semantic version. Build metadata (+...) is kept for display but ignored for precedence.</summary>
public sealed partial record SemVer(int Major, int Minor, int Patch, string? Pre, string? Build) : IComparable<SemVer>
{
    [GeneratedRegex(@"^v?(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?(?:\+([0-9A-Za-z.-]+))?$")]
    private static partial Regex Pattern();

    public static bool TryParse(string? text, out SemVer? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        Match m = Pattern().Match(text.Trim());
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out int major) || !int.TryParse(m.Groups[2].Value, out int minor)
            || !int.TryParse(m.Groups[3].Value, out int patch))
        {
            return false;
        }
        version = new SemVer(major, minor, patch, m.Groups[4].Success ? m.Groups[4].Value : null, m.Groups[5].Success ? m.Groups[5].Value : null);
        return true;
    }

    public static SemVer Parse(string text) => TryParse(text, out SemVer? v) ? v! : throw new FormatException($"Not a semantic version: '{text}'");

    public static SemVer? ParseOrNull(string? text) => TryParse(text, out SemVer? v) ? v : null;

    /// <summary>X.Y.Z[-pre] without build metadata.</summary>
    public string Precedence => Pre is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Pre}";

    public override string ToString() => Build is null ? Precedence : $"{Precedence}+{Build}";

    /// <summary>Compares per semver 2.0 precedence; null sorts lowest.</summary>
    public static int Compare(SemVer? a, SemVer? b)
    {
        if (a is null || b is null)
        {
            return a is null ? (b is null ? 0 : -1) : 1;
        }
        int c = a.Major.CompareTo(b.Major);
        if (c != 0)
        {
            return c;
        }
        c = a.Minor.CompareTo(b.Minor);
        if (c != 0)
        {
            return c;
        }
        c = a.Patch.CompareTo(b.Patch);
        if (c != 0)
        {
            return c;
        }
        return ComparePre(a.Pre, b.Pre);
    }

    public int CompareTo(SemVer? other) => Compare(this, other);

    private static int ComparePre(string? a, string? b)
    {
        if (a is null || b is null)
        {
            return a is null ? (b is null ? 0 : 1) : -1;
        }
        string[] pa = a.Split('.');
        string[] pb = b.Split('.');
        for (int i = 0; i < Math.Min(pa.Length, pb.Length); i++)
        {
            bool na = long.TryParse(pa[i], out long la);
            bool nb = long.TryParse(pb[i], out long lb);
            int c = (na, nb) switch
            {
                (true, true) => la.CompareTo(lb),
                (true, false) => -1,
                (false, true) => 1,
                _ => string.CompareOrdinal(pa[i], pb[i]),
            };
            if (c != 0)
            {
                return c;
            }
        }
        return pa.Length.CompareTo(pb.Length);
    }
}
