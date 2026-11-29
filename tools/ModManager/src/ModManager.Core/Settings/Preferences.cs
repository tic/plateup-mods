using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ModManager.Core.Settings;

/// <summary>
/// One KitchenLib .plateupsave file: a JSON array of { "Key", "Value" (string), "Type" }.
/// Entries (including keys this manager does not know) are kept as raw JSON objects and written back untouched.
/// </summary>
public sealed class PreferenceFile
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly JsonArray _entries;

    private PreferenceFile(JsonArray entries) => _entries = entries;

    public static PreferenceFile Empty() => new([]);

    public static PreferenceFile Load(string path) => Parse(File.ReadAllText(path));

    public static PreferenceFile Parse(string json)
    {
        JsonNode? node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true });
        return new PreferenceFile(node as JsonArray ?? throw new InvalidDataException("A .plateupsave file must be a JSON array."));
    }

    public IEnumerable<string> Keys => _entries.OfType<JsonObject>().Select(o => (string?)o["Key"]).OfType<string>();

    public string? GetValue(string key) => Find(key)?["Value"]?.GetValue<string>();

    public string? GetTypeName(string key) => Find(key)?["Type"]?.GetValue<string>();

    public void Set(string key, string value, string type)
    {
        JsonObject? existing = Find(key);
        if (existing is null)
        {
            _entries.Add(new JsonObject { ["Key"] = key, ["Value"] = value, ["Type"] = type });
            return;
        }
        existing["Value"] = value;
        // Keep the stored Type if present: it is what KitchenLib wrote.
        existing["Type"] ??= type;
    }

    private JsonObject? Find(string key) => _entries.OfType<JsonObject>().FirstOrDefault(o => (string?)o["Key"] == key);

    public string Serialize() => _entries.ToJsonString(WriteOptions);

    /// <summary>Writes to a temp file and renames, so a crash never leaves a half-written file.</summary>
    public void Save(string path) => AtomicFile.WriteAllText(path, Serialize());
}

/// <summary>Reads and writes the KitchenLib preference files under ModData\KitchenLib\Preferences.</summary>
public sealed class PreferencesStore(string dataDir)
{
    public string PrefsRoot => Path.Combine(dataDir, "ModData", "KitchenLib", "Preferences");

    public string PathFor(string prefsId) => Path.Combine(PrefsRoot, prefsId, prefsId + ".plateupsave");

    /// <summary>Stored raw values for a group, with the declared default filled in for keys that are absent.</summary>
    public Dictionary<string, string> LoadValues(SettingGroup group)
    {
        string path = PathFor(group.PrefsId);
        PreferenceFile? file = File.Exists(path) ? PreferenceFile.Load(path) : null;
        Dictionary<string, string> values = [];
        foreach (SettingDef def in group.Settings)
        {
            values[def.Key] = file?.GetValue(def.Key) ?? def.DefaultRaw;
        }
        return values;
    }

    /// <summary>
    /// Validates every change, then writes them. If the file does not exist it is created with every declared default
    /// plus the changes. Unknown keys in an existing file are kept. Throws on an invalid value before touching disk.
    /// </summary>
    public void Save(SettingGroup group, IReadOnlyDictionary<string, string> changes)
    {
        Dictionary<string, SettingDef> defs = group.Settings.ToDictionary(s => s.Key);
        Dictionary<string, string> normalized = [];
        foreach ((string key, string raw) in changes)
        {
            if (!defs.TryGetValue(key, out SettingDef? def))
            {
                throw new ArgumentException($"Unknown setting '{key}' in group '{group.Id}'.");
            }
            ValidationResult v = SettingsValidator.Validate(def, raw);
            if (!v.Ok)
            {
                throw new ArgumentException($"{def.Label}: {v.Error}");
            }
            normalized[key] = v.Normalized;
        }

        string path = PathFor(group.PrefsId);
        PreferenceFile file;
        if (File.Exists(path))
        {
            file = PreferenceFile.Load(path);
        }
        else
        {
            file = PreferenceFile.Empty();
            foreach (SettingDef def in group.Settings)
            {
                file.Set(def.Key, def.DefaultRaw, def.PreferenceType);
            }
        }
        foreach ((string key, string value) in normalized)
        {
            file.Set(key, value, defs[key].PreferenceType);
        }
        file.Save(path);
    }

    /// <summary>Resets every key in a group to its declared default.</summary>
    public void Reset(SettingGroup group) =>
        Save(group, group.Settings.ToDictionary(s => s.Key, s => s.DefaultRaw));

    /// <summary>
    /// For mods built before settings.json existed: one plain group per stored preference file whose id is the mod id
    /// or starts with "&lt;modId&gt;.". Types come from the stored Type names; no limits are known.
    /// </summary>
    public List<SettingGroup> FallbackGroups(string modId)
    {
        List<SettingGroup> groups = [];
        if (!Directory.Exists(PrefsRoot))
        {
            return groups;
        }
        foreach (string dir in Directory.GetDirectories(PrefsRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            string id = Path.GetFileName(dir);
            if (id != modId && !id.StartsWith(modId + ".", StringComparison.Ordinal))
            {
                continue;
            }
            string file = PathFor(id);
            if (!File.Exists(file))
            {
                continue;
            }
            PreferenceFile pf = PreferenceFile.Load(file);
            SettingGroup g = new() { Id = id, PrefsId = id, Title = id };
            foreach (string key in pf.Keys)
            {
                string type = pf.GetTypeName(key) switch
                {
                    "PreferenceBool" => "bool",
                    "PreferenceInt" => "int",
                    "PreferenceFloat" => "float",
                    _ => "string",
                };
                string value = pf.GetValue(key) ?? "";
                using JsonDocument d = JsonDocument.Parse(JsonSerializer.Serialize(value));
                g.Settings.Add(new SettingDef
                {
                    Key = key,
                    Type = type,
                    Label = key,
                    Visibility = "menu",
                    Default = d.RootElement.Clone(),
                });
            }
            groups.Add(g);
        }
        return groups;
    }
}

/// <summary>Settings writes are blocked while PlateUp is running.</summary>
public sealed class SettingsService(PreferencesStore store, IGameProcessCheck process)
{
    public void Save(SettingGroup group, IReadOnlyDictionary<string, string> changes)
    {
        if (process.IsRunning())
        {
            throw new GameRunningException();
        }
        store.Save(group, changes);
    }

    public void Reset(SettingGroup group)
    {
        if (process.IsRunning())
        {
            throw new GameRunningException();
        }
        store.Reset(group);
    }
}
