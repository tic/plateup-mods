using System.Reflection;
using Controllers;
using Kitchen;
using Newtonsoft.Json.Linq;
using Unity.Entities;
using UnityEngine;

namespace TestHarness
{
    // inspect_player {player}: what the ECS and the player's view each think, for debugging scripted movement.
    internal sealed partial class Commands
    {
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // wait_until {what: scene|players, path, op?, value}: polls a dump until path op value holds. path is a
        // Newtonsoft SelectToken path into the dump (e.g. "popupsOpen", "players[1].pos.z").
        private Result WaitUntil(JObject a)
        {
            string what = a.Value<string>("what") ?? "scene";
            string path = a.Value<string>("path");
            string op = a.Value<string>("op") ?? "==";
            JToken want = a["value"];
            if (path == null || want == null)
            {
                return Result.Fail("wait_until needs path and value");
            }
            JToken last = null;
            return Result.Wait(() =>
            {
                JToken dump = what == "players" ? new JObject { ["players"] = Dump.Players() } : (JToken)Dump.Scene();
                last = dump.SelectToken(path);
                return last != null && Compare(last, op, want) ? Result.Success(dump) : Result.Pending;
            }, () => new JObject { ["path"] = path, ["last"] = last });
        }

        private static bool Compare(JToken actual, string op, JToken want)
        {
            if (op == "==" || op == "!=")
            {
                bool eq = string.Equals(actual.ToString(), want.ToString(), System.StringComparison.OrdinalIgnoreCase);
                return op == "==" ? eq : !eq;
            }
            double x = actual.Value<double>();
            double y = want.Value<double>();
            switch (op)
            {
                case "<": return x < y;
                case "<=": return x <= y;
                case ">": return x > y;
                case ">=": return x >= y;
                default: return false;
            }
        }

        private Result InspectPlayer(JObject a)
        {
            ScriptedPlayer sp = Player(a, out Result error);
            if (sp == null)
            {
                return error;
            }
            JObject o = PlayerState(sp);
            o["source"] = sp.Source;
            o["localIdentifier"] = (int)InputSourceIdentifier.Identifier;
            if (ScriptedPlayers.TryGetEntity(sp, out Entity e))
            {
                EntityManager em = Game.EM;
                o["CPlayer"] = Values.ToJson(em.GetComponentData<CPlayer>(e));
                if (em.HasComponent<CInputData>(e))
                {
                    o["CInputData"] = Values.ToJson(em.GetComponentData<CInputData>(e));
                }
                o["CPosition"] = Values.ToJson(em.GetComponentData<CPosition>(e));
            }
            JArray views = new JArray();
            foreach (PlayerView view in Object.FindObjectsOfType<PlayerView>())
            {
                object data = typeof(PlayerView).GetField("Data", AnyInstance)?.GetValue(view);
                if (!(data is PlayerView.ViewData vd) || vd.PlayerID != sp.Id)
                {
                    continue;
                }
                JObject v = new JObject
                {
                    ["isMyPlayer"] = Values.ToJson(typeof(PlayerView).GetField("IsMyPlayer", AnyInstance)?.GetValue(view)),
                    ["viewData"] = Values.ToJson(vd),
                    ["transform"] = Values.Vec(view.transform.position),
                };
                object comp = typeof(PlayerView).GetField("PlayerMovementComp", AnyInstance)?.GetValue(view);
                if (comp is Component c && c != null)
                {
                    v["movementComponent"] = c.GetType().Name;
                    v["movementEnabled"] = (c as Behaviour)?.isActiveAndEnabled;
                    foreach (string f in new[] { "MovementVector", "IsMoving", "RootTransform" })
                    {
                        FieldInfo fi = c.GetType().GetField(f, AnyInstance) ?? c.GetType().BaseType?.GetField(f, AnyInstance);
                        object val = fi?.GetValue(c);
                        v[f] = val is Transform t ? (JToken)Values.Vec(t.position) : Values.ToJson(val);
                    }
                    if (c.GetType().GetField("Rigidbody", AnyInstance)?.GetValue(c) is Rigidbody rb && rb != null)
                    {
                        v["rigidbody"] = new JObject
                        {
                            ["kinematic"] = rb.isKinematic,
                            ["position"] = Values.Vec(rb.position),
                            ["velocity"] = Values.Vec(rb.velocity),
                            ["constraints"] = rb.constraints.ToString(),
                            ["sleeping"] = rb.IsSleeping(),
                        };
                    }
                }
                views.Add(v);
            }
            o["views"] = views;
            return Result.Success(o);
        }
    }
}
