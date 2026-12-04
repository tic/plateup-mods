using System.Collections.Generic;
using System.Linq;
using AutomationPhase2.GrabberEditing;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace AutomationPhase2.Testing
{
    // Test hooks for the smart grabber picker (MechChef `call`). Inert unless called. Players are numbered by CPlayer.ID
    // order, smart grabbers by position (x, then z).
    public static class PickerTest
    {
        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // Opens a picker for player p on the smart grabber nearest (x, z) through the same host path hold-Act uses.
        // opened false: refused (the player already has one open, or another player is editing that grabber).
        public static Dictionary<string, object> Open(int p, float x, float z)
        {
            EntityManager em = Em;
            List<Entity> players = Players(em);
            List<Entity> grabbers = Grabbers(em);
            if (p < 0 || p >= players.Count || grabbers.Count == 0)
            {
                return new Dictionary<string, object> { ["ok"] = false, ["players"] = players.Count, ["grabbers"] = grabbers.Count };
            }
            Vector3 at = new Vector3(x, 0f, z);
            Entity g = grabbers.OrderBy(e => Vector3.Distance(em.GetComponentData<CPosition>(e).Position, at)).First();
            int session = PickerState.TryOpen(em, em.GetComponentData<CPlayer>(players[p]).ID, g, Time.realtimeSinceStartup);
            return new Dictionary<string, object> { ["ok"] = true, ["grabber"] = grabbers.IndexOf(g), ["session"] = session, ["opened"] = session != 0 };
        }

        // Whether player p's open picker lists the item (by GDO name), as the host sends it.
        public static Dictionary<string, object> Has(int p, string item)
        {
            EntityManager em = Em;
            List<Entity> players = Players(em);
            SmartGrabberPickerView.UpdateView system = World.DefaultGameObjectInjectionWorld.GetExistingSystem<SmartGrabberPickerView.UpdateView>();
            int id = GameData.Main.Get<Item>().FirstOrDefault(i => i.name == item)?.ID ?? 0;
            foreach ((Entity _, CSmartGrabberPicker s) in PickerState.All(em))
            {
                if (p >= 0 && p < players.Count && em.GetComponentData<CPlayer>(players[p]).ID == s.Player)
                {
                    int[] available = system?.AvailableFor(s.Session);
                    return new Dictionary<string, object> { ["open"] = true, ["known"] = id != 0, ["sent"] = available != null, ["has"] = available != null && available.Contains(id) };
                }
            }
            return new Dictionary<string, object> { ["open"] = false, ["known"] = id != 0, ["sent"] = false, ["has"] = false };
        }

        // Every open picker and the item list the host sends for it (empty until the view system has run once).
        //   open, detail ("p0:g1:n42 ..."), and per player index pN: names (space-joined item names), count.
        public static Dictionary<string, object> Report()
        {
            EntityManager em = Em;
            List<Entity> players = Players(em);
            List<Entity> grabbers = Grabbers(em);
            SmartGrabberPickerView.UpdateView system = World.DefaultGameObjectInjectionWorld.GetExistingSystem<SmartGrabberPickerView.UpdateView>();
            var r = new Dictionary<string, object>();
            var detail = new List<string>();
            List<(Entity Entity, CSmartGrabberPicker State)> open = PickerState.All(em);
            foreach ((Entity _, CSmartGrabberPicker s) in open)
            {
                int pi = players.FindIndex(e => em.GetComponentData<CPlayer>(e).ID == s.Player);
                int gi = grabbers.IndexOf(s.Grabber);
                int[] available = system?.AvailableFor(s.Session) ?? new int[0];
                List<string> names = available.Select(id => GameData.Main.TryGet(id, out Item i) ? i.name : id.ToString()).OrderBy(n => n).ToList();
                detail.Add($"p{pi}:g{gi}:n{available.Length}");
                r[$"p{pi}"] = new Dictionary<string, object> { ["grabber"] = gi, ["count"] = available.Length, ["names"] = " " + string.Join(" ", names) + " " };
            }
            r["open"] = open.Count;
            r["grabbers"] = grabbers.Count;
            r["detail"] = string.Join(" ", detail);
            return r;
        }

        public static int CloseAll()
        {
            EntityManager em = Em;
            List<(Entity Entity, CSmartGrabberPicker State)> open = PickerState.All(em);
            foreach ((Entity e, CSmartGrabberPicker _) in open)
            {
                em.DestroyEntity(e);
            }
            return open.Count;
        }

        private static List<Entity> Players(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return all.OrderBy(e => em.GetComponentData<CPlayer>(e).ID).ToList();
        }

        private static List<Entity> Grabbers(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CConveyPushItems>(), ComponentType.ReadOnly<CPosition>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return all.Where(e => em.GetComponentData<CConveyPushItems>(e).GrabSpecificType && !em.HasComponent<CApplianceBlueprint>(e))
                .OrderBy(e => em.GetComponentData<CPosition>(e).Position.x).ThenBy(e => em.GetComponentData<CPosition>(e).Position.z).ToList();
        }
    }
}
