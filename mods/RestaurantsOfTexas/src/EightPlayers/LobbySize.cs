using HarmonyLib;
using Kitchen.NetworkSupport;
using Photon.Realtime;
using Steamworks.Data;

namespace RestaurantsOfTexas.EightPlayers
{
    // Steam: CreateNewLobby calls SteamMatchmaking.CreateLobbyAsync(4) and then passes the new lobby to the private
    // async SetLobbyJoinCode. A prefix on that method (it runs synchronously at the call, before the first await) raises
    // the lobby's member limit. Lobby.MaxMembers' setter calls SetLobbyMemberLimit on the lobby's ID, so setting it on
    // the copy passed in is enough. SetLobbyJoinCode is only called from CreateNewLobby.
    [HarmonyPatch(typeof(SteamNetworkService), "SetLobbyJoinCode")]
    public static class SteamLobbySizePatch
    {
        public static void Prefix(Lobby lobby)
        {
            int limit = PlayerLimit.Current;
            if (limit != PlayerLimit.Vanilla)
            {
                lobby.MaxMembers = limit;
            }
        }
    }

    // Photon: CreateNewLobby builds RoomOptions { MaxPlayers = 4 } inside a lambda in an async method, then calls
    // LoadBalancingClient.OpCreateRoom with it. Rather than transpile the compiler-generated lambda, patch OpCreateRoom
    // itself: PlateUp only creates rooms from that one place, and this sees the finished options object.
    [HarmonyPatch(typeof(LoadBalancingClient), nameof(LoadBalancingClient.OpCreateRoom))]
    public static class PhotonLobbySizePatch
    {
        public static void Prefix(EnterRoomParams __0)
        {
            if (__0?.RoomOptions != null && PlayerLimit.Current == PlayerLimit.Raised)
            {
                __0.RoomOptions.MaxPlayers = PlayerLimit.Raised;
            }
        }
    }
}
