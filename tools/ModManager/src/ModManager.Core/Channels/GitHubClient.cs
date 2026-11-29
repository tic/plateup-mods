using System.Net;
using System.Text.Json;

namespace ModManager.Core.Channels;

public sealed record EtagEntry(string Etag, string Body);

public interface IEtagStore
{
    EtagEntry? Get(string url);

    void Set(string url, EtagEntry entry);
}

public sealed class MemoryEtagStore : IEtagStore
{
    private readonly Dictionary<string, EtagEntry> _map = [];

    public EtagEntry? Get(string url) => _map.GetValueOrDefault(url);

    public void Set(string url, EtagEntry entry) => _map[url] = entry;
}

/// <summary>Persists ETag cache entries in a JSON file so 304 replies (free of rate limit) work across runs.</summary>
public sealed class FileEtagStore(string path) : IEtagStore
{
    private Dictionary<string, EtagEntry>? _map;

    private Dictionary<string, EtagEntry> Map()
    {
        if (_map is not null)
        {
            return _map;
        }
        try
        {
            _map = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, EtagEntry>>(File.ReadAllText(path), Constants.Json) ?? []
                : [];
        }
        catch (JsonException)
        {
            _map = [];
        }
        return _map;
    }

    public EtagEntry? Get(string url) => Map().GetValueOrDefault(url);

    public void Set(string url, EtagEntry entry)
    {
        Map()[url] = entry;
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(Map(), Constants.Json));
    }
}

public sealed class GitHubRateLimitException(DateTimeOffset? resetsAt)
    : Exception(resetsAt is null ? "GitHub API rate limit reached." : $"GitHub API rate limit reached; resets at {resetsAt:t}.")
{
    public DateTimeOffset? ResetsAt { get; } = resetsAt;
}

/// <summary>Unauthenticated GitHub access with ETag caching. The HttpClient is injected so tests can fake responses.</summary>
public sealed class GitHubClient(HttpClient http, IEtagStore etags)
{
    /// <summary>GET text. With <paramref name="useEtag"/>, sends If-None-Match and serves a 304 from the cache.</summary>
    public async Task<string> GetStringAsync(Uri url, bool useEtag, CancellationToken ct = default)
    {
        string key = url.AbsoluteUri;
        EtagEntry? cached = useEtag ? etags.Get(key) : null;
        using HttpRequestMessage req = NewRequest(url);
        if (cached is not null)
        {
            req.Headers.TryAddWithoutValidation("If-None-Match", cached.Etag);
        }
        using HttpResponseMessage resp = await http.SendAsync(req, ct).ConfigureAwait(false);
        if (resp.StatusCode == HttpStatusCode.NotModified && cached is not null)
        {
            return cached.Body;
        }
        await EnsureOk(resp, url, ct).ConfigureAwait(false);
        string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (useEtag && resp.Headers.ETag is { } tag)
        {
            etags.Set(key, new EtagEntry(tag.ToString(), body));
        }
        return body;
    }

    public async Task<byte[]> GetBytesAsync(Uri url, CancellationToken ct = default)
    {
        using HttpRequestMessage req = NewRequest(url);
        using HttpResponseMessage resp = await http.SendAsync(req, ct).ConfigureAwait(false);
        await EnsureOk(resp, url, ct).ConfigureAwait(false);
        return await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
    }

    private static HttpRequestMessage NewRequest(Uri url)
    {
        HttpRequestMessage req = new(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", Constants.UserAgent);
        req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        return req;
    }

    private static Task EnsureOk(HttpResponseMessage resp, Uri url, CancellationToken ct)
    {
        _ = ct;
        if (resp.IsSuccessStatusCode)
        {
            return Task.CompletedTask;
        }
        if (resp.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests
            && resp.Headers.TryGetValues("X-RateLimit-Remaining", out IEnumerable<string>? rem) && rem.FirstOrDefault() == "0")
        {
            DateTimeOffset? reset = null;
            if (resp.Headers.TryGetValues("X-RateLimit-Reset", out IEnumerable<string>? r) && long.TryParse(r.FirstOrDefault(), out long unix))
            {
                reset = DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime();
            }
            throw new GitHubRateLimitException(reset);
        }
        throw new HttpRequestException($"GET {url} failed: {(int)resp.StatusCode} {resp.ReasonPhrase}", null, resp.StatusCode);
    }
}
