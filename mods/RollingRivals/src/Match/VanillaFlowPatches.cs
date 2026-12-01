using HarmonyLib;
using KitchenData;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Vanilla's own day flow, switched off in an RR match (host; every prefix early-outs outside a match). RrMatchFlow
    // runs the day instead. Each was checked in the decompile:
    //  - StartNewDay.OnUpdate: starts the day on hold-to-ready and autosaves the morning (Persistence.FullWorld.Save).
    //  - CreateStartDayWarning.OnUpdate: creates SStartDayWarnings, the ready view (ViewType.StartDayMessage) and its input
    //    capture. Since v0.2 RrReadyUp makes the same entity itself during setup only.
    //  - ManageStartDayWarnings.OnUpdate (v0.2): its warnings are replaced by RrReadyUp's PlayersNotReady.
    //  - CreatePracticeTrigger.OnUpdate: the practice-mode sign on the street (AssetReference.PracticeModeTrigger).
    //  - StartPracticeMode.OnUpdate: the trigger's interaction and the pause menu's request (PlayerManager.HandleRequest,
    //    GameStateRequest.StartPractice, sets CRequestPracticeMode). With no SStartDayWarnings vanilla would log "Has No
    //    Singleton SStartDayWarnings" every frame and never clear the request, so the request is destroyed here.
    //    StartPracticePopup.HandleDecision, the only place that sets SPracticeMode, then never runs.
    //  - RestartDay.OnUpdate: reloads the slot's autosave (SceneType.LoadFullAutosave), which in a match is not the match.
    //  - CreateEndOfDayPopup.OnUpdate: the end-of-day summary, which pauses the game until closed (also its player-count
    //    bonus and rent on SMoney). RrMatchFlow shows its own banner.
    //  - FullWorldSaveSystem.Save: every full-world save (StartNewDay; PerformSaveRequests' AutoFull, which FullSaveAtNight
    //    requests every night including night 0; PlayerManager's quit to lobby; StartPracticePopup). A match never
    //    reaches a save slot, so quitting abandons it and it never shows in HQ. Holds whenever SRrLot exists.
    [HarmonyPatch(typeof(StartNewDay), "OnUpdate")]
    public static class SkipVanillaStartDay
    {
        public static bool Prefix(StartNewDay __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(CreateStartDayWarning), "OnUpdate")]
    public static class SkipStartDayWarnings
    {
        public static bool Prefix(CreateStartDayWarning __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    // v0.2: RrReadyUp keeps vanilla's ready view during setup, with only the PlayersNotReady warning. Vanilla
    // ManageStartDayWarnings would add table, post and popup warnings, which mean nothing in a match and would hide the
    // ready prompt (StartDayWarningView only takes ready presses while the primary warning is PlayersNotReady or Ready).
    [HarmonyPatch(typeof(ManageStartDayWarnings), "OnUpdate")]
    public static class SkipManageStartDayWarnings
    {
        public static bool Prefix(ManageStartDayWarnings __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(CreatePracticeTrigger), "OnUpdate")]
    public static class SkipPracticeTrigger
    {
        public static bool Prefix(CreatePracticeTrigger __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(StartPracticeMode), "OnUpdate")]
    public static class SkipPracticeMode
    {
        public static bool Prefix(StartPracticeMode __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!RRFeatures.IsMatch(em))
            {
                return true;
            }
            if (_world != em.World)
            {
                _world = em.World;
                _requests = em.CreateEntityQuery(ComponentType.ReadOnly<CRequestPracticeMode>());
            }
            if (!_requests.IsEmpty)
            {
                em.DestroyEntity(_requests);
                Debug.Log("[RR] Practice mode request ignored: no practice mode in an RR match");
            }
            return false;
        }

        private static World _world;
        private static EntityQuery _requests;
    }

    [HarmonyPatch(typeof(RestartDay), "OnUpdate")]
    public static class SkipRestartDay
    {
        public static bool Prefix(RestartDay __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!RRFeatures.IsMatch(em))
            {
                return true;
            }
            using EntityQuery events = em.CreateEntityQuery(ComponentType.ReadOnly<CRestartDayEvent>());
            if (!events.IsEmpty)
            {
                em.DestroyEntity(events);
                Debug.Log("[RR] Restart day blocked: an RR match is never saved, so there is no day to go back to");
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(CreateEndOfDayPopup), "OnUpdate")]
    public static class SkipEndOfDaySummary
    {
        public static bool Prefix(CreateEndOfDayPopup __instance)
        {
            if (!RRFeatures.IsMatch(__instance.EntityManager))
            {
                return true;
            }
            Debug.Log("[RR] Vanilla end-of-day summary skipped in the match");
            return false;
        }
    }

    [HarmonyPatch(typeof(FullWorldSaveSystem), nameof(FullWorldSaveSystem.Save))]
    public static class SkipMatchSaves
    {
        public static bool Prefix(EntityManager from_manager, int slot, ref bool __result)
        {
            if (!RRFeatures.IsMatch(from_manager))
            {
                return true;
            }
            __result = false;
            Debug.Log($"[RR] Full save to slot {slot} skipped: RR matches are never saved");
            return false;
        }
    }

    // Popups in a match. Every restaurant source of a CPopup / CCaptureInput was checked in the decompile; each is decided
    // here (all others are HQ or tutorial only: AbandonSave, LoadPreviousSave, ScrapFranchiseInFranchiseMode,
    // Start/LeaveTutorial):
    //  - suppressed at the source (prefixes below): RM CreateStarIncreasePopup (nights 3, 6, 9, 12: day % 3 == 0 and
    //    day < ProgressionHelpers.FinalDay), CreateFranchiseCreatedPopup (day 15), CreateSpeedrunCompletedPopup (speedrun
    //    seeds; it also submits a leaderboard score), CreateEndOfDayPopup (above), CreateStartDayWarning (above);
    //  - managed popup requests dropped before ManagePopups opens them (DropMatchPopupRequests): Recipe (HandleNewDish on
    //    night 0, one per truck dish), EndDayPopup / EndDemoPopup, EnterPracticeMode / PracticeBlockedByParcelOrHolding,
    //    RestartRestaurantAfterFailure, SpeedrunCompleted. A team still has its recipe in the pause menu's Recipes page
    //    (PlayerPauseView adds RecipeMenu);
    //  - kept, because a player asks for them: QuitToLobby (the save is skipped, quitting abandons the match) and
    //    AbandonRestaurant (ends the match through RR: SkipVanillaQuitGameOver);
    //  - left alone: CreateUnlockChoicePopup (card choices; RR deals no cards, RemoveCardOptions). If any popup does
    //    open, RrMatchFlow holds its timers and logs it.
    [HarmonyPatch(typeof(CreateStarIncreasePopup), "OnUpdate")]
    public static class SkipStarIncreasePopup
    {
        public static bool Prefix(CreateStarIncreasePopup __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!RRFeatures.IsMatch(em))
            {
                return true;
            }
            int day = RrMatchRecord.Day(em);
            if (day % 3 == 0 && day < ProgressionHelpers.FinalDay)
            {
                Debug.Log($"[RR] Vanilla star-increase popup skipped (night {day})");
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(CreateFranchiseCreatedPopup), "OnUpdate")]
    public static class SkipFranchiseCreatedPopup
    {
        public static bool Prefix(CreateFranchiseCreatedPopup __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(CreateSpeedrunCompletedPopup), "OnUpdate")]
    public static class SkipSpeedrunCompletedPopup
    {
        public static bool Prefix(CreateSpeedrunCompletedPopup __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(ManagePopups), "OnUpdate")]
    public static class DropMatchPopupRequests
    {
        private static World _world;
        private static EntityQuery _requests;

        private static bool Dropped(PopupType type)
        {
            switch (type)
            {
                case PopupType.Recipe:
                case PopupType.EndDayPopup:
                case PopupType.EndDemoPopup:
                case PopupType.EnterPracticeMode:
                case PopupType.PracticeBlockedByParcelOrHolding:
                case PopupType.RestartRestaurantAfterFailure:
                case PopupType.SpeedrunCompleted:
                    return true;
                default:
                    return false;
            }
        }

        public static void Prefix(ManagePopups __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (_world != em.World)
            {
                _world = em.World;
                _requests = em.CreateEntityQuery(ComponentType.ReadOnly<ManagePopups.CPopupRequest>());
            }
            if (_requests.IsEmpty || !RRFeatures.IsMatch(em))
            {
                return;
            }
            using NativeArray<Entity> requests = _requests.ToEntityArray(Allocator.Temp);
            foreach (Entity e in requests)
            {
                PopupType type = em.GetComponentData<ManagePopups.CPopupRequest>(e).PopupType;
                if (Dropped(type))
                {
                    em.DestroyEntity(e);
                    Debug.Log($"[RR] Vanilla popup {type} suppressed in the match");
                }
            }
        }
    }

    // Vanilla game overs in a match. Their sources (checked in the decompile): RM HandleRestaurantQuitEvent (the
    // AbandonRestaurant popup's CRequestQuitEvent), CheckGameOverFromLife (lives at 0; RR drops every life loss),
    // RestartDayPopup declined (needs that popup, dropped above), EndDemo (demo builds). Under SGameOver, GameOverSystems
    // run: ReturnToFranchise sends everyone to the Postgame scene and CreateEndgameStatsEntity builds SEndgameStats, which
    // the Postgame flow turns into experience (AcceptExp / CExpGrant) and, past day 15, a franchise
    // (IsFranchiseCreation). An RR match grants nothing to the profile.
    //  - Abandoning ends the match through RR (no winner), with the results screen, then HQ.
    //  - The lives and demo game overs don't run in a match.
    //  - If an SGameOver appears anyway (another mod), ReturnToFranchise and CreateEndgameStatsEntity are skipped, the
    //    SGameOver removed and the match ended through RR.
    [HarmonyPatch(typeof(HandleRestaurantQuitEvent), "OnUpdate")]
    public static class SkipVanillaQuitGameOver
    {
        public static bool Prefix(HandleRestaurantQuitEvent __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!RRFeatures.IsMatch(em))
            {
                return true;
            }
            using EntityQuery quits = em.CreateEntityQuery(ComponentType.ReadOnly<CRequestQuitEvent>());
            em.DestroyEntity(quits);
            Debug.Log("[RR] The host abandoned the match: it ends with no winner (no vanilla game over)");
            RrMatchEnd.End(em, -1, "abandoned by the host");
            return false;
        }
    }

    [HarmonyPatch(typeof(CheckGameOverFromLife), "OnUpdate")]
    public static class SkipLivesGameOver
    {
        public static bool Prefix(CheckGameOverFromLife __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(EndDemo), "OnUpdate")]
    public static class SkipDemoGameOver
    {
        public static bool Prefix(EndDemo __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(CreateEndgameStatsEntity), "OnUpdate")]
    public static class SkipEndgameStats
    {
        public static bool Prefix(CreateEndgameStatsEntity __instance) => !RRFeatures.IsMatch(__instance.EntityManager);
    }

    [HarmonyPatch(typeof(ReturnToFranchise), "OnUpdate")]
    public static class SkipPostgame
    {
        public static bool Prefix(ReturnToFranchise __instance)
        {
            EntityManager em = __instance.EntityManager;
            if (!RRFeatures.IsMatch(em))
            {
                return true;
            }
            using EntityQuery gameOver = em.CreateEntityQuery(ComponentType.ReadOnly<SGameOver>());
            string reason = gameOver.CalculateEntityCount() == 1 ? gameOver.GetSingleton<SGameOver>().Reason.ToString() : "?";
            em.DestroyEntity(gameOver);
            Debug.LogWarning($"[RR] A vanilla game over ({reason}) in the match was cancelled; the match ends through RR");
            RrMatchEnd.End(em, -1, $"vanilla game over ({reason})");
            return false;
        }
    }
}
