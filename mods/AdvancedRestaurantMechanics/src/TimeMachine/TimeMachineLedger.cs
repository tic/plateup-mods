using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AdvancedRestaurantMechanics.TimeMachine
{
    // The Time Machine's use count and unpaid fee for each run. Restarting the day reloads the start-of-day autosave,
    // which would wipe anything stored in the world, so this lives in its own file, keyed by the run ID from the ARM
    // run lock (which is in the save, so it survives the reload).
    public static class TimeMachineLedger
    {
        public const int FeeStep = 250;

        private struct Entry
        {
            public int Uses;
            public int PendingFee;
        }

        private static Dictionary<int, Entry> _entries;

        private static string FilePath => Path.Combine(Application.persistentDataPath, "ModData", Mod.MOD_GUID, "timemachine.txt");

        // 250 for the first use, then 250 more for each use after that, for the whole run.
        public static int NextFee(int runId) => FeeStep * (Get(runId).Uses + 1);

        public static int PendingFee(int runId) => Get(runId).PendingFee;

        public static void RecordUse(int runId, int fee)
        {
            Entry entry = Get(runId);
            entry.Uses++;
            entry.PendingFee += fee;
            _entries[runId] = entry;
            Save();
        }

        public static void ClearPending(int runId)
        {
            Entry entry = Get(runId);
            entry.PendingFee = 0;
            _entries[runId] = entry;
            Save();
        }

        private static Entry Get(int runId)
        {
            Load();
            return _entries.TryGetValue(runId, out Entry entry) ? entry : default;
        }

        // One "runId uses pendingFee" line per run.
        private static void Load()
        {
            if (_entries != null)
            {
                return;
            }
            _entries = new Dictionary<int, Entry>();
            if (!File.Exists(FilePath))
            {
                return;
            }
            foreach (string line in File.ReadAllLines(FilePath))
            {
                string[] parts = line.Split(' ');
                if (parts.Length == 3 && int.TryParse(parts[0], out int run) && int.TryParse(parts[1], out int uses)
                    && int.TryParse(parts[2], out int pending))
                {
                    _entries[run] = new Entry { Uses = uses, PendingFee = pending };
                }
            }
        }

        private static void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            List<string> lines = new List<string>();
            foreach (KeyValuePair<int, Entry> pair in _entries)
            {
                lines.Add($"{pair.Key} {pair.Value.Uses} {pair.Value.PendingFee}");
            }
            File.WriteAllLines(FilePath, lines);
        }
    }
}
