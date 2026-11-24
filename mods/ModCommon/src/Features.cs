using System;
using System.Collections.Generic;
using KitchenLib.Preferences;
using Unity.Entities;

// Shared source compiled into each mod (see ../README.md). Each mod gets its own copy of these types in its own
// assembly; mods never reference each other, so the identical names do not clash.
namespace ModCommon
{
    // One switchable mechanic inside a mod.
    public sealed class Feature
    {
        public string Key;
        public string Name;
        public string Description;
        public bool DefaultOn;
        public int Bit;
        // Appliance IDs that belong to this feature. They are removed from the shop while the feature is off. Resolved
        // lazily because modded GDO IDs only exist once KitchenLib has built GameData.
        public Func<IEnumerable<int>> Appliances;
    }

    // Implemented by each mod's run-lock singleton. The singleton is created when a run starts and lives in the save,
    // so the features chosen at the start of a run stay the same for the whole run, across autosave reloads.
    public interface IFeatureLock
    {
        uint Bits { get; set; }
        // Random ID chosen when the run started. Lets a mod key data it keeps outside the save (see the Time Machine).
        int RunId { get; set; }
    }

    // A mod's list of features and the KitchenLib preferences that hold the host's choices for the next run.
    public sealed class FeatureSet
    {
        private readonly List<Feature> _features = new List<Feature>();
        private PreferenceManager _prefs;

        public FeatureSet(string modId, string modName)
        {
            ModId = modId;
            ModName = modName;
        }

        public string ModId { get; }
        public string ModName { get; }
        public IReadOnlyList<Feature> All => _features;

        public Feature Add(string key, string name, string description, bool defaultOn = true, Func<IEnumerable<int>> appliances = null)
        {
            if (_features.Count >= 32)
            {
                throw new InvalidOperationException("A FeatureSet holds at most 32 features");
            }
            Feature feature = new Feature
            {
                Key = key,
                Name = name,
                Description = description,
                DefaultOn = defaultOn,
                Bit = _features.Count,
                Appliances = appliances,
            };
            _features.Add(feature);
            return feature;
        }

        // Call once from the mod's OnPostActivate, after every Add.
        public void LoadPreferences()
        {
            _prefs = new PreferenceManager(ModId);
            foreach (Feature feature in _features)
            {
                _prefs.RegisterPreference(new PreferenceBool(feature.Key, feature.DefaultOn));
            }
            _prefs.Load();
            _prefs.Save();
        }

        public bool GetPreference(Feature feature) => _prefs?.GetPreference<PreferenceBool>(feature.Key)?.Value ?? feature.DefaultOn;

        public void SetPreference(Feature feature, bool on)
        {
            _prefs?.GetPreference<PreferenceBool>(feature.Key)?.Set(on);
            _prefs?.Save();
        }

        // The host's current preferences, as the bits a new run gets locked to.
        public uint PreferenceBits()
        {
            uint bits = 0;
            foreach (Feature feature in _features)
            {
                if (GetPreference(feature))
                {
                    bits |= 1u << feature.Bit;
                }
            }
            return bits;
        }

        public static bool IsOn(uint bits, Feature feature) => (bits & (1u << feature.Bit)) != 0;

        // The feature that sells this appliance, if any.
        public Feature FeatureForAppliance(int applianceId)
        {
            foreach (Feature feature in _features)
            {
                if (feature.Appliances == null)
                {
                    continue;
                }
                foreach (int id in feature.Appliances())
                {
                    if (id == applianceId)
                    {
                        return feature;
                    }
                }
            }
            return null;
        }
    }

    // Reads a mod's run lock from any EntityManager without each caller building its own query.
    public static class FeatureLocks<TLock> where TLock : struct, IComponentData, IFeatureLock
    {
        private static World _world;
        private static EntityQuery _query;

        public static bool TryGet(EntityManager em, out TLock value)
        {
            value = default;
            if (em.World == null || !em.World.IsCreated)
            {
                return false;
            }
            if (_world != em.World)
            {
                _world = em.World;
                _query = em.CreateEntityQuery(ComponentType.ReadOnly<TLock>());
            }
            if (_query.CalculateEntityCount() != 1)
            {
                return false;
            }
            value = _query.GetSingleton<TLock>();
            return true;
        }

        // No lock means no run has started (HQ, menus) or this is a client, which doesn't run the simulation. Features
        // are off in that case.
        public static bool IsOn(EntityManager em, Feature feature) => TryGet(em, out TLock l) && FeatureSet.IsOn(l.Bits, feature);
    }
}
