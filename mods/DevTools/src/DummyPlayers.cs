using System.Collections.Generic;
using Controllers;
using Kitchen;
using KitchenMods;
using Platforms;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace DevTools
{
    // Idle stand-in players for testing player-count features alone. A dummy joins through PlayerManager exactly like a
    // remote player would: PlayerManager.GetPlayer with its own input source (DummySource), then an InstantJoin request.
    // So it gets a real CPlayer entity with the next free CPlayer.Index (respecting any patched MaxPlayers), is placed
    // by the vanilla spawn systems, and counts everywhere the game counts CPlayer entities.
    //
    // Vanilla disconnects an active player after 15 s without input (Player.DeactivationProgress), so every frame this
    // system sends each dummy an empty input update, as a connected but idle remote player's machine would. Removal
    // sends GameStateRequest.Disconnect, the same path as a real player leaving.
    public class DummyPlayers : GenericSystemBase, IModSystem
    {
        // A source no real input source uses (local sources and network peers use small values).
        public static readonly SourceIdentifier DummySource = 0x0D0D0D0D;

        // CPlayer.ID must be unique across all players (RemoveDuplicatedPlayers), so dummies use a high range.
        private const int FirstDummyId = 0x0D0D0000;

        private enum Request
        {
            Add,
            RemoveLast,
        }

        private static readonly Queue<Request> Pending = new Queue<Request>();

        // Updated every frame for the menu.
        public static int PlayerCount;
        public static int DummyCount;

        private EntityQuery _players;
        private PlayerManager _manager;

        public static bool IsHost => Session.NetworkedPlayState == NetworkedPlayState.Host
            || Session.NetworkedPlayState == NetworkedPlayState.NotNetworked;

        public static void RequestAdd()
        {
            Pending.Enqueue(Request.Add);
        }

        public static void RequestRemoveLast()
        {
            Pending.Enqueue(Request.RemoveLast);
        }

        public static bool IsDummy(CPlayer player)
        {
            return player.InputSource == DummySource;
        }

        protected override void Initialise()
        {
            base.Initialise();
            _players = GetEntityQuery(typeof(CPlayer));
            _manager = World.GetExistingSystem<PlayerManager>();
        }

        protected override void OnUpdate()
        {
            List<CPlayer> dummies = new List<CPlayer>();
            using (NativeArray<CPlayer> players = _players.ToComponentDataArray<CPlayer>(Allocator.Temp))
            {
                PlayerCount = players.Length;
                foreach (CPlayer player in players)
                {
                    if (IsDummy(player))
                    {
                        dummies.Add(player);
                    }
                }
            }
            DummyCount = dummies.Count;

            if (!IsHost || _manager == null)
            {
                Pending.Clear();
                return;
            }

            while (Pending.Count > 0)
            {
                switch (Pending.Dequeue())
                {
                    case Request.Add:
                        Add(dummies);
                        break;
                    case Request.RemoveLast:
                        RemoveLast(dummies);
                        break;
                }
            }

            foreach (CPlayer dummy in dummies)
            {
                Send(dummy.ID, GameStateRequest.None);
            }

            AssignDummyColours();
        }

        // Vanilla Player.PickOptimalColour picks the first of 4 hues not used by any player in Players.Main (profile
        // colours), but dummies have no profile, so every dummy (and possibly a real player) ends up with the same
        // colour. Each frame, give any dummy whose hue clashes with another player's CPlayerColour the first free hue of
        // a palette (vanilla's S/V, 8 hues). CPlayerColour is host-authoritative and reaches clients through the normal
        // views, exactly like ChangeColour. Real players are never touched; if no hue is free the dummy keeps its colour.
        private const int PaletteSize = 8;
        private const float HueTolerance = 0.5f / PaletteSize;

        private void AssignDummyColours()
        {
            if (DummyCount == 0)
            {
                return;
            }
            List<float> taken = new List<float>();
            List<(int Index, Entity Entity, float Hue)> dummies = new List<(int, Entity, float)>();
            using (NativeArray<Entity> entities = _players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (!Require(e, out CPlayerColour colour))
                    {
                        continue;
                    }
                    Color.RGBToHSV(colour.Color, out float hue, out _, out _);
                    CPlayer player = GetComponent<CPlayer>(e);
                    if (IsDummy(player))
                    {
                        dummies.Add((player.Index, e, hue));
                    }
                    else
                    {
                        taken.Add(hue);
                    }
                }
            }
            // Lowest index first, so earlier dummies keep their colour and later ones move.
            dummies.Sort((a, b) => a.Index.CompareTo(b.Index));
            foreach ((int _, Entity entity, float hue) in dummies)
            {
                if (!Clashes(taken, hue))
                {
                    taken.Add(hue);
                    continue;
                }
                for (int i = 0; i < PaletteSize; i++)
                {
                    float candidate = (float)i / PaletteSize;
                    if (!Clashes(taken, candidate))
                    {
                        EntityManager.SetComponentData(entity, new CPlayerColour
                        {
                            Color = Color.HSVToRGB(candidate, 0.75f, 0.75f),
                        });
                        taken.Add(candidate);
                        break;
                    }
                }
            }
        }

        private static bool Clashes(List<float> taken, float hue)
        {
            foreach (float t in taken)
            {
                float d = Mathf.Abs(t - hue);
                if (Mathf.Min(d, 1f - d) < HueTolerance)
                {
                    return true;
                }
            }
            return false;
        }

        private void Add(List<CPlayer> dummies)
        {
            int id = FirstDummyId;
            while (dummies.Exists(d => d.ID == id))
            {
                id++;
            }
            if (!_manager.GetPlayer(id, out Player player, true, DummySource))
            {
                Debug.Log("[DevTools] No free player slot (player limit reached)");
                return;
            }
            Send(id, GameStateRequest.InstantJoin);
            dummies.Add(new CPlayer { ID = id, Index = player.Index, InputSource = DummySource });
            Debug.Log($"[DevTools] Added dummy player {id} at index {player.Index}");
        }

        private void RemoveLast(List<CPlayer> dummies)
        {
            if (dummies.Count == 0)
            {
                Debug.Log("[DevTools] No dummy players to remove");
                return;
            }
            CPlayer last = dummies[0];
            foreach (CPlayer d in dummies)
            {
                if (d.Index > last.Index)
                {
                    last = d;
                }
            }
            Send(last.ID, GameStateRequest.Disconnect);
            dummies.Remove(last);
            Debug.Log($"[DevTools] Removed dummy player {last.ID} (index {last.Index})");
        }

        private void Send(int id, GameStateRequest request)
        {
            InputState state = default;
            state.Request = request;
            _manager.HandleNewInputData(new UserInputUpdate
            {
                SourceIdentifier = DummySource,
                Data = new InputUpdateEvent { User = id, State = state },
            });
        }
    }
}
