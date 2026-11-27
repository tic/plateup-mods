using System.Collections.Generic;
using Kitchen;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace TestHarness
{
    // Acting on things through the real interaction pipeline: the scripted player is placed on a free tile next to
    // the target, facing it, and presses a button. Vanilla AttemptInteraction then picks the target (player position
    // + facing x InteractionOffset, nearest interactive in range) exactly as for a human player.
    internal sealed partial class Commands
    {
        private static readonly Vector3[] Sides = { new Vector3(0, 0, -1), new Vector3(0, 0, 1), new Vector3(-1, 0, 0), new Vector3(1, 0, 0) };

        private static HashSet<(int, int)> OccupiedTiles()
        {
            HashSet<(int, int)> tiles = new HashSet<(int, int)>();
            foreach (Entity e in Game.All(ComponentType.ReadOnly<CAppliance>(), ComponentType.ReadOnly<CPosition>()))
            {
                Vector3 p = Game.EM.GetComponentData<CPosition>(e).Position;
                tiles.Add((Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z)));
            }
            return tiles;
        }

        // Free neighbouring tile closest to the player, or a given side.
        private static Vector3? StandTile(Vector3 target, Vector3 playerPos, JToken side)
        {
            if (side is JArray s)
            {
                return target + new Vector3((float)s[0], 0f, (float)s[1]);
            }
            HashSet<(int, int)> occupied = OccupiedTiles();
            // "sameRoom": the nearest free side tile in the target's own room, so the player is never put behind a wall
            // from it (vanilla TileManager.CanReach needs the same room or a door/hatch between them).
            if (side != null && side.Type == JTokenType.String && (string)side == "sameRoom")
            {
                TileManager tiles = Game.World.GetExistingSystem<TileManager>();
                int room = tiles != null ? tiles.GetRoom(target) : 0;
                Vector3? inRoom = null;
                foreach (Vector3 d in Sides)
                {
                    Vector3 t = target + d;
                    if (tiles == null || occupied.Contains((Mathf.RoundToInt(t.x), Mathf.RoundToInt(t.z))) || tiles.GetRoom(t) != room)
                    {
                        continue;
                    }
                    if (inRoom == null || Vector3.Distance(t, playerPos) < Vector3.Distance(inRoom.Value, playerPos))
                    {
                        inRoom = t;
                    }
                }
                return inRoom;
            }
            Vector3? best = null;
            float bestDistance = float.MaxValue;
            foreach (Vector3 d in Sides)
            {
                Vector3 t = target + d;
                if (occupied.Contains((Mathf.RoundToInt(t.x), Mathf.RoundToInt(t.z))))
                {
                    continue;
                }
                float dist = Vector3.Distance(t, playerPos);
                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    best = t;
                }
            }
            // Boxed in on all four sides (a table with its chairs): players also reach diagonally, so use the free
            // diagonal tile nearest the player.
            if (best == null)
            {
                List<Vector3> sides = FreeSides(target, playerPos);
                if (sides.Count > 0)
                {
                    best = sides[0];
                }
            }
            return best;
        }

        private static void PlaceFacing(ScriptedPlayer sp, Vector3 stand, Vector3 target)
        {
            if (!ScriptedPlayers.TryGetEntity(sp, out Entity e))
            {
                return;
            }
            Vector3 face = target - stand;
            face.y = 0f;
            quaternion rot = quaternion.LookRotationSafe(new float3(face.x, 0f, face.z), new float3(0f, 1f, 0f));
            Game.EM.SetComponentData(e, new CPosition(stand, rot));
        }

        private static bool TryFindTarget(JObject a, out Entity entity, out Vector3 pos, out string error)
        {
            entity = Entity.Null;
            pos = default;
            error = null;
            if (a["pos"] != null)
            {
                pos = ReadPosition(a["pos"]);
                pos = new Vector3(Mathf.Round(pos.x), 0f, Mathf.Round(pos.z));
                return true;
            }
            string component = a.Value<string>("component");
            if (component == null)
            {
                error = "interact needs pos [x, z] or component (type name; the first entity with it is used)";
                return false;
            }
            entity = FindEntity(new JObject { ["component"] = component, ["where"] = a["where"], ["with"] = a["with"], ["index"] = a["index"] }, out error);
            if (entity == Entity.Null)
            {
                return false;
            }
            if (!Game.EM.HasComponent<CPosition>(entity))
            {
                error = $"the {component} entity has no position";
                return false;
            }
            pos = Game.EM.GetComponentData<CPosition>(entity).Position;
            pos = new Vector3(Mathf.Round(pos.x), 0f, Mathf.Round(pos.z));
            return true;
        }

        // interact {player, pos:[x,z] | component, index?, button? (act|grab), side?:[dx,dz], hold?}
        private Result Interact(JObject a)
        {
            ScriptedPlayer sp = Player(a, out Result error);
            if (sp == null)
            {
                return error;
            }
            if (!TryFindTarget(a, out Entity target, out Vector3 pos, out string findError))
            {
                return Result.Fail(findError);
            }
            ScriptedPlayers.TryGetPosition(sp, out Vector3 playerPos);
            Vector3? stand = StandTile(pos, playerPos, a["side"]);
            if (stand == null)
            {
                return Result.Fail($"no free tile next to ({pos.x}, {pos.z})");
            }
            string button = a.Value<string>("button") ?? "act";
            float hold = a.Value<float?>("hold") ?? 0f;
            PlaceFacing(sp, stand.Value, pos);
            int phase = 0;
            int frame = Harness.Frame;
            float releaseAt = 0f;
            return Result.Wait(() =>
            {
                switch (phase)
                {
                    case 0:
                        if (Harness.Frame < frame + 4)
                        {
                            return Result.Pending;
                        }
                        ScriptedPlayers.Press(sp, button, hold);
                        releaseAt = Time.realtimeSinceStartup + hold;
                        frame = Harness.Frame;
                        phase = 1;
                        return Result.Pending;
                    default:
                        if (Harness.Frame < frame + 6 || Time.realtimeSinceStartup < releaseAt + 0.1f)
                        {
                            return Result.Pending;
                        }
                        JObject o = PlayerState(sp);
                        o["stand"] = Values.Vec(stand.Value);
                        o["target"] = Values.Vec(pos);
                        if (target != Entity.Null)
                        {
                            o["targetEntity"] = Values.ToJson(target);
                            o["targetExists"] = Game.EM.Exists(target);
                        }
                        if (ScriptedPlayers.TryGetEntity(sp, out Entity pe))
                        {
                            // Item or carried appliance (object with kind/id/name), null when empty.
                            o["held"] = Held.Describe(pe);
                        }
                        return Result.Success(o);
                }
            });
        }

        // Free neighbouring tiles of a target, nearest to the player first.
        private static List<Vector3> FreeSides(Vector3 target, Vector3 playerPos)
        {
            HashSet<(int, int)> occupied = OccupiedTiles();
            List<Vector3> sides = new List<Vector3>();
            foreach (Vector3 d in Sides)
            {
                Vector3 t = target + d;
                if (!occupied.Contains((Mathf.RoundToInt(t.x), Mathf.RoundToInt(t.z))))
                {
                    sides.Add(t);
                }
            }
            sides.Sort((x, y) => Vector3.Distance(x, playerPos).CompareTo(Vector3.Distance(y, playerPos)));
            // Players also reach diagonally (AttemptInteraction aims along any facing), so free diagonal tiles come last.
            foreach (Vector3 d in new[] { new Vector3(-1, 0, -1), new Vector3(1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1) })
            {
                Vector3 t = target + d;
                if (!occupied.Contains((Mathf.RoundToInt(t.x), Mathf.RoundToInt(t.z))))
                {
                    sides.Add(t);
                }
            }
            return sides;
        }

        // open_parcels {player?}: acts on every parcel (CPreventStartDayPost) in turn, as a player would. A free
        // neighbouring tile can be on the far side of a wall (no reach), so each free side is tried until the parcel opens.
        private Result OpenParcels(JObject a)
        {
            ScriptedPlayer sp = Player(a, out Result error);
            if (sp == null)
            {
                return error;
            }
            List<Entity> parcels = Game.All(ComponentType.ReadOnly<CPreventStartDayPost>(), ComponentType.ReadOnly<CPosition>());
            JArray report = new JArray();
            int i = -1;
            int phase = 0;
            int frame = 0;
            float giveUpAt = 0f;
            Vector3 pos = default;
            List<Vector3> sides = null;
            int side = 0;
            return Result.Wait(() =>
            {
                if (phase == 0)
                {
                    i++;
                    if (i >= parcels.Count)
                    {
                        int left = Game.Count<CPreventStartDayPost>();
                        return Result.Success(new JObject { ["parcels"] = parcels.Count, ["remaining"] = left, ["details"] = report });
                    }
                    if (!Game.EM.Exists(parcels[i]))
                    {
                        return Result.Pending;
                    }
                    pos = Game.EM.GetComponentData<CPosition>(parcels[i]).Position;
                    pos = new Vector3(Mathf.Round(pos.x), 0f, Mathf.Round(pos.z));
                    ScriptedPlayers.TryGetPosition(sp, out Vector3 pp);
                    sides = FreeSides(pos, pp);
                    side = 0;
                    phase = 1;
                }
                if (phase == 1)
                {
                    if (side >= sides.Count)
                    {
                        report.Add(new JObject { ["pos"] = Values.Vec(pos), ["opened"] = false, ["triedSides"] = sides.Count });
                        phase = 0;
                        return Result.Pending;
                    }
                    PlaceFacing(sp, sides[side], pos);
                    frame = Harness.Frame;
                    phase = 2;
                    return Result.Pending;
                }
                if (phase == 2)
                {
                    if (Harness.Frame < frame + 4)
                    {
                        return Result.Pending;
                    }
                    ScriptedPlayers.Press(sp, "act", 0f);
                    giveUpAt = Time.realtimeSinceStartup + 0.75f;
                    phase = 3;
                    return Result.Pending;
                }
                if (!Game.EM.Exists(parcels[i]))
                {
                    report.Add(new JObject { ["pos"] = Values.Vec(pos), ["opened"] = true, ["from"] = Values.Vec(sides[side]) });
                    phase = 0;
                }
                else if (Time.realtimeSinceStartup > giveUpAt)
                {
                    side++;
                    phase = 1;
                }
                return Result.Pending;
            });
        }
    }
}
