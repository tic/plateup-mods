using System.Collections.Generic;
using RollingRivals.Lines;
using RollingRivals.Lot;
using RollingRivals.Match;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RollingRivals.Hatch
{
    // Gives every truck its serving hatch (user decision 2026-11-26: a thin delivery shelf outside the window) on its
    // WindowTile, the ring tile outside the hatch wall piece, facing away from the truck, once per match: the first frame the match exists, and
    // again only for a truck whose hatch is missing. A reload finds the hatches in the save (CRrHatch) and does nothing;
    // if the save kept the appliance but not the mod component, the hatch already on the tile is adopted instead of
    // building a second one. Created like CreateNewKitchen creates layout placements (CCreateAppliance + CPosition, and
    // the tile claimed in TileManager at once).
    [UpdateAfter(typeof(CreateRrMatch))]
    public class CreateServingHatches : RestaurantSystem, IModSystem
    {
        private EntityQuery _hatches;
        private EntityQuery _untagged;

        protected override void Initialise()
        {
            base.Initialise();
            _hatches = GetEntityQuery(typeof(CRrHatch));
            _untagged = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CAppliance), typeof(CPosition) },
                None = new ComponentType[] { typeof(CRrHatch) },
            });
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match) || _hatches.CalculateEntityCount() >= match.TruckCount)
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null || Mod.ServingHatch == null)
            {
                return;
            }
            int id = Mod.ServingHatch.ID;
            var present = new HashSet<int>();
            using (NativeArray<CRrHatch> hatches = _hatches.ToComponentDataArray<CRrHatch>(Allocator.Temp))
            {
                foreach (CRrHatch h in hatches)
                {
                    present.Add(h.Truck);
                }
            }
            foreach (RrTruckSpace truck in lot.Trucks)
            {
                if (present.Contains(truck.Index))
                {
                    continue;
                }
                Vector3 tile = RrTruckSpace.World(truck.WindowTile);
                Entity untagged = UntaggedHatchAt(tile, id);
                if (untagged != Entity.Null)
                {
                    EntityManager.AddComponentData(untagged, new CRrHatch { Truck = truck.Index });
                    Debug.Log($"[RR] Serving hatch of truck {truck.Index} found on its tile without its truck tag; adopted");
                    continue;
                }
                Entity occupant = TileManager.GetOccupant(tile);
                if (occupant != Entity.Null)
                {
                    Debug.LogWarning($"[RR] Truck {truck.Index}'s serving shelf tile ({truck.WindowTile.x},{truck.WindowTile.y}) holds {occupant};"
                        + " the serving hatch is placed there anyway");
                }
                Entity e = EntityManager.CreateEntity();
                EntityManager.AddComponentData(e, new CCreateAppliance { ID = id });
                EntityManager.AddComponentData(e, new CPosition(tile, quaternion.LookRotation(truck.ForwardWorld, new float3(0f, 1f, 0f))));
                EntityManager.AddComponentData(e, new CRrHatch { Truck = truck.Index });
                TileManager.SetOccupant(tile, e);
                Debug.Log($"[RR] Serving hatch created for truck {truck.Index} at ({truck.WindowTile.x},{truck.WindowTile.y}) (the shelf outside the window),"
                    + $" inside tile ({truck.HatchInside.x},{truck.HatchInside.y})");
            }
        }

        // A hatch appliance standing on the tile but missing CRrHatch. Looked up by entity, not TileManager, whose
        // occupancy may not be rebuilt yet on the first frame after a load.
        private Entity UntaggedHatchAt(Vector3 tile, int id)
        {
            using NativeArray<Entity> appliances = _untagged.ToEntityArray(Allocator.Temp);
            foreach (Entity e in appliances)
            {
                if (EntityManager.GetComponentData<CAppliance>(e).ID == id
                    && (EntityManager.GetComponentData<CPosition>(e).Position - tile).sqrMagnitude < 0.01f)
                {
                    return e;
                }
            }
            return Entity.Null;
        }
    }

    // Writes each hatch table set's one place: in the shelf's own tile outside the truck, right at the shelf and facing
    // it, with no chair.
    // Vanilla can't: CreateChairs and FindTablePlaces only seat on tiles in the table's own room, and FindTablePlaces
    // needs a chair entity there. FindTablePlaces clears every set's places on each table update (every night frame,
    // the start of day, every appliance drop), so this runs right after it in the same group, every frame: nothing
    // outside TableUpdatesGroup ever sees the hatch set without its place. Every reader of CTablePlace was checked with
    // Chair = Entity.Null (docs/GAME_INTERNALS.md, "Serving hatch").
    [UpdateInGroup(typeof(TableUpdatesGroup))]
    [UpdateAfter(typeof(FindTablePlaces))]
    public class WriteHatchSeats : RestaurantSystem, IModSystem
    {
        // How far out from the shelf tile's middle the window customer stands (the shelf reaches ServingHatch.ShelfInset
        // the other way, against the wall).
        public const float SeatOut = 0.2f;
        // Last set logged per truck. The set entity changes whenever the world is saved (FullWorldSaveSystem.Save moves
        // every entity out and back, so all get new IDs) and whenever AssembleTableSets rebuilds it.
        private readonly Dictionary<int, Entity> _logged = new Dictionary<int, Entity>();
        private EntityQuery _hatches;

        protected override void Initialise()
        {
            base.Initialise();
            _hatches = GetEntityQuery(typeof(CRrHatch), typeof(CPartOfTableSet));
        }

        protected override void OnUpdate()
        {
            if (_hatches.IsEmpty)
            {
                HatchReach.Clear();
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            HatchReach.Update(lot);
            using NativeArray<Entity> hatches = _hatches.ToEntityArray(Allocator.Temp);
            foreach (Entity hatch in hatches)
            {
                int index = EntityManager.GetComponentData<CRrHatch>(hatch).Truck;
                RrTruckSpace truck = lot.Truck(index);
                Entity set = EntityManager.GetComponentData<CPartOfTableSet>(hatch).TableSet;
                if (truck == null || !EntityManager.Exists(set) || !EntityManager.HasComponent<CTablePlace>(set))
                {
                    continue;
                }
                // The customer stands in the shelf's own tile, right at the shelf (which is against the truck's wall).
                Vector3 h = RrTruckSpace.World(truck.WindowTile) - (truck.ForwardWorld * ServingHatch.ShelfInset);
                Vector3 w = RrTruckSpace.World(truck.WindowTile) + (truck.ForwardWorld * SeatOut);
                DynamicBuffer<CTablePlace> places = EntityManager.GetBuffer<CTablePlace>(set);
                if (places.Length == 1 && places[0].Chair == Entity.Null && (places[0].SeatPosition.Position - w).sqrMagnitude < 0.0001f)
                {
                    continue;
                }
                places.Clear();
                places.Add(new CTablePlace
                {
                    SeatPosition = new CPosition(w, quaternion.LookRotation(h - w, new float3(0f, 1f, 0f))),
                    TablePosition = h,
                    Chair = Entity.Null,
                });
                if (!_logged.TryGetValue(index, out Entity last) || last != set)
                {
                    _logged[index] = set;
                    Debug.Log($"[RR] Hatch seat truck {index}: hatch ({h.x:0},{h.z:0}) window ({w.x:0},{w.z:0}) set {set}");
                }
            }
        }
    }

    // Vanilla's customer schedule is not used in a match (CustomerArrivals brings every customer). CreateCustomerSchedule keeps regenerating it when its inputs change (day, players, ...) and records the
    // possible group sizes in SAnalysis, which ManageStartDayWarnings compares with the largest table (TableSize). Every
    // hatch seats one, so SAnalysis is pinned to one right after the schedule system writes it.
    [UpdateInGroup(typeof(CustomerSchedulingGroup))]
    [UpdateAfter(typeof(CreateCustomerSchedule))]
    public class PinRrGroupSize : RestaurantSystem, IModSystem
    {
        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            CreateCustomerSchedule.SAnalysis analysis = GetOrDefault<CreateCustomerSchedule.SAnalysis>();
            if (analysis.SmallestGroupPossibility == 1 && analysis.LargestGroupPossibility == 1)
            {
                return;
            }
            Debug.Log($"[RR] Customer group sizes pinned to 1 (vanilla schedule said {analysis.SmallestGroupPossibility}..{analysis.LargestGroupPossibility})");
            Set(new CreateCustomerSchedule.SAnalysis { SmallestGroupPossibility = 1, LargestGroupPossibility = 1 });
        }
    }

    // Destroys every vanilla scheduled customer (CScheduledCustomer) right before CreateCustomerGroup, the only system
    // that turns them into customers. That covers the day schedule from CreateCustomerSchedule (whatever group-size and
    // cat systems did to it) and practice mode's cats (SpawnPracticeCats), whatever order those systems run in.
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateBefore(typeof(CreateCustomerGroup))]
    public class DropVanillaSchedule : RestaurantSystem, IModSystem
    {
        private EntityQuery _scheduled;
        private int _loggedDay = -1;

        protected override void Initialise()
        {
            base.Initialise();
            _scheduled = GetEntityQuery(typeof(CScheduledCustomer));
        }

        protected override void OnUpdate()
        {
            if (_scheduled.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            int day = GetOrDefault<SDay>().Day;
            if (day != _loggedDay)
            {
                _loggedDay = day;
                Debug.Log($"[RR] Dropped {_scheduled.CalculateEntityCount()} vanilla scheduled customer groups (day {day}); RR brings customers itself");
            }
            EntityManager.DestroyEntity(_scheduled);
        }
    }

    // Safety net: any customer group that RR didn't make (CRrCustomer) is sent away (RrWindow.SendAway) before vanilla
    // GroupHandleArrive can queue it, so vanilla table assignment never seats it at a hatch. DropVanillaSchedule should
    // leave none; another mod might.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateBefore(typeof(GroupHandleArrive))]
    public class TurnAwayStrayCustomers : RestaurantSystem, IModSystem
    {
        private EntityQuery _strays;

        protected override void Initialise()
        {
            base.Initialise();
            _strays = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CCustomerGroup), typeof(CGroupArrive), typeof(CGroupMember) },
                None = new ComponentType[] { typeof(CRrCustomer) },
            });
        }

        protected override void OnUpdate()
        {
            if (_strays.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> groups = _strays.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                Debug.LogWarning($"[RR] Customer group {group} was not made by RR");
                RrWindow.SendAway(EntityManager, group, "not an RR customer");
            }
        }
    }

    // The window customer's order is taken without a player: vanilla GroupHandleReadyToOrder waits for
    // CGroupPromptedForOrder (normally the GroupPromptForOrder interaction at the table) or the CustomersOrderImmediately
    // status. Added here just before it runs, so the order is taken the frame the customer is ready.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateBefore(typeof(GroupHandleReadyToOrder))]
    public class AutoTakeWindowOrders : GameSystemBase, IModSystem
    {
        private EntityQuery _ready;

        protected override void Initialise()
        {
            base.Initialise();
            _ready = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CGroupReadyToOrder) },
                None = new ComponentType[] { typeof(CGroupPromptedForOrder), typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CRrLeaving) },
            });
        }

        protected override void OnUpdate()
        {
            if (!_ready.IsEmpty && RRFeatures.IsMatch(EntityManager))
            {
                EntityManager.AddComponent<CGroupPromptedForOrder>(_ready);
            }
        }
    }

    // A window customer leaves the moment its order is complete. Vanilla GroupHandleAwaitingOrder pays (SMoney) and
    // starts CGroupEating once every request is satisfied; the delivered dish was already destroyed by
    // AcceptIntoOrderSatisfaction. Before GroupHandleEating ever runs for the group (so no eating time, no mess roll, no
    // extras, no next course), eating is swapped for CGroupStartLeaving, which vanilla GroupHandleStartLeaving turns into
    // walking off (and frees the window) later in the same group. Raises CRrServedEvent once per customer that got at
    // least one main item; vanilla's own CGroupServedEvent is raised on every leave, failures included, so it is no use.
    // Groups already leaving (CGroupLeaving, or sent away by RR) are skipped. A group that has CGroupEating and also
    // just got CGroupStartLeaving from UpdateCustomerImpatience (patience ran out the frame the dish landed) has been
    // paid by vanilla, so it counts as served; WindowCustomerLost runs after this and skips CRrServed groups.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateBefore(typeof(GroupHandleEating))]
    [UpdateBefore(typeof(GroupHandleStartLeaving))]
    public class ServeWindowCustomers : GameSystemBase, IModSystem
    {
        private EntityQuery _eating;

        protected override void Initialise()
        {
            base.Initialise();
            _eating = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CGroupEating) },
                None = new ComponentType[] { typeof(CRrServed), typeof(CGroupLeaving), typeof(CRrLeaving) },
            });
        }

        protected override void OnUpdate()
        {
            if (_eating.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> groups = _eating.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                int truck = EntityManager.GetComponentData<CRrCustomer>(group).Truck;
                var items = new List<int>();
                if (EntityManager.HasComponent<CWaitingForItem>(group))
                {
                    foreach (CWaitingForItem w in EntityManager.GetBuffer<CWaitingForItem>(group))
                    {
                        if (w.Satisfied && !w.IsSide)
                        {
                            items.Add(w.ItemID);
                        }
                    }
                }
                EntityManager.RemoveComponent<CGroupEating>(group);
                EntityManager.AddComponent<CGroupStartLeaving>(group);
                EntityManager.AddComponent<CGroupStateChanged>(group);
                if (items.Count == 0)
                {
                    EntityManager.AddComponent<CRrLeaving>(group);
                    Debug.LogWarning($"[RR] Window customer at truck {truck} had nothing to order; leaves without a reputation change");
                    continue;
                }
                // Cards set 2 (Cards/CustomerCards.cs): a Food Snob raises no serve; Double Dipper may send a served
                // customer on to another truck's line.
                if (Cards.RrCustomerCards.HandleSnob(EntityManager, group, truck, Time.TotalTime))
                {
                    continue;
                }
                EntityManager.AddComponent<CRrServed>(group);
                Entity e = EntityManager.CreateEntity();
                EntityManager.AddComponentData(e, new CRrServedEvent { Truck = truck, NoReputation = Cards.EatAnything.AteWrongDish(EntityManager, group) });
                Debug.Log($"[RR] Served truck {truck}: items {string.Join(",", items)}");
                Cards.RrCustomerCards.AfterServe(EntityManager, group, truck, Time.TotalTime);
            }
        }
    }

    // A window customer that starts leaving without being served. Only one cause is a lost customer: its window patience
    // ran out (vanilla UpdateCustomerImpatience adds CGroupStartLeaving with the group's CPatience at 0, and a life-loss
    // event SuppressVanillaLives drops). That goes to RrLines.Lose, which decides whether the customer leaves or
    // transfers to another truck's line (unseating it before vanilla can walk it off) and raises CRrCustomerLostEvent.
    // Other causes (nothing to order, match over, a vanilla game over, a truck that is not running) cost nothing; a
    // truck that is not running (uncrewed or eliminated) is never charged. Runs after ServeWindowCustomers, so a customer
    // served on the frame its patience ran out is only counted served, and before vanilla GroupHandleStartLeaving consumes
    // the tag in the same group.
    //
    // Food accepted just as the bar ran out: UpdateCustomerImpatience adds CGroupStartLeaving through ECB.End, while the
    // dish can be accepted (AcceptIntoOrderSatisfaction marks the request Satisfied) before vanilla GroupHandleAwaitingOrder
    // pays and starts eating, which it does for any CGroupAwaitingOrder group whose every request is Satisfied (or an
    // optional side), with no None filter on leaving. Such a customer got its food: it is not lost. Its CGroupStartLeaving
    // is taken back and its patience set inactive (so UpdateCustomerImpatience doesn't fire again); vanilla then pays and
    // adds CGroupEating, and ServeWindowCustomers counts the serve.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateAfter(typeof(ServeWindowCustomers))]
    [UpdateBefore(typeof(GroupHandleStartLeaving))]
    public class WindowCustomerLost : GameSystemBase, IModSystem
    {
        private EntityQuery _leaving;

        protected override void Initialise()
        {
            base.Initialise();
            _leaving = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CGroupStartLeaving), typeof(CPatience) },
                None = new ComponentType[] { typeof(CRrServed), typeof(CRrLeaving) },
            });
        }

        protected override void OnUpdate()
        {
            if (_leaving.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            bool running = Require(out SRrMatch match) && !match.Ended && !Has<SGameOver>();
            using NativeArray<Entity> groups = _leaving.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                CRrCustomer customer = EntityManager.GetComponentData<CRrCustomer>(group);
                CPatience patience = EntityManager.GetComponentData<CPatience>(group);
                bool truckRunning = RrTrucks.IsRunning(EntityManager, customer.Truck);
                if (running && truckRunning && Has<CRrAtWindow>(group) && OrderComplete(group))
                {
                    EntityManager.RemoveComponent<CGroupStartLeaving>(group);
                    EntityManager.SetComponentData(group, new CPatience(PatienceReason.Eating));
                    Debug.Log($"[RR] Window customer at truck {customer.Truck} got its food as its patience ran out: served, not lost");
                }
                else if (running && truckRunning && patience.Active && patience.RemainingTime <= 0f && Has<CRrAtWindow>(group))
                {
                    RrLines.Lose(EntityManager, group, atWindow: true, Time.TotalTime);
                }
                else
                {
                    EntityManager.AddComponent<CRrLeaving>(group);
                    Debug.Log($"[RR] Customer of truck {customer.Truck} leaves unserved without a loss (patience {patience.RemainingTime:0.00}"
                        + $" {(patience.Active ? "active" : "inactive")}, match {(running ? "running" : "over")},"
                        + $" truck {(truckRunning ? "running" : "not running")})");
                }
            }
        }

        // GroupHandleAwaitingOrder's "all satisfied" test (Satisfied, or a side with Ordering.SidesOptional), plus at least
        // one satisfied main, so an empty order (nothing to order) doesn't count.
        private bool OrderComplete(Entity group)
        {
            if (!Has<CGroupAwaitingOrder>(group) || !EntityManager.HasComponent<CWaitingForItem>(group) || !Require(group, out CCustomerSettings settings))
            {
                return false;
            }
            bool main = false;
            foreach (CWaitingForItem w in EntityManager.GetBuffer<CWaitingForItem>(group))
            {
                if (!w.Satisfied && !(w.IsSide && settings.Ordering.SidesOptional))
                {
                    return false;
                }
                main |= w.Satisfied && !w.IsSide;
            }
            return main;
        }
    }

    // Every RR customer group with CGroupStartLeaving, whatever added it (UpdateCustomerImpatience, vanilla
    // CustomersLeaveOnGameOver, GroupHandleChoosingOrder with nothing on the menu, RR), has its order progress cleared
    // right before vanilla GroupHandleStartLeaving, which doesn't (RrWindow.PrepareToLeave). Without this a group
    // leaving mid-choice would still go on to order while walking off. Runs after the two systems that read the
    // leaving group's state.
    [UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
    [UpdateAfter(typeof(ServeWindowCustomers))]
    [UpdateAfter(typeof(WindowCustomerLost))]
    [UpdateBefore(typeof(GroupHandleStartLeaving))]
    public class PrepareLeavingCustomers : GameSystemBase, IModSystem
    {
        private EntityQuery _leaving;

        protected override void Initialise()
        {
            base.Initialise();
            _leaving = GetEntityQuery(typeof(CRrCustomer), typeof(CGroupStartLeaving));
        }

        protected override void OnUpdate()
        {
            if (_leaving.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> groups = _leaving.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                RrWindow.PrepareToLeave(EntityManager, group);
            }
        }
    }

    // The window customer stands at the hatch instead of sitting: vanilla MembersUpdateState sets CCustomerState AtTable
    // while a group is at its table (ordering or waiting for food), which CustomerView plays as sitting (ShouldSit), on a
    // tile with no chair. Overwritten with Queue (the standing queue pose, ShouldQueue) right after. CCustomerState is
    // read only by CustomerView.UpdateSystem, which runs later in ViewSystemsGroup, so clients see it through the vanilla
    // customer view.
    [UpdateAfter(typeof(MembersUpdateState))]
    public class StandAtWindow : GameSystemBase, IModSystem
    {
        private EntityQuery _atWindow;

        protected override void Initialise()
        {
            base.Initialise();
            _atWindow = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CAtTable), typeof(CGroupMember) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving) },
            });
        }

        protected override void OnUpdate()
        {
            if (_atWindow.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> groups = _atWindow.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                // SetComponentData is not a structural change, so the buffer stays valid.
                DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
                for (int i = 0; i < members.Length; i++)
                {
                    Entity m = members[i].Customer;
                    if (EntityManager.HasComponent<CCustomerState>(m) && EntityManager.GetComponentData<CCustomerState>(m).CurrentState != CCustomerState.State.Queue)
                    {
                        EntityManager.SetComponentData(m, new CCustomerState { CurrentState = CCustomerState.State.Queue });
                    }
                }
            }
        }
    }

    // Keeps RR customers from getting stuck, which would hold the day open (vanilla AdvanceTime waits for zero customer
    // groups) or a window forever. (A truck that stops running has its window and line emptied by ManageLines.)
    //  - arrival: a seated customer still walking after WindowArriveTimeoutSeconds is put on its window spot. The ECS
    //    side only moves on when the member's CPosition is within 1 of its CMoveToLocation (GroupHandleGoingToTable), and
    //    CustomerView's own stuck check only warps after it has once moved, and never off the navmesh;
    //  - leaving: a customer still leaving after LeaveTimeoutSeconds is put on vanilla's leave point (-30, front door
    //    z), off the lot, so DespawnOffLot removes the group that frame.
    // A new CPosition is ForceSnap, which UpdateViewPositions sends to the customer view as a forced position
    // (CustomerView.SetPosition warps its NavMeshAgent).
    public class WindowWatchdogs : RestaurantSystem, IModSystem
    {
        private EntityQuery _atWindow;
        private EntityQuery _leaving;

        protected override void Initialise()
        {
            base.Initialise();
            _atWindow = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CRrAtWindow), typeof(CGroupMember) },
                None = new ComponentType[] { typeof(CGroupLeaving), typeof(CGroupStartLeaving) },
            });
            _leaving = GetEntityQuery(typeof(CRrCustomer), typeof(CGroupLeaving), typeof(CGroupMember));
        }

        protected override void OnUpdate()
        {
            if ((_atWindow.IsEmpty && _leaving.IsEmpty) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            float now = Time.TotalTime;
            if (!_atWindow.IsEmpty)
            {
                using NativeArray<Entity> groups = _atWindow.ToEntityArray(Allocator.Temp);
                foreach (Entity group in groups)
                {
                    CheckSeated(group, now);
                }
            }
            if (!_leaving.IsEmpty)
            {
                using NativeArray<Entity> groups = _leaving.ToEntityArray(Allocator.Temp);
                foreach (Entity group in groups)
                {
                    CheckLeaving(group, now);
                }
            }
        }

        private void CheckSeated(Entity group, float now)
        {
            int truck = EntityManager.GetComponentData<CRrCustomer>(group).Truck;
            CRrAtWindow at = EntityManager.GetComponentData<CRrAtWindow>(group);
            if (at.SeatedAt < 0f)
            {
                EntityManager.SetComponentData(group, new CRrAtWindow { SeatedAt = now });
                return;
            }
            if (!Has<CGroupGoingToTable>(group) || now - at.SeatedAt < RrConfig.WindowArriveTimeoutSeconds)
            {
                return;
            }
            EntityManager.SetComponentData(group, new CRrAtWindow { SeatedAt = now });
            // Only SetComponentData below, which is not a structural change, so the buffer stays valid.
            DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
            for (int i = 0; i < members.Length; i++)
            {
                Entity m = members[i].Customer;
                if (!Require(m, out CMoveToLocation target))
                {
                    continue;
                }
                Vector3 from = EntityManager.GetComponentData<CPosition>(m).Position;
                Quaternion facing = target.DesiredFacing != target.Location
                    ? Quaternion.LookRotation(target.DesiredFacing - target.Location, Vector3.up)
                    : Quaternion.identity;
                EntityManager.SetComponentData(m, new CPosition(target.Location, facing));
                Debug.LogWarning($"[RR] Window customer not arriving at truck {truck} after {RrConfig.WindowArriveTimeoutSeconds}s"
                    + $" (at ({from.x:0.0},{from.z:0.0}), dist {Vector3.Distance(from, target.Location):0.0}); put on the window spot");
            }
        }

        private void CheckLeaving(Entity group, float now)
        {
            if (!Require(group, out CRrLeftAt left))
            {
                EntityManager.AddComponentData(group, new CRrLeftAt { Since = now });
                return;
            }
            if (now - left.Since < RrConfig.LeaveTimeoutSeconds)
            {
                return;
            }
            EntityManager.SetComponentData(group, new CRrLeftAt { Since = now });
            var exit = new Vector3(-30f, 0f, GetFrontDoor(get_external_tile: true).z);
            int truck = EntityManager.GetComponentData<CRrCustomer>(group).Truck;
            DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
            for (int i = 0; i < members.Length; i++)
            {
                Entity m = members[i].Customer;
                Vector3 from = EntityManager.GetComponentData<CPosition>(m).Position;
                EntityManager.SetComponentData(m, new CPosition(exit));
                Debug.LogWarning($"[RR] Customer of truck {truck} still leaving after {RrConfig.LeaveTimeoutSeconds}s"
                    + $" at ({from.x:0.0},{from.z:0.0}); put at the leave point");
            }
        }
    }
}
