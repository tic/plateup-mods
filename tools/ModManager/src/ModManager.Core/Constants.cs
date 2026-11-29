using System.Text.Json;

namespace ModManager.Core;

/// <summary>Repo-wide constants. The GitHub repository is named in exactly one place.</summary>
public static class Constants
{
    public const string Repo = "tic/plateup-mods";
    public const string PlateUpAppId = "1599600";
    public const string ManagerAssetName = "PlateUpModManager.exe";
    public const string ReleaseJsonAssetName = "release.json";
    public const string SettingsResourceName = "ModSettings.json";
    public const string UserAgent = "PlateUpModManager";
    public const int AutoBackupRetention = 10;

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static readonly JsonSerializerOptions GitHubJson = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}

public enum ChannelKind
{
    Stable,
    Development,
}

/// <summary>Thrown when a write is attempted while PlateUp is running.</summary>
public sealed class GameRunningException() : InvalidOperationException("PlateUp is running. Close it before changing mods, settings or saves.");
