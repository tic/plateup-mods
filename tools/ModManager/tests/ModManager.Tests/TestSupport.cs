using System.Net;
using System.Text;
using ModManager.Core;

namespace ModManager.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumm-tests-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public string Write(string relative, string content)
    {
        string p = Combine(relative.Split('/'));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p)!);
        File.WriteAllText(p, content);
        return p;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort cleanup of a temp folder.
        }
    }
}

public static class Fixture
{
    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static string Text(string name) => File.ReadAllText(Path(name));

    public static byte[] Bytes(string name) => File.ReadAllBytes(Path(name));
}

public sealed class FakeProcess(bool running = false) : IGameProcessCheck
{
    public bool Running { get; set; } = running;

    public bool IsRunning() => Running;
}

public sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!.AbsoluteUri);
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Text(string body, string? etag = null)
    {
        HttpResponseMessage r = new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8) };
        if (etag is not null)
        {
            r.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
        }
        return r;
    }

    public static HttpResponseMessage Bytes(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
}

/// <summary>A fake game folder, data folder and manager data folder under one temp root.</summary>
public sealed class FakeWorld : IDisposable
{
    public TempDir Root { get; } = new();

    public GameInstall Game { get; }

    public string DataDir { get; }

    public string BackupDir { get; }

    public ManagerPaths Paths { get; }

    public FakeWorld()
    {
        Game = new GameInstall(Root.Combine("game"));
        Directory.CreateDirectory(Game.ModsDir);
        File.WriteAllText(Root.Combine("game", "PlateUp.exe"), "exe");
        DataDir = Root.Combine("data");
        BackupDir = Root.Combine("backups");
        Paths = new ManagerPaths(Root.Combine("manager"));
    }

    /// <summary>Populates the data folder with something in every backup category plus files that must be excluded.</summary>
    public void SeedData()
    {
        Root.Write("data/Progress/hq.json", "hq1");
        Root.Write("data/Full/1/run.json", "slot1");
        Root.Write("data/Full/2/run.json", "slot2");
        Root.Write("data/Profile/p.json", "profile1");
        Root.Write("data/UserData/u.json", "user1");
        Root.Write("data/ModData/tic.arm/timemachine.txt", "arm1");
        Root.Write("data/ModData/KitchenLib/Preferences/tic.x/tic.x.plateupsave", "[]");
        Root.Write("data/ModData/TestHarness/state.json", "harness");
        Root.Write("data/Player.log", "log");
        Root.Write("data/Player-prev.log", "log2");
        Root.Write("data/steam_autocloud.vdf", "cloud1");
    }

    public void Dispose() => Root.Dispose();
}
