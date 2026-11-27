using System.Collections.Generic;
using Kitchen;
using UnityEngine;
using UnityEngine.VFX;

namespace FoodTruckFrenzy.Lot
{
    // Makes the weather (rain, snow: vanilla WeatherView's VisualEffects) cover everything the match camera shows, on every
    // machine, for as long as the match lot view exists (MatchLotView adds it), so never in a normal run.
    //
    // Vanilla puts the weather view at the origin (CreateNewKitchen never sets the SWeatherPrecipitation entity's
    // CPosition) and each effect ("Weather(Clone)/Rain/VFX Manager/VFX Effect", ".../Snow/...") spawns its particles in a
    // fixed box round its own transform (asset data, not in the decompile; in game the rain stopped about 12 tiles from
    // the origin, which left the top-left of the FTF lot dry with a hard edge, and moving the effect's transform moved
    // the rain: run ftf-weather-probe). Its only exposed properties are _RoomLayout (LayoutMapGenerator's 32 x 32 indoor
    // mask) and Active. So each effect is moved to the middle of what the camera shows and scaled up (x and z) until its
    // box covers the screen at the current aspect ratio, from the lot the host's floorplan gave (FtfLot), rechecked
    // twice a second. The rain is that much sparser. The original transforms are put back when the lot view goes.
    public class MatchWeather : MonoBehaviour
    {
        // Half the width of an effect's spawn box at scale 1, as seen in game (assumption: square, round the transform).
        public const float NativeHalf = 12f;
        // Tiles of extra cover past the computed screen edges; the far (top) edge of the tilted view shows more.
        private const float Margin = 4f;
        private const float FarExtra = 4f;
        private const float Interval = 0.5f;

        public FtfLot Lot;

        private readonly Dictionary<Transform, (Vector3 Position, Vector3 Scale)> _original = new Dictionary<Transform, (Vector3, Vector3)>();
        private WeatherView _view;
        private VisualEffect[] _effects;
        private float _next;
        private bool _logged;

        private void Update()
        {
            if (Lot == null || Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + Interval;
            // The weather view lives as long as the restaurant scene: looked up again only once it is gone.
            if (_view == null)
            {
                _view = FindObjectOfType<WeatherView>();
                _effects = _view != null ? _view.GetComponentsInChildren<VisualEffect>(true) : null;
                if (_effects == null)
                {
                    return;
                }
            }
            Cover(Lot, out Vector3 centre, out float scale);
            foreach (VisualEffect fx in _effects)
            {
                if (fx == null)
                {
                    continue;
                }
                Transform t = fx.transform;
                if (!_original.ContainsKey(t))
                {
                    _original[t] = (t.localPosition, t.localScale);
                }
                Vector3 local = t.parent != null ? t.parent.InverseTransformPoint(centre) : centre;
                var position = new Vector3(local.x, t.localPosition.y, local.z);
                var size = new Vector3(scale, t.localScale.y, scale);
                if ((t.localPosition - position).sqrMagnitude > 0.0001f || (t.localScale - size).sqrMagnitude > 0.0001f)
                {
                    t.localPosition = position;
                    t.localScale = size;
                }
            }
            if (!_logged)
            {
                _logged = true;
                Debug.Log($"[FTF] Match weather: {_effects.Length} weather effects centred on ({centre.x:0.0},{centre.z:0.0}), scale {scale:0.00} ({Screen.width}x{Screen.height})");
            }
        }

        private void OnDestroy()
        {
            foreach (KeyValuePair<Transform, (Vector3 Position, Vector3 Scale)> o in _original)
            {
                if (o.Key != null)
                {
                    o.Key.localPosition = o.Value.Position;
                    o.Key.localScale = o.Value.Scale;
                }
            }
        }

        // The middle of what the camera shows on this machine's screen (MatchCamera.ScreenRect) and the scale that makes an
        // effect's box cover it, plus a margin, and more at the far edge.
        public static void Cover(FtfLot lot, out Vector3 centre, out float scale)
        {
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            MatchCamera.ScreenRect(lot, aspect, out float minX, out float maxX, out float minZ, out float maxZ);
            float screenHalfX = (maxX - minX) / 2f;
            float screenHalfZ = ((maxZ - minZ) / 2f) + FarExtra;
            centre = new Vector3((minX + maxX) / 2f, 0f, ((minZ + maxZ) / 2f) + (FarExtra / 2f));
            scale = Mathf.Max(1f, (Mathf.Max(screenHalfX, screenHalfZ) + Margin) / NativeHalf);
        }
    }

