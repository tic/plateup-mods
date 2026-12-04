using System.Collections.Generic;
using RollingRivals.Hatch;
using RollingRivals.Match;
using Kitchen;
using KitchenData;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lines
{
    // MechChef hooks for v0.2.1 persuasion (rr-v021-persuasion). Host only; they do nothing unless called.
    public static class PersuasionTestHooks
    {
        private static Entity _sentBack = Entity.Null;

        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // The per-second chance for a line patience (dev override included).
        public static float Chance(float lineRemaining) => PersuadeCustomers.Chance(lineRemaining);

        // A main item of the run's menu that is served in a to-go container: Name and Id ("" / 0 if none).
        public static Dictionary<string, object> MainItem()
        {
            foreach (int id in PersuadeCustomers.MainItems(Em))
            {
                if (ToGo.ApplyToGoServingware.WasDirtying(id) && GameData.Main.TryGet(id, out Item item))
                {
                    return new Dictionary<string, object> { ["Name"] = item.name, ["Id"] = id };
                }
            }
            return new Dictionary<string, object> { ["Name"] = "", ["Id"] = 0 };
        }

        // A to-go main of truck's dish: Name, Id ("" / 0 if none) and Serving, the running trucks that serve it (where a
        // customer persuaded with it goes), as "0,2".
        public static Dictionary<string, object> TruckMain(int truck)
        {
            EntityManager em = Em;
            Entity e = RrTrucks.Find(em, truck);
            int dish = e != Entity.Null ? em.GetComponentData<CRrTruck>(e).Dish : 0;
            using EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CMenuItem>(), ComponentType.ReadOnly<CMenuItemMain>() },
                None = new[] { ComponentType.ReadOnly<CDisabledMenuItem>() },
            });
            using NativeArray<CMenuItem> items = q.ToComponentDataArray<CMenuItem>(Allocator.Temp);
            foreach (CMenuItem m in items)
            {
                if (m.SourceDish == dish && ToGo.ApplyToGoServingware.WasDirtying(m.Item) && GameData.Main.TryGet(m.Item, out Item item))
                {
                    var sources = new HashSet<int>();
                    foreach (CMenuItem o in items)
                    {
                        if (o.Item == m.Item)
                        {
                            sources.Add(o.SourceDish);
                        }
                    }
                    List<int> serving = PersuadeCustomers.TrucksServing(em, sources);
                    return new Dictionary<string, object> { ["Name"] = item.name, ["Id"] = m.Item, ["Serving"] = string.Join(",", serving) };
                }
            }
            return new Dictionary<string, object> { ["Name"] = "", ["Id"] = 0, ["Serving"] = "" };
        }

        // Where to put the player crewing crewTruck (the scenario teleports it there): `distance` tiles from the front customer of rivalTruck's line, in the direction
        // (of 8) that keeps it furthest from every other customer of that line. MinDistance: to the nearest of them.
        public static Dictionary<string, object> StandNear(int crewTruck, int rivalTruck, float distance)
        {
            List<(Entity Group, Vector3 Pos)> line = LinePositions(rivalTruck);
            Entity player = Player(crewTruck);
            if (line.Count == 0 || player == Entity.Null)
            {
                return new Dictionary<string, object> { ["Ok"] = false, ["LineCount"] = line.Count, ["MinDistance"] = -1f };
            }
            return Place(player, line[0].Pos, distance, line);
        }

        // Same, next to the customer SendBack moved.
        public static Dictionary<string, object> StandNearSentBack(int crewTruck, float distance)
        {
            EntityManager em = Em;
            Entity player = Player(crewTruck);
            if (_sentBack == Entity.Null || !em.Exists(_sentBack) || player == Entity.Null || !TryPos(em, _sentBack, out Vector3 at))
            {
                return new Dictionary<string, object> { ["Ok"] = false, ["MinDistance"] = -1f };
            }
            return Place(player, at, distance, new List<(Entity, Vector3)> { (_sentBack, at) });
        }

        // Moves the last persuaded customer back to the back of truck's line (it keeps CRrPersuaded). Its entity index.
        public static int SendBack(int truck)
        {
            EntityManager em = Em;
            Entity group = PersuadeCustomers.LastCustomer;
            if (group == Entity.Null || !em.Exists(group) || !em.HasComponent<CRrInLine>(group))
            {
                return -1;
            }
            RrLines.Join(em, group, truck, Time.time, 1f);
            _sentBack = group;
            Debug.Log($"[RR] Test hook: persuaded customer {group} sent back to truck {truck}'s line");
            return group.Index;
        }

        // Everything a check needs, for the player crewing crewTruck and its rival rivalTruck.
        public static Dictionary<string, object> State(int crewTruck, int rivalTruck)
        {
            EntityManager em = Em;
            Entity last = PersuadeCustomers.LastCustomer;
            bool lastAlive = last != Entity.Null && em.Exists(last) && em.HasComponent<CRrCustomer>(last);
            int lastTruck = lastAlive ? em.GetComponentData<CRrCustomer>(last).Truck : -1;
            float lastLine = lastAlive && em.HasComponent<CRrInLine>(last) ? em.GetComponentData<CRrInLine>(last).LineRemaining : -1f;
            bool lastIsBack = false;
            if (lastAlive && em.HasComponent<CRrInLine>(last))
            {
                int seq = em.GetComponentData<CRrInLine>(last).Seq;
                lastIsBack = true;
                foreach ((Entity g, CRrInLine place) in Customers(lastTruck))
                {
                    if (g != last && place.Seq > seq && !em.HasComponent<CRrPersuaded>(g))
                    {
                        lastIsBack = false;
                    }
                }
            }
            Entity window = RrWindow.Customer(em, rivalTruck);
            Entity player = Player(crewTruck);
            Entity held = player != Entity.Null ? em.GetComponentData<CItemHolder>(player).HeldItem : Entity.Null;
            bool sentAlive = _sentBack != Entity.Null && em.Exists(_sentBack) && em.HasComponent<CRrCustomer>(_sentBack);
            int persuadedNow = 0;
            foreach ((Entity g, CRrInLine _) in Customers(crewTruck))
            {
                persuadedNow += em.HasComponent<CRrPersuaded>(g) ? 1 : 0;
            }
            return new Dictionary<string, object>
            {
                ["Count"] = PersuadeCustomers.Count,
                ["Rolls"] = PersuadeCustomers.Rolls,
                ["Persuaders"] = PersuadeCustomers.LastPersuaders,
                ["Ticks"] = PersuadeCustomers.Ticks,
                ["Candidates"] = PersuadeCustomers.Candidates,
                ["PlayerX"] = player != Entity.Null ? em.GetComponentData<CPosition>(player).Position.x : 0f,
                ["PlayerZ"] = player != Entity.Null ? em.GetComponentData<CPosition>(player).Position.z : 0f,
                ["LastFrom"] = PersuadeCustomers.LastFrom,
                ["LastTo"] = PersuadeCustomers.LastTo,
                ["LastChance"] = PersuadeCustomers.LastChance,
                ["LastDistance"] = PersuadeCustomers.LastDistance,
                ["MaxDistance"] = PersuadeCustomers.MaxDistance,
                ["LastTruck"] = lastTruck,
                ["LastLineRemaining"] = lastLine,
                ["LastIsBack"] = lastIsBack,
                ["LastPersuaded"] = lastAlive && em.HasComponent<CRrPersuaded>(last),
                ["PersuadedInCrewLine"] = persuadedNow,
                ["RivalWindow"] = window == Entity.Null ? -1 : window.Index,
                ["RivalWindowTruck"] = window == Entity.Null ? -1 : em.GetComponentData<CRrCustomer>(window).Truck,
                ["RivalWindowPersuaded"] = window != Entity.Null && em.HasComponent<CRrPersuaded>(window),
                ["RivalLine"] = Customers(rivalTruck).Count,
                ["HeldId"] = held != Entity.Null && em.Exists(held) && em.HasComponent<CItem>(held) ? em.GetComponentData<CItem>(held).ID : 0,
                ["SentBackTruck"] = sentAlive ? em.GetComponentData<CRrCustomer>(_sentBack).Truck : -1,
            };
        }

        // Only spots outside every truck's kitchen and inside the lot: RR snaps a player out of a rival kitchen.
        private static Dictionary<string, object> Place(Entity _, Vector3 at, float distance, List<(Entity Group, Vector3 Pos)> others)
        {
            Lot.RrLot lot = Lot.RrLot.Host(Em);
            Vector3 best = at;
            float bestMin = -1f;
            for (int k = 0; k < 16; k++)
            {
                float a = k * Mathf.PI / 8f;
                Vector3 c = at + (new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance);
                if (lot != null && (lot.Locate(c, out Lot.RrArea area) >= 0 && area == Lot.RrArea.Truck
                    || c.x < lot.Bounds.MinX || c.x > lot.Bounds.MaxX || c.z < lot.Bounds.MinY || c.z > lot.Bounds.MaxY))
                {
                    continue;
                }
                float min = float.MaxValue;
                foreach ((Entity _, Vector3 pos) in others)
                {
                    Vector3 d = pos - c;
                    d.y = 0f;
                    min = Mathf.Min(min, d.magnitude);
                }
                if (min > bestMin)
                {
                    bestMin = min;
                    best = c;
                }
            }
            return new Dictionary<string, object> { ["Ok"] = true, ["X"] = best.x, ["Z"] = best.z, ["MinDistance"] = bestMin, ["LineCount"] = others.Count };
        }

        private static Entity Player(int crewTruck)
        {
            EntityManager em = Em;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>(), ComponentType.ReadOnly<CRrCrew>(), ComponentType.ReadOnly<CItemHolder>());
            using NativeArray<Entity> players = q.ToEntityArray(Allocator.Temp);
            int matchId = RrMatchRecord.TryGet(em, out SRrMatch match) ? match.MatchId : -1;
            foreach (Entity p in players)
            {
                CRrCrew crew = em.GetComponentData<CRrCrew>(p);
                if (crew.Truck == crewTruck && crew.MatchId == matchId)
                {
                    return p;
                }
            }
            return Entity.Null;
        }

        private static bool TryPos(EntityManager em, Entity group, out Vector3 pos)
        {
            pos = default;
            if (!em.HasComponent<CGroupMember>(group))
            {
                return false;
            }
            DynamicBuffer<CGroupMember> members = em.GetBuffer<CGroupMember>(group);
            if (members.Length == 0 || !em.HasComponent<CPosition>(members[0].Customer))
            {
                return false;
            }
            pos = em.GetComponentData<CPosition>(members[0].Customer).Position;
            return true;
        }

        private static List<(Entity Group, Vector3 Pos)> LinePositions(int truck)
        {
            EntityManager em = Em;
            var list = new List<(Entity, Vector3)>();
            foreach ((Entity g, CRrInLine _) in Customers(truck))
            {
                if (TryPos(em, g, out Vector3 p))
                {
                    list.Add((g, p));
                }
            }
            return list;
        }

        private static List<(Entity Group, CRrInLine Place)> Customers(int truck)
        {
            EntityManager em = Em;
            var list = new List<(Entity, CRrInLine)>();
            using EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CRrCustomer>(), ComponentType.ReadOnly<CRrInLine>() },
                None = new[] { ComponentType.ReadOnly<CGroupStartLeaving>(), ComponentType.ReadOnly<CGroupLeaving>(), ComponentType.ReadOnly<CRrLeaving>() },
            });
            using NativeArray<Entity> groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
            {
                if (em.GetComponentData<CRrCustomer>(g).Truck == truck)
                {
                    list.Add((g, em.GetComponentData<CRrInLine>(g)));
                }
            }
            list.Sort((a, b) => a.Item2.Seq.CompareTo(b.Item2.Seq));
            return list;
        }
    }
}
