using System.Collections.Generic;
using System.Reflection;
using Controllers;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using Kitchen.NetworkSupport;
using Platforms;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // The pause menu's Abandon in a match (user request 2026-12-03).
    //
    // Vanilla: every machine's pause menu (MainMenu, Kitchen scene) has Abandon. It sends GameStateRequest.QuitSection
    // through the player's input; the host's PlayerManager.HandleRequest opens the shared AbandonRestaurant popup, and
    // Accept (any player's input) adds CRequestQuitEvent, which ends the run for everyone.
    //
    // RR:
    //  - The host (or a player on the host's machine): unchanged. The popup is the confirm; Accept ends the match for
    //    everyone with no winner (SkipVanillaQuitGameOver): results, then HQ.
    //  - A client: Abandon opens RrAbandonMenu, a confirm page in the client's own pause view (nobody else sees it). On
    //    confirm the client sends QuitSection as vanilla does, then leaves the session the way vanilla's "Disconnect"
    //    does (Session.SwitchToLocalOnlySession: back to its own HQ) after LeaveDelaySeconds, so the request goes out
    //    first. The host, on a QuitSection from a remote source in a match, opens no popup: RrAbandon.Leave takes every
    //    player of that source out of the match (crew -1, roster entry -1 so a rejoin spectates), eliminates any truck
    //    left with no crew at once (RrElimination.Abandoned, no crew-left grace), and kicks the source as a backstop.
    //    A disconnect without Abandon (crash, network) still gets the crew-left grace period.
    public static class RrAbandon
    {
        public const float LeaveDelaySeconds = 1f;

        private static float _leaveAt = -1f;

        // Client: after the confirm. The request reaches the host with the next input update.
        public static void ClientConfirm(int player)
        {
            InputSourceIdentifier.DefaultInputSource.MakeRequest(player, GameStateRequest.QuitSection);
            _leaveAt = Time.unscaledTime + LeaveDelaySeconds;
            Debug.Log($"[RR] Abandon: player {player} leaves the match (request sent to the host)");
        }

        // Client, every frame while a match lot exists (ClientMatch).
        public static void ClientTick()
        {
            if (_leaveAt < 0f || Time.unscaledTime < _leaveAt)
            {
                return;
            }
            _leaveAt = -1f;
            if (Session.NetworkedPlayState == NetworkedPlayState.Client)
            {
                Debug.Log("[RR] Abandon: leaving the host's session");
                Session.SwitchToLocalOnlySession();
            }
        }

        public static void ClientReset() => _leaveAt = -1f;

        // Host: players leave the match by abandoning. Returns, per truck they crewed, whether it was eliminated.
        public static Dictionary<int, bool> Leave(EntityManager em, List<Entity> players, string who)
        {
            var result = new Dictionary<int, bool>();
            if (!RrMatchRecord.TryGet(em, out SRrMatch match))
            {
                return result;
            }
            var leaving = new HashSet<Entity>(players);
            foreach (Entity e in players)
            {
                if (!em.Exists(e) || !em.HasComponent<CPlayer>(e))
                {
                    continue;
                }
                int id = em.GetComponentData<CPlayer>(e).ID;
                int truck = -1;
                if (em.HasComponent<CRrCrew>(e))
                {
                    CRrCrew crew = em.GetComponentData<CRrCrew>(e);
                    if (crew.MatchId == match.MatchId)
                    {
                        truck = crew.Truck;
                    }
                }
                if (em.HasComponent<CRrCrew>(e))
                {
                    em.SetComponentData(e, new CRrCrew { Truck = -1, MatchId = match.MatchId });
                }
                else
                {
                    em.AddComponentData(e, new CRrCrew { Truck = -1, MatchId = match.MatchId });
                }
                ClearRoster(em, match.MatchId, id);
                Debug.Log($"[RR] Player {id} abandoned the match ({who}){(truck >= 0 ? $", leaving truck {truck}" : "")}");
                if (truck >= 0)
                {
                    result[truck] = false;
                }
            }
            if (match.Ended)
            {
                return result;
            }
            var trucks = new List<int>(result.Keys);
            foreach (int t in trucks)
            {
                int crewLeft = CrewOf(em, match.MatchId, t, leaving);
                Entity truck = RrTrucks.Find(em, t);
                if (crewLeft > 0)
                {
                    Debug.Log($"[RR] Truck {t} keeps {crewLeft} crew after the abandon");
                }
                else if (truck != Entity.Null && RrTrucks.IsContestant(em, truck) && !RrTrucks.IsEliminated(em, truck))
                {
                    Debug.Log($"[RR] Truck {t}'s whole crew abandoned: eliminated now (no crew-left grace)");
                    result[t] = RrTrucks.Eliminate(em, truck, RrElimination.Abandoned);
                }
            }
            return result;
        }

        private static int CrewOf(EntityManager em, int matchId, int truck, HashSet<Entity> except)
        {
            int count = 0;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CRrCrew>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                CRrCrew c = em.GetComponentData<CRrCrew>(e);
                if (!except.Contains(e) && c.MatchId == matchId && c.Truck == truck)
                {
                    count++;
                }
            }
            return count;
        }

        // The roster entry keeps the player but no truck: if they rejoin, AssignCrews makes them a spectator.
        private static void ClearRoster(EntityManager em, int matchId, int playerId)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<CRrRosterEntry>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                CRrRosterEntry r = em.GetComponentData<CRrRosterEntry>(e);
                if (r.MatchId == matchId && r.PlayerId == playerId)
                {
                    r.Truck = -1;
                    em.SetComponentData(e, r);
                }
            }
        }

        // Host: the player entities of one input source.
        public static List<Entity> PlayersOf(EntityManager em, SourceIdentifier source)
        {
            var list = new List<Entity>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (em.GetComponentData<CPlayer>(e).InputSource == source)
                {
                    list.Add(e);
                }
            }
            return list;
        }
    }

    // Host: a client's Abandon (QuitSection from a remote input source) in a match takes that machine's players out
    // instead of opening the shared AbandonRestaurant popup. The host's own requests keep vanilla's popup.
    [HarmonyPatch(typeof(PlayerManager), "HandleRequest")]
    public static class ClientAbandonRequest
    {
        public static bool Prefix(PlayerManager __instance, Player player, GameStateRequest request)
        {
            if (request != GameStateRequest.QuitSection || player == null)
            {
                return true;
            }
            EntityManager em = __instance.EntityManager;
            if (!RRFeatures.IsMatch(em))
            {
                return true;
            }
            SourceIdentifier source = player.Identifier.InputSource;
            if (source == InputSourceIdentifier.Identifier)
            {
                return true;
            }
            RrAbandon.Leave(em, RrAbandon.PlayersOf(em, source), $"client, input source {source}");
            Session.KickRequests.Add(source);
            return false;
        }
    }

    // Client: Abandon in a match opens the confirm page instead of sending the request straight away.
    [HarmonyPatch(typeof(PlayerPauseView), "PerformAction")]
    public static class ClientAbandonConfirm
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly MethodInfo SetMenu = typeof(LocalMenuView<MenuAction>).GetMethod("SetMenu", Flags);

        public static bool Prefix(PlayerPauseView __instance, MenuAction action)
        {
            if (action.PauseAction != PauseMenuAction.AbandonRestaurant || !Identity.ClientMatch.Active
                || Session.NetworkedPlayState != NetworkedPlayState.Client || SetMenu == null)
            {
                return true;
            }
            SetMenu.Invoke(__instance, new object[] { typeof(RrAbandonMenu), false, false });
            return false;
        }
    }

    // The client's confirm page (registered in the pause view: PauseMenuPreferencesesMenu.RegisterUsableMenu).
    public class RrAbandonMenu : Menu<MenuAction>
    {
        public RrAbandonMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
        }

        public override void Setup(int player_id)
        {
            AddLabel("Abandon the match?");
            AddInfo("You leave the game. If nobody is left on your truck, it is eliminated.");
            New<SpacerElement>();
            AddButton(Localisation["MENU_ABANDON"], _ =>
            {
                RrAbandon.ClientConfirm(player_id);
                RequestAction(new MenuAction(PauseMenuAction.CloseMenu));
            });
            AddButton(Localisation["MENU_BACK_SETTINGS"], _ => RequestAction(new MenuAction(PauseMenuAction.Back)));
        }
    }
}

