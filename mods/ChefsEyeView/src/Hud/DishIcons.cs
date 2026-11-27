using System.Collections.Generic;
using System.Linq;
using System.Text;
using Kitchen;
using KitchenData;
using UnityEngine;

namespace ChefsEyeView.Hud
{
    // Dish pictures for the ticket rail. Same technique as ARM's Order Display
    // (AdvancedRestaurantMechanics/src/OrderDisplay/OrderDisplay.cs, Icon): build the dish the way vanilla's order bubble
    // does (ItemCollectionView.UpdateDrawnItem: instantiate the item prefab, IItemSpecificView.PerformUpdate with the
    // ordered components, unsorted), mark its materials _IsAlwaysInside, and snapshot it from above, framed to its own
    // renderer bounds. Copied rather than shared so the mods stay independent; it could later move into ModCommon.
    // Rendered from the system tick, never from OnGUI or a camera callback.
    public static class DishIcons
    {
        private const int Pixels = 96;
        private const int MaxCached = 64;
        private const int MaxPerFrame = 2;
        private static readonly Vector3 SnapshotSpot = new Vector3(0f, -100f, 0f);
        private static readonly int NightFade = Shader.PropertyToID("_NightFade");
        private static readonly int AlwaysInside = Shader.PropertyToID("_IsAlwaysInside");

        private static readonly Dictionary<string, Texture2D> _icons = new Dictionary<string, Texture2D>();
        private static readonly Queue<(string Key, int Item, ItemList Components)> _pending = new Queue<(string, int, ItemList)>();
        private static readonly HashSet<string> _queued = new HashSet<string>();

        public static int Rendered { get; private set; }

        public static string Key(int item, ItemList components)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(item).Append(':');
            for (int i = 0; i < components.Count; i++)
            {
                sb.Append(components[i]).Append(',');
            }
            return sb.ToString();
        }

        // The icon if it is ready (null while pending or if it failed; the HUD then shows the dish's name).
        public static Texture2D Get(string key, int item, ItemList components)
        {
            if (key == null)
            {
                return null;
            }
            if (_icons.TryGetValue(key, out Texture2D tex))
            {
                return tex;
            }
            if (_queued.Add(key))
            {
                _pending.Enqueue((key, item, components));
            }
            return null;
        }

        public static string Name(int item) =>
            GameData.Main != null && GameData.Main.TryGet(item, out Item info, warn_if_fail: false) && info != null ? info.name : $"#{item}";

        public static void Tick()
        {
            if (_icons.Count > MaxCached)
            {
                foreach (Texture2D t in _icons.Values)
                {
                    if (t != null)
                    {
                        Object.Destroy(t);
                    }
                }
                _icons.Clear();
                _queued.Clear();
            }
            for (int i = 0; i < MaxPerFrame && _pending.Count > 0; i++)
            {
                (string key, int item, ItemList components) = _pending.Dequeue();
                Testing.CEVPerf.Mark(Testing.CEVPerf.IconRender);
                _icons[key] = Render(item, components);
            }
        }

        private static Texture2D Render(int item, ItemList components)
        {
            GameObject go = null;
            float fade = Shader.GetGlobalFloat(NightFade);
            try
            {
                GameObject prefab = GameData.Main != null ? GameData.Main.GetPrefab(item) : null;
                if (prefab == null)
                {
                    return null;
                }
                go = Object.Instantiate(prefab);
                go.transform.position = SnapshotSpot;
                go.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -0.5f, 0.5f), Vector3.up);
                go.GetComponent<IItemSpecificView>()?.PerformUpdate(item, components.Count > 0 ? components : new ItemList(item), true);
                MaterialPropertyBlock block = new MaterialPropertyBlock();
                bool any = false;
                Bounds bounds = default;
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(false))
                {
                    r.GetPropertyBlock(block);
                    block.SetFloat(AlwaysInside, 1f);
                    r.SetPropertyBlock(block);
                    if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer))
                    {
                        continue;
                    }
                    if (any)
                    {
                        bounds.Encapsulate(r.bounds);
                    }
                    else
                    {
                        bounds = r.bounds;
                        any = true;
                    }
                }
                if (!any)
                {
                    return null;
                }
                float half = Mathf.Max(0.05f, Mathf.Max(bounds.extents.x, bounds.extents.z) * 1.1f);
                Shader.SetGlobalFloat(NightFade, 0f);
                SnapshotTexture snap = Snapshot.RenderToTexture(Pixels, Pixels, go, half, half, -10f, 10f, go.transform.position - bounds.center);
                bool drawn = snap.Pixels.Any(p => p.a > 0.01f);
                Rendered++;
                Debug.Log($"{Mod.LogPrefix} Dish icon for {Name(item)}: {(drawn ? "ok" : "empty")}");
                if (!drawn && snap.Snapshot != null)
                {
                    // An empty snapshot is never shown; don't leak its texture.
                    Object.Destroy(snap.Snapshot);
                }
                return drawn ? snap.Snapshot : null;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"{Mod.LogPrefix} Dish icon for {Name(item)} failed: {e.Message}");
                return null;
            }
            finally
            {
                Shader.SetGlobalFloat(NightFade, fade);
                if (go != null)
                {
                    go.SetActive(false);
                    Object.Destroy(go);
                }
            }
        }
    }
}
