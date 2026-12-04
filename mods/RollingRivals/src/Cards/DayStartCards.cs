using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenLib.References;
using KitchenMods;
using RollingRivals.Hud;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Cards
{
    // The last service day DayStartCards acted on (saved, so a reload mid-day doesn't act again).
    public struct SRrCardDayStart : IComponentData, IModComponent
    {
        public int Day;
    }

    // Cards set 2, the cards that act once at the start of each service day, on the host: the first frame of a day that
    // CustomerArrivals has opened (SRrMatch.OpenedDay == SDay), once per day.
    //  - Rough Start: every truck still in loses roughStartPerDay (10) x the day number, never below 1 reputation (the
    //    card makes a truck weak, it never eliminates it on its own; a truck at 1 or less loses nothing). Not in sudden
    //    death. It is not a lost customer, so Bad Neighbors doesn't fire on it.
    //  - Sticky Situation: a medium kitchen mess (the mess one step up from KitchenLib's MessKitchen1, read from its
    //    CStackableMess.NextMess) on every free tile of every truck still in: its kitchen and its own apron (tiles whose
    //    layout room is that truck's or apron's room, with no appliance and no floor occupant, i.e. no mess or floor
    //    protector already). Created the way vanilla CreateNewMesses does it: CCreateAppliance on the floor layer, CPosition
    //    and CMess. The ring and the customer court stay clean. Sudden death too (it is a day start).
    public class DayStartCards : GameSystemBase, IModSystem
    {
        private EntityQuery _record;

        protected override void Initialise()
        {
            base.Initialise();
            _record = GetEntityQuery(typeof(SRrCardDayStart));
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager) || !Require(out SRrMatch match) || match.Ended || !Has<SIsDayTime>())
            {
                return;
            }
            int day = GetOrDefault<SDay>().Day;
            if (match.OpenedDay != day)
            {
                return;
            }
            if (_record.IsEmpty)
            {
                EntityManager.CreateEntity(typeof(SRrCardDayStart));
            }
            SRrCardDayStart record = _record.GetSingleton<SRrCardDayStart>();
            if (record.Day == day)
            {
                return;
            }
            record.Day = day;
            _record.SetSingleton(record);
            if (RrCardEffects.RoughStart && !match.SuddenDeath)
            {
                RoughStart(match, day);
            }
            if (RrCardEffects.StickySituation)
            {
                StickySituation(match, day);
            }
        }

        private void RoughStart(SRrMatch match, int day)
        {
            int loss = RrCardEffects.RoughStartLoss(day);
            var parts = new List<string>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = RrTrucks.Find(EntityManager, i);
                if (truck == Entity.Null || !RrTrucks.IsContestant(EntityManager, truck) || RrTrucks.IsEliminated(EntityManager, truck))
                {
                    continue;
                }
                CRrReputation rep = EntityManager.GetComponentData<CRrReputation>(truck);
                int before = rep.Value;
                int after = before <= 1 ? before : Mathf.Max(1, before - loss);
                if (after != before)
                {
                    rep.Value = after;
                    EntityManager.SetComponentData(truck, rep);
                    RepPopups.Create(EntityManager, i, after - before);
                }
                parts.Add($"truck {i} {before}->{after}");
            }
            RrCardStats.RoughStarts++;
            Debug.Log($"[RR] Rough Start day {day}: -{loss} reputation (not below 1): {string.Join(", ", parts)}");
        }

        private void StickySituation(SRrMatch match, int day)
        {
            RrLot lot = RrLot.Host(EntityManager);
            int mess = MediumMess();
            if (lot == null || mess == 0)
            {
                Debug.LogWarning($"[RR] Sticky Situation day {day}: {(lot == null ? "no lot" : "no medium mess appliance in GameData")}; no messes");
                return;
            }
            var parts = new List<string>();
            int total = 0;
            foreach (RrTruckSpace space in lot.Trucks)
            {
                Entity truck = RrTrucks.Find(EntityManager, space.Index);
                if (space.Index >= match.TruckCount || truck == Entity.Null || !RrTrucks.IsContestant(EntityManager, truck) || RrTrucks.IsEliminated(EntityManager, truck))
                {
                    continue;
                }
                int placed = Place(space, space.Truck, RrLot.TruckRoomId(space.Index), mess) + Place(space, space.Apron, RrLot.ApronRoomId(space.Index), mess);
                total += placed;
                parts.Add($"truck {space.Index} {placed}");
            }
            RrCardStats.Messes += total;
            Debug.Log($"[RR] Sticky Situation day {day}: {total} medium messes (appliance {mess}): {string.Join(", ", parts)}");
        }

        private int Place(RrTruckSpace space, TileRect rect, int room, int mess)
        {
            int placed = 0;
            foreach (Kitchen.Layouts.LayoutPosition tile in rect.Tiles())
            {
                Vector3 pos = RrTruckSpace.World(tile);
                if (TileManager.GetRoom(pos) != room || TileManager.GetOccupant(pos) != Entity.Null
                    || TileManager.GetOccupant(pos, OccupancyLayer.Floor) != Entity.Null)
                {
                    continue;
                }
                Entity e = EntityManager.CreateEntity();
                EntityManager.AddComponentData(e, new CCreateAppliance { ID = mess, ForceLayer = OccupancyLayer.Floor });
                EntityManager.AddComponentData(e, new CPosition(pos));
                EntityManager.AddComponent<CMess>(e);
                TileManager.SetOccupant(pos, e, OccupancyLayer.Floor);
                placed++;
            }
            return placed;
        }

        // The medium kitchen mess: the stack step after MessKitchen1 (0 if GameData has none).
        public static int MediumMess()
        {
            if (!GameData.Main.TryGet(ApplianceReferences.MessKitchen1, out Appliance small))
            {
                return 0;
            }
            foreach (IApplianceProperty p in small.Properties)
            {
                if (p is CStackableMess s && s.NextMess != 0)
                {
                    return s.NextMess;
                }
            }
            return 0;
        }

        // Test hook: messes standing on the lot (vanilla CMess).
        public static int CountMesses(EntityManager em)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CMess>()))
            {
                return q.CalculateEntityCount();
            }
        }
    }
}
