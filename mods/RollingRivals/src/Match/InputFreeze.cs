using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    public struct CRrInputFreeze : IComponentData, IModComponent
    {
    }

    // v0.2.1 playtest: nobody moves or interacts while a full-screen RR screen is up: the new card's reveal (Setup with
    // SRrPhase.Reveal > 0), the night summary (Banner) and the results screen (Results). Host only, vanilla's own popup
    // mechanism: an entity with CCaptureInput { AllUsers } and no CCapturePassthrough. KC AttemptInteraction then marks
    // every player's CInputData.IsCaptured and makes no attempt (no interaction, no ping), and UpdatePlayerView sends
    // CInputData.Captured to each player's view, so PlayerWalkingComponent (and the spectators' crane) ignores the local
    // stick on every machine, clients included. No CPopup, so RrMatchFlow's timers don't hold for it. The ready view's
    // captured inputs read IsCaptured too, which would clear a checkmark; during the card reveal RrRevealReady hides it
    // from the ready view only, so players ready up to dismiss the card while still frozen.
    public class RrInputFreeze : GameSystemBase, IModSystem
    {
        private static World _world;
        private static EntityQuery _query;

        private EntityQuery _freeze;

        protected override void Initialise()
        {
            base.Initialise();
            _freeze = GetEntityQuery(typeof(CRrInputFreeze));
        }

        private static World _phaseWorld;
        private static EntityQuery _phaseQuery;

        // Whether the card reveal is up (host: SRrPhase is host-only state).
        public static bool RevealUp(EntityManager em)
        {
            if (_phaseWorld != em.World)
            {
                _phaseWorld = em.World;
                _phaseQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SRrPhase>());
            }
            if (!RRFeatures.IsMatch(em) || _phaseQuery.CalculateEntityCount() != 1)
            {
                return false;
            }
            SRrPhase phase = _phaseQuery.GetSingleton<SRrPhase>();
            return phase.Phase == RrPhase.Setup && phase.Reveal > 0f;
        }

        // Test hook use: whether the freeze entity exists.
        public static bool Frozen(EntityManager em)
        {
            if (_world != em.World)
            {
                _world = em.World;
                _query = em.CreateEntityQuery(ComponentType.ReadOnly<CRrInputFreeze>());
            }
            return !_query.IsEmpty;
        }

        public static string Why(SRrPhase phase)
        {
            switch (phase.Phase)
            {
                case RrPhase.Setup: return phase.Reveal > 0f ? "card reveal" : null;
                case RrPhase.Banner: return "night summary";
                case RrPhase.Results: return "results screen";
                default: return null;
            }
        }

        protected override void OnUpdate()
        {
            string why = RRFeatures.IsMatch(EntityManager) && Require(out SRrPhase phase) ? Why(phase) : null;
            if (why == null)
            {
                if (!_freeze.IsEmpty)
                {
                    EntityManager.DestroyEntity(_freeze);
                    Debug.Log("[RR] Player input released");
                }
                return;
            }
            if (_freeze.IsEmpty)
            {
                Entity e = EntityManager.CreateEntity(typeof(CRrInputFreeze), typeof(CCaptureInput));
                EntityManager.SetComponentData(e, new CCaptureInput { AllUsers = true });
                Debug.Log($"[RR] Player input frozen ({why})");
            }
        }
    }

    // v0.2.1 playtest ("new cards stay on screen until everyone readies up"): during the card reveal the ready view
    // (StartDayWarningView, RrReadyUp's entity) must take ready presses although RrInputFreeze captures everyone.
    // StartDayWarningView.UpdateView sends the view each captured player's CInputData (EntityManagerExtensions.
    // GatherInputs), and the view clears a player's checkmark while Input.IsCaptured. While UpdateView runs during the
    // reveal, GatherInputs reports IsCaptured = false (button state untouched: CInputData.State keeps the presses while
    // captured), so the view toggles checkmarks on the ready button (SecondaryAction1) as usual. Nothing else sees it:
    // the player entities' CInputData stay captured (no movement, interaction or ping). The view data goes to every
    // machine, so clients show the same checkmarks.
    [HarmonyPatch(typeof(StartDayWarningView.UpdateView), "OnUpdate")]
    public static class RrRevealReady
    {
        internal static bool Active;

        public static void Prefix(StartDayWarningView.UpdateView __instance) => Active = RrInputFreeze.RevealUp(__instance.EntityManager);

        public static void Postfix() => Active = false;
    }

    // RrRevealReady's other half: GatherInputs' result while RrRevealReady.Active.
    [HarmonyPatch(typeof(EntityManagerExtensions), nameof(EntityManagerExtensions.GatherInputs))]
    public static class RrRevealReadyGather
    {
        public static void Postfix(List<PlayerInputData> __result)
        {
            if (!RrRevealReady.Active || __result == null)
            {
                return;
            }
            for (int i = 0; i < __result.Count; i++)
            {
                PlayerInputData d = __result[i];
                if (d.Input.IsCaptured && !d.Input.IsDisconnected)
                {
                    d.Input.IsCaptured = false;
                    __result[i] = d;
                }
            }
        }
    }
}
