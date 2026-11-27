using System.Collections.Generic;
using Controllers;
using Kitchen;
using Unity.Entities;
using UnityEngine;

namespace TestHarness
{
    // Players the harness creates and drives. Both kinds join through PlayerManager like real players
    // (GetPlayer + InstantJoin, as DevTools' dummies do) and get one InputState per frame through
    // PlayerManager.HandleNewInputData, the same entry point local and network input use. That keeps them alive
    // (vanilla drops a player after 15 s without input) and feeds CInputData, which host ECS interaction reads.
    //
    // - "dummy": own input source (0x7E57D00D). Every machine sees it as a remote player, so its PlayerView follows
    //   CPosition: it can be teleported and can Act/Grab, but movement input does not walk it.
    // - "local": the local machine's input source (InputSourceIdentifier.Identifier) with an ID the real InputSource
    //   doesn't own. PlayerView treats it as "my player", and PlayerWalkingComponent falls back to the ECS movement
    //   input when the input source has no data for that ID, so it should walk with real physics (unverified until
    //   the Phase 0 probe).
    internal sealed class ScriptedPlayer
    {
        public int Id;
        public int Source;
        public string Kind;
        public World World;

        public Vector2 Movement;        // camera-relative input, set by move/walk each frame
        public Vector3? WalkTarget;
        public Vector3 WorldDirection;  // world-space direction for timed moves
        public float MoveUntil;
        public readonly Dictionary<string, ButtonScript> Buttons = new Dictionary<string, ButtonScript>();
    }

    // A button over time: press -> held -> (released after hold time) -> up.
    internal sealed class ButtonScript
    {
        public ButtonState State = ButtonState.Up;
        public float ReleaseAt = -1f;
    }

    internal static class ScriptedPlayers
    {
        public const int DummySource = 0x7E57D00D;
        private const int FirstId = 0x7E570000;

        public static readonly List<ScriptedPlayer> List = new List<ScriptedPlayer>();

        public static PlayerManager Manager => Game.HasWorld ? Game.World.GetExistingSystem<PlayerManager>() : null;

        // idOffset: the player ID as an offset from FirstId (a never-seen ID makes a new player; a removed one's ID makes
        // it rejoin). Null: the lowest ID no scripted player has.
        public static string Add(string kind, int? idOffset = null)
        {
            PlayerManager pm = Manager;
            if (pm == null)
            {
                return "no game world (run new_game first)";
            }
            if (!Game.IsHost)
            {
                return "not host";
            }
            int source = kind == "local" ? (int)InputSourceIdentifier.Identifier : DummySource;
            int id = FirstId + (idOffset ?? 0);
            if (idOffset != null && List.Exists(p => p.Id == id))
            {
                return $"a scripted player with id offset {idOffset} is already in the game";
            }
            while (idOffset == null && List.Exists(p => p.Id == id))
            {
                id++;
            }
            if (!pm.GetPlayer(id, out Player player, true, source))
            {
                return "no free player slot (player limit reached)";
            }
            ScriptedPlayer sp = new ScriptedPlayer { Id = id, Source = source, Kind = kind, World = Game.World };
            List.Add(sp);
            Send(pm, sp, new InputState { Request = GameStateRequest.InstantJoin });
            Debug.Log($"{Harness.Prefix} Added {kind} player {id} at index {player.Index}");
            return null;
        }

        public static string Remove(int index)
        {
            if (index < 0 || index >= List.Count)
            {
                return $"no scripted player {index}";
            }
            ScriptedPlayer sp = List[index];
            PlayerManager pm = Manager;
            if (pm != null)
            {
                Send(pm, sp, new InputState { Request = GameStateRequest.Disconnect });
            }
            List.RemoveAt(index);
            return null;
        }

        public static ScriptedPlayer Get(int index) => index >= 0 && index < List.Count ? List[index] : null;

        public static bool TryGetEntity(ScriptedPlayer sp, out Entity entity)
        {
            entity = Entity.Null;
            if (!Game.HasWorld)
            {
                return false;
            }
            foreach (Entity e in Game.All(ComponentType.ReadOnly<CPlayer>()))
            {
                if (Game.EM.GetComponentData<CPlayer>(e).ID == sp.Id)
                {
                    entity = e;
                    return true;
                }
            }
            return false;
        }

