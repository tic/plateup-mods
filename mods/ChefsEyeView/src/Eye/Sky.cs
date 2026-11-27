using UnityEngine;

namespace ChefsEyeView.Eye
{
    // The main camera clears to a fixed dark purple (measured: SolidColor, RGBA 0.082, 0.052, 0.151). From above you
    // only see it past the ground's edge; at eye level it fills everything above the walls and makes day look like
    // night. While the eye camera is shown the clear colour is a sky blue that darkens with the game's own night fade
    // (the global _NightFade TimeDisplayView sets), mixed with the original by the camera blend weight so it fades with
    // the blend instead of popping. Restored exactly when the blend weight is back to 0.
    public static class Sky
    {
        private static readonly Color Day = new Color(0.56f, 0.76f, 0.92f);
        private static readonly Color Dusk = new Color(0.16f, 0.17f, 0.32f);
        private static readonly int NightFade = Shader.PropertyToID("_NightFade");

        private static UnityEngine.Camera _camera;
        private static Color _original;

        public static Color Current { get; private set; }

        public static void Apply(float weight)
        {
            UnityEngine.Camera camera = UnityEngine.Camera.main;
            if (camera == null || weight <= 0f)
            {
                Restore();
                return;
            }
            if (_camera != camera)
            {
                Restore();
                _camera = camera;
                _original = camera.backgroundColor;
            }
            Color sky = Color.Lerp(Day, Dusk, Mathf.Clamp01(Shader.GetGlobalFloat(NightFade)));
            Current = Color.Lerp(_original, sky, weight);
            camera.backgroundColor = Current;
        }

        public static void Restore()
        {
            if (_camera != null)
            {
                _camera.backgroundColor = _original;
            }
            _camera = null;
        }
    }
}
