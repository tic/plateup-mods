using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using KitchenLib.Preferences;
using Newtonsoft.Json.Linq;

namespace TestHarness
{
    // Reads and writes any mod's KitchenLib preferences by mod ID, without referencing the mod. KitchenLib keeps every
    // PreferenceManager in the internal static PreferenceManager.Managers list; each has a private modId and a private
    // preferences dictionary keyed by (key, preference type name). Values go through the preference's own
    // Deserialize/Serialize, and the manager saves to its file like the in-game menu does. A mod may hold its manager in
    // a field (ModCommon's ModSettings does), so changing the shared instance is what the mod then reads.
    // The runner restores the save folder (ModData included) after each run, so these changes don't outlive a test.
    internal static class Prefs
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static IEnumerable<PreferenceManager> Managers(string modId)
        {
            IList list = typeof(PreferenceManager).GetField("Managers", Any)?.GetValue(null) as IList;
            FieldInfo idField = typeof(PreferenceManager).GetField("modId", Any);
            if (list == null || idField == null)
            {
                yield break;
            }
            foreach (object m in list)
            {
                if (m is PreferenceManager manager && (modId == null || (string)idField.GetValue(manager) == modId))
                {
                    yield return manager;
                }
            }
        }

        private static IDictionary Table(PreferenceManager manager) =>
            typeof(PreferenceManager).GetField("preferences", Any)?.GetValue(manager) as IDictionary;

        public static string Set(string modId, string key, JToken value)
        {
            string text = value.Type == JTokenType.Boolean ? ((bool)value ? "true" : "false") : value.ToString();
            int changed = 0;
            foreach (PreferenceManager manager in Managers(modId))
            {
                IDictionary table = Table(manager);
                if (table == null)
                {
                    continue;
                }
                bool any = false;
                foreach (DictionaryEntry entry in table)
                {
                    object k = entry.Key;
                    string prefKey = (string)k.GetType().GetField("Item1").GetValue(k);
                    if (prefKey == key && entry.Value is PreferenceBase pref)
                    {
                        pref.Deserialize(text);
                        any = true;
                        changed++;
                    }
                }
                if (any)
                {
                    manager.Save();
                }
            }
            return changed == 0 ? $"no KitchenLib preference '{key}' registered for mod '{modId}'" : null;
        }

        public static JObject List(string modId)
        {
            JObject result = new JObject();
            FieldInfo idField = typeof(PreferenceManager).GetField("modId", Any);
            foreach (PreferenceManager manager in Managers(modId))
            {
                string id = (string)idField.GetValue(manager);
                JObject values = result[id] as JObject ?? new JObject();
                IDictionary table = Table(manager);
                if (table != null)
                {
                    foreach (DictionaryEntry entry in table)
                    {
                        object k = entry.Key;
                        string prefKey = (string)k.GetType().GetField("Item1").GetValue(k);
                        values[prefKey] = (entry.Value as PreferenceBase)?.Serialize();
                    }
                }
                result[id] = values;
            }
            return result;
        }

        // For callers that only want the list of mod IDs.
        public static List<string> ModIds()
        {
            List<string> ids = new List<string>();
            FieldInfo idField = typeof(PreferenceManager).GetField("modId", Any);
            foreach (PreferenceManager manager in Managers(null))
            {
                ids.Add((string)idField.GetValue(manager));
            }
            return ids;
        }
    }
}