    // Test hook for the weather effect: what vanilla's WeatherView and its VisualEffects look like on this machine.
    public static class MatchWeatherHooks
    {
        public sealed class EffectReport
        {
            public string path;
            public bool active;
            public string asset;
            public Vector3 localPosition;
            public Vector3 localScale;
            public Vector3 worldPosition;
            public Vector3 boundsCentre;
            public Vector3 boundsSize;
            public int aliveParticles;
            public List<string> exposed = new List<string>();
            // The effect's spawn box as MatchWeather assumes it (NativeHalf x its scale round it), and whether it holds
            // the whole lot (host: FtfLot.Host).
            public float boxHalf;
            public bool coversLot;
        }

        public sealed class Report
        {
            public int views;
            public Vector3 viewPosition;
            public string layoutTexture;
            public List<EffectReport> effects = new List<EffectReport>();
        }

        public static Report Probe()
        {
            var r = new Report();
            Texture layout = Shader.GetGlobalTexture("_RoomLayout");
            r.layoutTexture = layout != null ? $"{layout.width}x{layout.height}" : "none";
            foreach (WeatherView view in Object.FindObjectsOfType<WeatherView>())
            {
                r.views++;
                r.viewPosition = view.transform.position;
                foreach (VisualEffect fx in view.GetComponentsInChildren<VisualEffect>(true))
                {
                    var e = new EffectReport
                    {
                        path = Path(fx.transform, view.transform),
                        active = fx.gameObject.activeInHierarchy,
                        asset = fx.visualEffectAsset != null ? fx.visualEffectAsset.name : "none",
                        localPosition = fx.transform.localPosition,
                        localScale = fx.transform.localScale,
                        worldPosition = fx.transform.position,
                        aliveParticles = fx.aliveParticleCount,
                        boxHalf = MatchWeather.NativeHalf * fx.transform.lossyScale.x,
                    };
                    FtfLot lot = FtfLot.Host(Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager);
                    if (lot != null)
                    {
                        Vector3 c = fx.transform.position;
                        e.coversLot = c.x - e.boxHalf <= lot.Bounds.MinX - 0.5f && c.x + e.boxHalf >= lot.Bounds.MaxX + 0.5f
                            && c.z - e.boxHalf <= lot.Bounds.MinY - 0.5f && c.z + e.boxHalf >= lot.Bounds.MaxY + 0.5f;
                    }
                    Renderer renderer = fx.GetComponent<Renderer>();
                    if (renderer != null)
                    {
                        e.boundsCentre = renderer.bounds.center;
                        e.boundsSize = renderer.bounds.size;
                    }
                    if (fx.visualEffectAsset != null)
                    {
                        var props = new List<VFXExposedProperty>();
                        fx.visualEffectAsset.GetExposedProperties(props);
                        foreach (VFXExposedProperty p in props)
                        {
                            string value = p.type == typeof(Vector3) && fx.HasVector3(p.name) ? $" = {fx.GetVector3(p.name)}"
                                : p.type == typeof(float) && fx.HasFloat(p.name) ? $" = {fx.GetFloat(p.name)}"
                                : p.type == typeof(Vector2) && fx.HasVector2(p.name) ? $" = {fx.GetVector2(p.name)}" : "";
                            e.exposed.Add($"{p.name}: {p.type?.Name}{value}");
                        }
                    }
                    r.effects.Add(e);
                }
            }
            Debug.Log($"[FTF] Weather probe: {r.views} weather views, layout texture {r.layoutTexture}, {r.effects.Count} effects");
            return r;
        }

        // Test hook (host, by day): makes today's weather fall. Vanilla ActivateWeatherAtStartOfDay rolls it at 50% each day
        // (SWeatherPrecipitation.IsActive = Random.value < 0.5).
        public static string ForceWeather()
        {
            Unity.Entities.EntityManager em = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            using Unity.Entities.EntityQuery q = em.CreateEntityQuery(Unity.Entities.ComponentType.ReadWrite<SWeatherPrecipitation>());
            if (q.CalculateEntityCount() != 1)
            {
                return "no weather";
            }
            SWeatherPrecipitation w = q.GetSingleton<SWeatherPrecipitation>();
            w.IsActive = true;
            q.SetSingleton(w);
            Debug.Log($"[FTF] Test hook: weather {w.Mode} forced on for today");
            return w.Mode.ToString();
        }

        private static string Path(Transform t, Transform root)
        {
            string p = t.name;
            while (t != root && t.parent != null)
            {
                t = t.parent;
                p = t.name + "/" + p;
            }
            return p;
        }
    }
}
