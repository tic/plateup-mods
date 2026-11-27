using System.Collections.Generic;
using Kitchen;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChefsEyeView.Eye
{
    // Hides the first-person chef's own body (head, hat, outfit, cosmetics, nameplate, colour ring) from this machine's
    // camera. Renderers that cast shadows become "shadows only", so the chef keeps its shadow. Renderers that never
    // cast shadows (shadowCastingMode Off: the nameplate label, the colour ring, the chef's own VFX such as footsteps
    // and interaction effects) are switched off with forceRenderingOff instead; making them ShadowsOnly would give
    // them a shadow they never had. Decision: the chef's own VFX are hidden too. They spawn at the chef's feet and
    // hands, right at the camera, where they would only clutter the view; the appliances' own effects (steam, fire,
    // chopping bits) belong to the appliance views and stay visible.
    // Held items and appliances (ItemView / ApplianceView hierarchies) are never touched. Only this machine's renderers
    // change; nothing is networked. Everything is restored exactly on RestoreAll.
    public static class BodyHider
    {
        private struct Original
        {
            public ShadowCastingMode Mode;
            public bool ForcedOff;
        }

        private static readonly Dictionary<Renderer, Original> _hidden = new Dictionary<Renderer, Original>();
        private static readonly List<Renderer> _scratch = new List<Renderer>();
        private static float _nextRefresh;

        public static int Count => _hidden.Count;

        public static int Skipped { get; private set; }

        public static bool AnyHidden => _hidden.Count > 0;

        // Rescans a few times a second: outfits and cosmetics can add renderers.
        public static void Refresh(PlayerView view)
        {
            if (view == null || Time.unscaledTime < _nextRefresh)
            {
                return;
            }
            _nextRefresh = Time.unscaledTime + 0.5f;
            Testing.CEVPerf.Mark(Testing.CEVPerf.BodyRefresh);
            int skipped = 0;
            _scratch.Clear();
            view.GetComponentsInChildren(true, _scratch);
            foreach (Renderer renderer in _scratch)
            {
                if (renderer == null || _hidden.ContainsKey(renderer))
                {
                    continue;
                }
                // The chef's own subviews (cosmetics, colour, holding, nameplate) are views too, so test for the
                // things a chef can hold instead.
                if (renderer.GetComponentInParent<ItemView>() != null || renderer.GetComponentInParent<ApplianceView>() != null)
                {
                    skipped++;
                    continue;
                }
                _hidden[renderer] = new Original { Mode = renderer.shadowCastingMode, ForcedOff = renderer.forceRenderingOff };
                if (renderer.shadowCastingMode == ShadowCastingMode.Off)
                {
                    renderer.forceRenderingOff = true;
                }
                else
                {
                    renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                }
            }
            Skipped = skipped;
        }

        public static void RestoreAll()
        {
            if (_hidden.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<Renderer, Original> entry in _hidden)
            {
                if (entry.Key != null)
                {
                    entry.Key.shadowCastingMode = entry.Value.Mode;
                    entry.Key.forceRenderingOff = entry.Value.ForcedOff;
                }
            }
            _hidden.Clear();
            _nextRefresh = 0f;
        }
    }
}
