using System.Text.Json;

// Validates a mod's settings.json. Usage: SettingsCheck <path to settings.json>
// Prints one "<file>: error SETTINGS: <message>" line per problem (MSBuild's Exec turns those into build errors) and
// exits 1 if there were any. The rules are in docs/MOD_MANAGER_PROPOSAL.md section 2 "Build-time checks".
internal static class Program
{
    private const int MaxMenuSteps = 50;

    private static readonly string[] Types = { "bool", "choice", "int", "float", "string" };
    private static readonly string[] Visibilities = { "menu", "advanced", "dev" };

    private static string _file = string.Empty;
    private static int _errors;

    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("usage: SettingsCheck <settings.json>");
            return 2;
        }
        _file = args[0];
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(File.ReadAllText(_file));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Error("cannot read the file as JSON: " + e.Message);
            return 1;
        }
        using (doc)
        {
            CheckRoot(doc.RootElement);
        }
        return _errors == 0 ? 0 : 1;
    }

    private static void Error(string message)
    {
        _errors++;
        Console.Error.WriteLine($"{_file}: error SETTINGS: {message}");
    }

    private static void CheckRoot(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            Error("the file must be a JSON object");
            return;
        }
        if (!root.TryGetProperty("schemaVersion", out JsonElement version) || version.ValueKind != JsonValueKind.Number || version.GetInt32() != 1)
        {
            Error("\"schemaVersion\" must be 1");
        }
        if (!root.TryGetProperty("groups", out JsonElement groups) || groups.ValueKind != JsonValueKind.Array || groups.GetArrayLength() == 0)
        {
            Error("\"groups\" must be a non-empty array");
            return;
        }
        HashSet<string> prefsIds = new();
        HashSet<string> groupIds = new();
        foreach (JsonElement group in groups.EnumerateArray())
        {
            CheckGroup(group, prefsIds, groupIds);
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static void CheckGroup(JsonElement group, HashSet<string> prefsIds, HashSet<string> groupIds)
    {
        string id = Str(group, "id") ?? string.Empty;
        string where = $"group \"{id}\"";
        if (id.Length == 0)
        {
            Error("a group has no \"id\"");
        }
        else if (!groupIds.Add(id))
        {
            Error($"{where}: duplicate group id");
        }
        string prefsId = Str(group, "prefsId") ?? string.Empty;
        if (prefsId.Length == 0)
        {
            Error($"{where}: \"prefsId\" is missing");
        }
        else if (!prefsIds.Add(prefsId))
        {
            Error($"{where}: duplicate prefsId \"{prefsId}\"");
        }
        if (string.IsNullOrEmpty(Str(group, "title")))
        {
            Error($"{where}: \"title\" is missing");
        }
        string? kind = Str(group, "kind");
        if (group.TryGetProperty("kind", out _) && kind != "features")
        {
            Error($"{where}: \"kind\" can only be \"features\"");
        }
        bool features = kind == "features";
        bool hasMenuPageKey = group.TryGetProperty("menuPage", out JsonElement menuPage);
        if (hasMenuPageKey && menuPage.ValueKind != JsonValueKind.String && menuPage.ValueKind != JsonValueKind.Null)
        {
            Error($"{where}: \"menuPage\" must be a string or null");
        }
        if (!group.TryGetProperty("settings", out JsonElement settings) || settings.ValueKind != JsonValueKind.Array || settings.GetArrayLength() == 0)
        {
            Error($"{where}: \"settings\" must be a non-empty array");
            return;
        }
        HashSet<string> keys = new();
        HashSet<int> bits = new();
        bool anyMenu = false;
        foreach (JsonElement setting in settings.EnumerateArray())
        {
            anyMenu |= CheckSetting(setting, id, features, keys, bits);
        }
        if (anyMenu && !hasMenuPageKey)
        {
            Error($"{where}: has menu settings but no \"menuPage\" (name the page, or use null for a page the mod builds by hand)");
        }
    }

    // Returns true for a "menu" setting.
    private static bool CheckSetting(JsonElement s, string groupId, bool features, HashSet<string> keys, HashSet<int> bits)
    {
        string key = Str(s, "key") ?? string.Empty;
        string where = $"{groupId}.{key}";
        if (key.Length == 0)
        {
            Error($"group \"{groupId}\": a setting has no \"key\"");
            return false;
        }
        if (!keys.Add(key))
        {
            Error($"{where}: duplicate key in group \"{groupId}\"");
        }
        if (string.IsNullOrEmpty(Str(s, "label")))
        {
            Error($"{where}: \"label\" is missing");
        }
        string type = Str(s, "type") ?? string.Empty;
        if (Array.IndexOf(Types, type) < 0)
        {
            Error($"{where}: unknown type \"{type}\" (known: {string.Join(", ", Types)})");
            return false;
        }
        string visibility = Str(s, "visibility") ?? string.Empty;
        if (Array.IndexOf(Visibilities, visibility) < 0)
        {
            Error($"{where}: unknown visibility \"{visibility}\" (known: {string.Join(", ", Visibilities)})");
        }
        bool menu = visibility == "menu";
        CheckBit(s, where, features, bits);
        if (features && (type != "bool" || !menu))
        {
            Error($"{where}: a setting in a features group must be a bool with visibility \"menu\"");
        }
        if (!s.TryGetProperty("default", out JsonElement def))
        {
            Error($"{where}: \"default\" is missing");
            return menu;
        }
        switch (type)
        {
            case "bool":
                if (def.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    Error($"{where}: bool default must be true or false");
                }
                break;
            case "choice":
                CheckChoice(s, def, where);
                break;
            case "int":
                CheckNumber(s, def, where, menu, whole: true);
                break;
            case "float":
                CheckNumber(s, def, where, menu, whole: false);
                break;
            case "string":
                CheckString(s, def, where, menu);
                break;
        }
        return menu;
    }

    private static void CheckBit(JsonElement s, string where, bool features, HashSet<int> bits)
    {
        bool hasBit = s.TryGetProperty("bit", out JsonElement bit);
        if (!features)
        {
            if (hasBit)
            {
                Error($"{where}: \"bit\" is only for settings in a features group");
            }
            return;
        }
        if (!hasBit || bit.ValueKind != JsonValueKind.Number || !bit.TryGetInt32(out int value))
        {
            Error($"{where}: a feature needs an integer \"bit\" (stored in saved runs, never renumber)");
        }
        else if (value is < 0 or > 31)
        {
            Error($"{where}: bit {value} is outside 0..31 (the run lock holds 32 bits)");
        }
        else if (!bits.Add(value))
        {
            Error($"{where}: duplicate bit {value} in this features group");
        }
    }

    private static void CheckChoice(JsonElement s, JsonElement def, string where)
    {
        if (!s.TryGetProperty("choices", out JsonElement choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
        {
            Error($"{where}: a choice needs a non-empty \"choices\" array");
            return;
        }
        HashSet<int> values = new();
        foreach (JsonElement choice in choices.EnumerateArray())
        {
            if (!choice.TryGetProperty("value", out JsonElement v) || !v.TryGetInt32(out int value) || string.IsNullOrEmpty(Str(choice, "label")))
            {
                Error($"{where}: every choice needs an integer \"value\" and a \"label\"");
            }
            else if (!values.Add(value))
            {
                Error($"{where}: duplicate choice value {value}");
            }
        }
        if (!def.TryGetInt32(out int d))
        {
            Error($"{where}: choice default must be an integer");
        }
        else if (!values.Contains(d))
        {
            Error($"{where}: default {d} is not one of the choices ({string.Join(", ", values)})");
        }
    }

    private static void CheckNumber(JsonElement s, JsonElement def, string where, bool menu, bool whole)
    {
        string type = whole ? "int" : "float";
        if (s.TryGetProperty("choices", out _))
        {
            Error($"{where}: {type} settings have no \"choices\"");
        }
        if (!TryNumber(s, "min", out double min) || !TryNumber(s, "max", out double max))
        {
            Error($"{where}: {type} needs numeric \"min\" and \"max\"");
            return;
        }
        double step = 1;
        bool hasStep = s.TryGetProperty("step", out JsonElement stepElement);
        if (hasStep)
        {
            if (stepElement.ValueKind != JsonValueKind.Number || stepElement.GetDouble() <= 0)
            {
                Error($"{where}: \"step\" must be a number above 0");
                return;
            }
            step = stepElement.GetDouble();
        }
        else if (!whole)
        {
            Error($"{where}: float needs \"step\"");
            return;
        }
        if (whole && (min != Math.Floor(min) || max != Math.Floor(max) || step != Math.Floor(step)))
        {
            Error($"{where}: int min, max and step must be whole numbers");
            return;
        }
        if (whole && (min < int.MinValue || max > int.MaxValue))
        {
            Error($"{where}: int limits must fit in 32 bits");
            return;
        }
        if (min > max)
        {
            Error($"{where}: min {min} is above max {max}");
            return;
        }
        if (s.TryGetProperty("scale", out JsonElement scale) && (scale.ValueKind != JsonValueKind.Number || scale.GetDouble() <= 0))
        {
            Error($"{where}: \"scale\" must be a number above 0");
        }
        if (def.ValueKind != JsonValueKind.Number || (whole && def.GetDouble() != Math.Floor(def.GetDouble())))
        {
            Error($"{where}: {type} default must be {(whole ? "an integer" : "a number")}");
            return;
        }
        double d = def.GetDouble();
        if (d < min || d > max)
        {
            Error($"{where}: default {d} is outside min {min} .. max {max}");
        }
        double steps = Math.Floor((max - min) / step + 1e-9) + 1;
        if (hasStep && Math.Abs((max - min) / step - Math.Round((max - min) / step)) > 1e-9)
        {
            Error($"{where}: step {step} does not divide the range {min} .. {max}");
        }
        if (menu && steps > MaxMenuSteps)
        {
            Error($"{where}: a menu {type} may have at most {MaxMenuSteps} steps, this has {steps}");
        }
    }

    private static bool TryNumber(JsonElement s, string name, out double value)
    {
        value = 0;
        return s.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out value);
    }

    private static void CheckString(JsonElement s, JsonElement def, string where, bool menu)
    {
        if (menu)
        {
            Error($"{where}: a string setting cannot be shown in the menu (visibility \"menu\")");
        }
        if (!s.TryGetProperty("maxLength", out JsonElement max) || !max.TryGetInt32(out int maxLength) || maxLength < 1)
        {
            Error($"{where}: a string needs an integer \"maxLength\" of at least 1");
            return;
        }
        if (def.ValueKind != JsonValueKind.String)
        {
            Error($"{where}: string default must be a string");
        }
        else if ((def.GetString() ?? string.Empty).Length > maxLength)
        {
            Error($"{where}: default is longer than maxLength {maxLength}");
        }
    }
}