namespace RollingRivals.Match
{
    // Test hooks for MechChef's `call` (it can only be the host): what the host does when a client's Abandon request
    // arrives (RrAbandon.Leave), for one player of a truck, without the kick (scripted players share the host's source).
    public static class AbandonTestHooks
    {
        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // The player of this truck with the highest CPlayer.Index abandons. Keys: player (ID, -1 if the truck had no
        // crew), truck, eliminated (this call took the truck out), crewLeft, out (the truck is eliminated now).
        public static Dictionary<string, object> ClientAbandon(int truck)
        {
            EntityManager em = Em;
            var r = new Dictionary<string, object> { ["player"] = -1, ["truck"] = truck, ["eliminated"] = false };
            if (!RrMatchRecord.TryGet(em, out SRrMatch match))
            {
                return r;
            }
            Entity pick = Entity.Null;
            int best = int.MinValue;
            int crew = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CRrCrew>()))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    CRrCrew c = em.GetComponentData<CRrCrew>(e);
                    if (c.MatchId != match.MatchId || c.Truck != truck)
                    {
                        continue;
                    }
                    crew++;
                    int index = em.GetComponentData<CPlayer>(e).Index;
                    if (index > best)
                    {
                        best = index;
                        pick = e;
                    }
                }
            }
            if (pick != Entity.Null)
            {
                r["player"] = em.GetComponentData<CPlayer>(pick).ID;
                Dictionary<int, bool> res = RrAbandon.Leave(em, new List<Entity> { pick }, "test hook");
                r["eliminated"] = res.TryGetValue(truck, out bool el) && el;
                crew--;
            }
            r["crewLeft"] = crew;
            Entity t = RrTrucks.Find(em, truck);
            r["out"] = t != Entity.Null && RrTrucks.IsEliminated(em, t);
            return r;
        }
    }
}
