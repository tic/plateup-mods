using System.Globalization;
using System.Text.Json;

namespace ModManager.Core.Settings;

public enum SettingVisibility
{
    Menu,
    Advanced,
    Dev,
}

public sealed class ChoiceDef
{
    public int Value { get; set; }
    public string Label { get; set; } = "";
}

public sealed class SettingDef
{
    public string Key { get; set; } = "";
    public int? Bit { get; set; }
    /// <summary>bool, choice, int, float or string.</summary>
    public string Type { get; set; } = "";
    public JsonElement Default { get; set; }
    public string Visibility { get; set; } = "menu";
    public string Label { get; set; } = "";
    public string? Description { get; set; }
    public List<ChoiceDef>? Choices { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public double? Step { get; set; }
    public double? Scale { get; set; }
    public string? Unit { get; set; }
    public int? MaxLength { get; set; }

    public SettingVisibility VisibilityKind => Visibility.ToLowerInvariant() switch
    {
        "advanced" => SettingVisibility.Advanced,
        "dev" => SettingVisibility.Dev,
        _ => SettingVisibility.Menu,
    };

    /// <summary>The KitchenLib preference type name stored in the .plateupsave file.</summary>
    public string PreferenceType => Type switch
    {
        "bool" => "PreferenceBool",
        "choice" or "int" => "PreferenceInt",
        "float" => "PreferenceFloat",
        _ => "PreferenceString",
    };

    /// <summary>The declared default as KitchenLib stores it ("True", "2", ...).</summary>
    public string DefaultRaw => Default.ValueKind switch
    {
        JsonValueKind.True => "True",
        JsonValueKind.False => "False",
        JsonValueKind.Number => Type is "float"
            ? Default.GetDouble().ToString("R", CultureInfo.InvariantCulture)
            : Default.GetDouble().ToString("0", CultureInfo.InvariantCulture),
        JsonValueKind.String => Default.GetString() ?? "",
        _ => Type == "bool" ? "False" : Type == "string" ? "" : "0",
    };
}

public sealed class SettingGroup
{
    public string Id { get; set; } = "";
    public string PrefsId { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Kind { get; set; }
    public bool RunLocked { get; set; }
    public string? MenuPage { get; set; }
    public List<SettingDef> Settings { get; set; } = [];
}

public sealed class SettingsSchema
{
    public int SchemaVersion { get; set; }
    public List<SettingGroup> Groups { get; set; } = [];

    public static SettingsSchema Parse(string json) =>
        JsonSerializer.Deserialize<SettingsSchema>(json, Constants.Json) ?? throw new InvalidDataException("Empty settings.json.");

    /// <summary>The schema from the installed DLL's ModSettings.json resource, or null for builds that predate it.</summary>
    public static SettingsSchema? ReadFromDll(string dllPath)
    {
        string? text = PeReader.ReadManifestResourceText(dllPath, Constants.SettingsResourceName);
        return text is null ? null : Parse(text);
    }
}

public sealed record ValidationResult(bool Ok, string? Error, string Normalized);

/// <summary>Validates raw preference values (as stored: strings) against the declared type, limits and visibility.</summary>
public static class SettingsValidator
{
    public static bool IsVisible(SettingDef def, bool showAdvanced, bool showDev) => def.VisibilityKind switch
    {
        SettingVisibility.Menu => true,
        SettingVisibility.Advanced => showAdvanced,
        _ => showDev,
    };

    public static ValidationResult Validate(SettingDef def, string? raw)
    {
        raw ??= "";
        switch (def.Type)
        {
            case "bool":
                if (bool.TryParse(raw.Trim(), out bool b))
                {
                    return new ValidationResult(true, null, b ? "True" : "False");
                }
                return Fail(raw, "Must be True or False.");
            case "choice":
                if (int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int c))
                {
                    return def.Choices?.Any(x => x.Value == c) == true
                        ? new ValidationResult(true, null, c.ToString(CultureInfo.InvariantCulture))
                        : Fail(raw, "Not one of the declared choices.");
                }
                return Fail(raw, "Must be a whole number.");
            case "int":
                if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
                {
                    return Fail(raw, "Must be a whole number.");
                }
                string? err = CheckRange(def, i);
                return err is null ? new ValidationResult(true, null, i.ToString(CultureInfo.InvariantCulture)) : Fail(raw, err);
            case "float":
                if (!double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d))
                {
                    return Fail(raw, "Must be a number.");
                }
                err = CheckRange(def, d);
                return err is null ? new ValidationResult(true, null, d.ToString("R", CultureInfo.InvariantCulture)) : Fail(raw, err);
            case "string":
                return def.MaxLength is { } max && raw.Length > max
                    ? Fail(raw, $"At most {max} characters.")
                    : new ValidationResult(true, null, raw);
            default:
                return Fail(raw, $"Unknown setting type '{def.Type}'.");
        }
    }

    private static string? CheckRange(SettingDef def, double v)
    {
        if (def.Min is { } min && v < min)
        {
            return $"At least {min.ToString(CultureInfo.InvariantCulture)}.";
        }
        if (def.Max is { } max && v > max)
        {
            return $"At most {max.ToString(CultureInfo.InvariantCulture)}.";
        }
        if (def.Step is { } step && step > 0)
        {
            double n = (v - (def.Min ?? 0)) / step;
            if (Math.Abs(n - Math.Round(n)) > 1e-6)
            {
                return $"Must be a multiple of {step.ToString(CultureInfo.InvariantCulture)} from {(def.Min ?? 0).ToString(CultureInfo.InvariantCulture)}.";
            }
        }
        return null;
    }

    private static ValidationResult Fail(string raw, string error) => new(false, error, raw);

    /// <summary>Display text for the stored value, applying scale and unit (e.g. 10 with scale 0.1 and unit "s" shows "1 s").</summary>
    public static string Display(SettingDef def, string raw)
    {
        if (def.Type == "choice" && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)
            && def.Choices?.FirstOrDefault(x => x.Value == c) is { } choice)
        {
            return choice.Label;
        }
        if (def.Type is "int" or "float" && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
        {
            double shown = d * (def.Scale ?? 1.0);
            string text = shown.ToString("0.###", CultureInfo.InvariantCulture);
            return def.Unit is null ? text : $"{text} {def.Unit}";
        }
        return raw;
    }
}