        public static bool TryGetPosition(ScriptedPlayer sp, out Vector3 position)
        {
            position = default;
            if (!TryGetEntity(sp, out Entity e) || !Game.EM.HasComponent<CPosition>(e))
            {
                return false;
            }
            position = Game.EM.GetComponentData<CPosition>(e).Position;
            return true;
        }

        public static void Teleport(ScriptedPlayer sp, Vector3 position)
        {
            if (TryGetEntity(sp, out Entity e))
            {
                // The CPosition(Vector3) constructor sets ForceSnap, which the owning PlayerView honours too.
                Game.EM.SetComponentData(e, new CPosition(position));
            }
        }

        public static void Press(ScriptedPlayer sp, string button, float holdSeconds)
        {
            if (!sp.Buttons.TryGetValue(button, out ButtonScript b))
            {
                b = new ButtonScript();
                sp.Buttons[button] = b;
            }
            b.State = ButtonState.Pressed;
            b.ReleaseAt = holdSeconds < 0 ? -1f : Time.realtimeSinceStartup + holdSeconds;
        }

        public static void Release(ScriptedPlayer sp, string button)
        {
            if (sp.Buttons.TryGetValue(button, out ButtonScript b) && b.State != ButtonState.Up)
            {
                b.State = ButtonState.Released;
                b.ReleaseAt = -1f;
            }
        }

        // World-space direction (x, z) to the camera-relative input vector PlayerWalkingComponent expects: it moves
        // along camera_up * input.y + camera_right * input.x, both projected onto the ground plane.
        public static Vector2 WorldToInput(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f)
            {
                return Vector2.zero;
            }
            Camera cam = Camera.main;
            Vector3 up = Vector3.ProjectOnPlane(cam != null ? cam.transform.forward : Vector3.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(cam != null ? cam.transform.right : Vector3.right, Vector3.up).normalized;
            float det = (right.x * up.z) - (up.x * right.z);
            if (Mathf.Abs(det) < 1e-4f)
            {
                return new Vector2(dir.x, dir.z).normalized;
            }
            float ix = ((dir.x * up.z) - (up.x * dir.z)) / det;
            float iy = ((right.x * dir.z) - (dir.x * right.z)) / det;
            Vector2 input = new Vector2(ix, iy);
            return input.normalized;
        }

        // Every frame: drop players from old worlds, steer walks, advance buttons, send one input update each.
        public static void Tick()
        {
            World world = Game.World;
            List.RemoveAll(p => p.World != world);
            PlayerManager pm = Manager;
            if (pm == null || List.Count == 0)
            {
                return;
            }
            float now = Time.realtimeSinceStartup;
            foreach (ScriptedPlayer sp in List)
            {
                Vector2 move = Vector2.zero;
                if (sp.WalkTarget.HasValue && TryGetPosition(sp, out Vector3 pos))
                {
                    move = WorldToInput(sp.WalkTarget.Value - pos);
                }
                else if (now < sp.MoveUntil)
                {
                    move = sp.WorldDirection.sqrMagnitude > 0f ? WorldToInput(sp.WorldDirection) : sp.Movement;
                }
                InputState state = new InputState
                {
                    Movement = move,
                    InteractAction = Advance(sp, "act", now),
                    GrabAction = Advance(sp, "grab", now),
                    SecondaryAction1 = Advance(sp, "secondary1", now),
                    SecondaryAction2 = Advance(sp, "secondary2", now),
                    StopMoving = Advance(sp, "stop", now),
                    Request = GameStateRequest.None,
                };
                Send(pm, sp, state);
            }
        }

        private static ButtonState Advance(ScriptedPlayer sp, string name, float now)
        {
            if (!sp.Buttons.TryGetValue(name, out ButtonScript b))
            {
                return ButtonState.Up;
            }
            ButtonState current = b.State;
            switch (b.State)
            {
                case ButtonState.Pressed:
                    b.State = ButtonState.Held;
                    break;
                case ButtonState.Held:
                    if (b.ReleaseAt >= 0f && now >= b.ReleaseAt)
                    {
                        b.State = ButtonState.Released;
                    }
                    break;
                case ButtonState.Released:
                    b.State = ButtonState.Up;
                    break;
            }
            return current;
        }

        private static void Send(PlayerManager pm, ScriptedPlayer sp, InputState state)
        {
            pm.HandleNewInputData(new UserInputUpdate
            {
                SourceIdentifier = sp.Source,
                Data = new InputUpdateEvent { User = sp.Id, State = state },
            });
        }
    }
}
