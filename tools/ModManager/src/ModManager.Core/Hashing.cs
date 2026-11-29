using System.Security.Cryptography;
using System.Text;

namespace ModManager.Core;

public static class Hashing
{
    /// <summary>Git blob object id: sha1("blob size NUL" + bytes), lower-case hex.</summary>
    public static string GitBlobSha(ReadOnlySpan<byte> data)
    {
        using IncrementalHash h = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        h.AppendData(Encoding.ASCII.GetBytes($"blob {data.Length}\0"));
        h.AppendData(data);
        return Convert.ToHexString(h.GetHashAndReset()).ToLowerInvariant();
    }

    public static string Sha256(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static bool HashEquals(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
