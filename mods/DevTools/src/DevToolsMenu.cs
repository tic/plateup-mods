using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using KitchenLib.DevUI;
using KitchenLib.Utils;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace DevTools
{
    // Tab in KitchenLib's DevUI (Ctrl+Shift+T). Lists every appliance and item in GameData, vanilla and modded, so
    // anything another mod registers through KitchenLib shows up without changes here.
    public class DevToolsMenu : BaseUI
    {
        private sealed class Entry
        {
            public int Id;
            public string Label;
            public string Search;
        }

        private const int MaxShown = 200;

        private List<Entry> _appliances;
        private List<Entry> _items;
        private bool _showItems;
        private string _filter = "";
        private Vector2 _scroll;

        public DevToolsMenu()
        {
            ButtonName = "Dev Tools";
        }

        public override void Setup()
        {
            GUILayout.Label("Host only, during a run.");
            if (GUILayout.Button("Restart day (reload start-of-day autosave)"))
            {
                RestartDay();
            }

            GUILayout.Space(8);
            if (_appliances == null || GUILayout.Button("Refresh list"))
            {
                BuildLists();
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(!_showItems, $"Appliances ({_appliances.Count})", "Button"))
            {
                _showItems = false;
            }
            if (GUILayout.Toggle(_showItems, $"Items ({_items.Count})", "Button"))
            {
                _showItems = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Search", GUILayout.Width(50));
            _filter = GUILayout.TextField(_filter ?? "");
            GUILayout.EndHorizontal();
            GUILayout.Label(_showItems ? "Click to put the item in your hands (they must be empty)." : "Click to drop a free blueprint at your feet.");

            string needle = _filter.Trim().ToLowerInvariant();
            List<Entry> matches = (_showItems ? _items : _appliances).Where(e => needle.Length == 0 || e.Search.Contains(needle)).ToList();
            if (matches.Count > MaxShown)
            {
                GUILayout.Label($"Showing {MaxShown} of {matches.Count}; narrow the search.");
            }

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(400));
            foreach (Entry entry in matches.Take(MaxShown))
            {
                if (GUILayout.Button(entry.Label))
                {
                    if (_showItems)
                    {
                        SpawnItemInHands(entry.Id);
                    }
                    else
                    {
                        SpawnUtils.SpawnApplianceBlueprintAtPlayer(entry.Id, 0f, 0, false);
                    }
                }
            }
            GUILayout.EndScrollView();
        }

        private void BuildLists()
        {
            _appliances = GameData.Main.Get<Appliance>()
                .Select(a => MakeEntry(a, string.IsNullOrEmpty(a.Name) || a.Name == "Appliance" ? a.name : a.Name))
                .OrderBy(e => e.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _items = GameData.Main.Get<Item>()
                .Select(i => MakeEntry(i, i.name))
                .OrderBy(e => e.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static Entry MakeEntry(GameDataObject gdo, string name)
        {
            // Modded GDOs are mostly named after their mod, so include the asset name too for searching.
            string label = name == gdo.name ? name : $"{name}  [{gdo.name}]";
            return new Entry { Id = gdo.ID, Label = label, Search = $"{label} {gdo.ID}".ToLowerInvariant() };
        }

        private static void SpawnItemInHands(int itemId)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using EntityQuery players = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CItemHolder>());
            using NativeArray<Entity> entities = players.ToEntityArray(Allocator.Temp);
            if (entities.Length == 0)
            {
                Debug.Log("[DevTools] No player found");
                return;
            }
            // First player is the host in single player; good enough for a dev tool.
            Entity player = entities[0];
            if (em.GetComponentData<CItemHolder>(player).HeldItem != Entity.Null)
            {
                Debug.Log("[DevTools] Hands are full; put the held item down first");
                return;
            }
            Entity item = em.CreateEntity();
            em.AddComponentData(item, new CCreateItem { ID = itemId, Holder = player });
            Debug.Log($"[DevTools] Spawned item {itemId} in player's hands");
        }

        private static void RestartDay()
        {
            // RestartDay (a RestaurantSystem) only runs in a restaurant. Outside one the event would linger and fire
            // on the next restaurant load, so refuse instead.
            if (GameInfo.CurrentScene != SceneType.Kitchen)
            {
                Debug.Log($"[DevTools] Restart day only works in a restaurant (current scene: {GameInfo.CurrentScene})");
                return;
            }
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            em.CreateEntity(typeof(CRestartDayEvent), typeof(CDoNotPersist));
            Debug.Log("[DevTools] Restart day requested");
        }
    }
}
