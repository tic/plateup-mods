using System.Collections.Generic;
using FoodTruckFrenzy.Lot;
using FoodTruckFrenzy.Match;
using Kitchen;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Hatch
{
    // What later milestones call to put customers at a truck's window. Host only, main thread (EntityManager).
    //
    // A truck's window is its serving hatch's vanilla table set (CTableSet, made by AssembleTableSets for the hatch
    // appliance) with the one place WriteHatchSeats writes on the window tile. The window customer is the set's
    // COccupiedByGroup.Group. Seating does what vanilla ResolveCustomerAssignments.MakeAssignment + OpenTables.Accept do for a
    // queued group, so every vanilla system from GroupHandleGoingToTable on (walk to the seat, choose, order, food
    // matching, payment, patience bar, order bubble, leaving) runs unchanged. See docs/GAME_INTERNALS.md, "Serving hatch".
    public static class FtfWindow
    {
        private static readonly EntityByIndex<CFtfHatch> Hatches = new EntityByIndex<CFtfHatch>(h => h.Truck, Lot.FtfLot.MaxTrucks);
        private static CustomerType _generic;

        // The truck's serving hatch appliance, or Entity.Null. Cached: every FtfWindow query is cheap enough to make per
        // truck per frame.
        public static Entity Hatch(EntityManager em, int truck) => Hatches.Get(em, truck);

        // The hatch's table set once it has its window place, else Entity.Null. Vanilla assembles the set on the next
        // table update after the hatch is created (every night frame and at the start of day).
        public static Entity HatchSet(EntityManager em, int truck)
        {
            Entity hatch = Hatch(em, truck);
            if (hatch == Entity.Null || !em.HasComponent<CPartOfTableSet>(hatch))
            {
                return Entity.Null;
            }
            Entity set = em.GetComponentData<CPartOfTableSet>(hatch).TableSet;
            return em.Exists(set) && em.HasComponent<CTableSet>(set) && em.HasComponent<CTablePlace>(set)
                && em.GetBuffer<CTablePlace>(set).Length >= 1 ? set : Entity.Null;
        }

        // The customer group seated at the truck's window (walking to it, ordering or waiting), or Entity.Null. Vanilla
        // GroupHandleStartLeaving frees the window the moment the customer starts leaving.
        public static Entity Customer(EntityManager em, int truck)
        {
            Entity set = HatchSet(em, truck);
            if (set == Entity.Null || !em.HasComponent<COccupiedByGroup>(set))
            {
                return Entity.Null;
            }
            Entity group = em.GetComponentData<COccupiedByGroup>(set).Group;
            return em.Exists(group) ? group : Entity.Null;
        }

        // The window can take a customer now: the hatch set has its place and nobody occupies it.
        public static bool IsFree(EntityManager em, int truck)
        {
            Entity set = HatchSet(em, truck);
            return set != Entity.Null && !em.HasComponent<COccupiedByGroup>(set);
        }

        // Creates one plain single customer for the truck at vanilla's customer spawn (CreateCustomerGroup.NewGroup:
        // the generic customer type, one member, not a cat) and keeps it away from the vanilla queue: CGroupArrive is
        // removed at once, so GroupHandleArrive never puts it in SQueueMarker's CQueue. It stands at the spawn until
        // FtfLines.Join (or Seat) gives it somewhere to go. Entity.Null if vanilla's spawner isn't there.
        public static Entity SpawnCustomer(EntityManager em, int truck)
        {
            CreateCustomerGroup creator = em.World.GetExistingSystem<CreateCustomerGroup>();
            CustomerType type = GenericType();
            if (creator == null || type == null)
            {
                Debug.LogWarning($"[FTF] Can't spawn a customer for truck {truck}: spawner {(creator != null ? "found" : "missing")},"
                    + $" generic customer type {(type != null ? "found" : "missing")}");
                return Entity.Null;
            }
            Entity group = creator.NewGroup(type, 1, false);
            em.RemoveComponent<CGroupArrive>(group);
            // Vanilla puts new customers at bounds.min.x - 10 (+-3), which for a 4-truck lot (x from -24) is past the
            // navmesh's west edge (x -30): an agent off the navmesh never moves. Start them at the lot's spawn instead.
            FtfLot lot = FtfLot.Host(em);
            if (lot != null)
            {
                DynamicBuffer<CGroupMember> members = em.GetBuffer<CGroupMember>(group);
                for (int i = 0; i < members.Length; i++)
                {
                    CPosition pos = em.GetComponentData<CPosition>(members[i].Customer);
                    em.SetComponentData(members[i].Customer, new CPosition(lot.CustomerSpawn, pos.Rotation));
                }
            }
            em.SetComponentData(group, new CGroupMealPhase { Phase = MenuPhase.Main });
            em.AddComponentData(group, new CFtfCustomer { Truck = truck, Transfers = 0 });
            return group;
        }

        // Seats a single-member customer group at the truck's window: it walks to the window tile, faces the hatch,
        // orders and waits there. False (and nothing changed) if the window is not free or the group can't be seated.
        public static bool Seat(EntityManager em, Entity group, int truck)
        {
            Entity set = HatchSet(em, truck);
            if (set == Entity.Null || em.HasComponent<COccupiedByGroup>(set))
            {
                Debug.LogWarning($"[FTF] Can't seat a customer at truck {truck}: window {(set == Entity.Null ? "has no seat yet" : "is taken")}");
                return false;
            }
            if (!em.Exists(group) || !em.HasComponent<CCustomerGroup>(group) || em.HasComponent<CAssignedTable>(group)
                || em.HasComponent<CGroupStartLeaving>(group) || em.HasComponent<CGroupLeaving>(group))
            {
                Debug.LogWarning($"[FTF] Can't seat group {group} at truck {truck}: not a waiting customer group");
                return false;
            }
            // MoveCustomersToAssignedLocation indexes CTablePlace[i] for every member; the window has one place.
            int members = em.GetBuffer<CGroupMember>(group).Length;
            if (members != 1)
            {
                Debug.LogWarning($"[FTF] Can't seat group {group} at truck {truck}: {members} members, the window takes one");
                return false;
            }
            // Drop every queue state, including the derived CGroupPhaseQueue (GroupDeriveStatuses only rebuilds it at the
            // end of the customer state update): vanilla CustomersAtWaitingTables offers any CGroupPhaseQueue group that is
            // going to a table for reassignment, which could move it to another free hatch.
            em.RemoveComponent<CGroupArrive>(group);
            em.RemoveComponent<CGroupQueue>(group);
            em.RemoveComponent<CGroupPhaseQueue>(group);
            em.RemoveComponent<CQueuePosition>(group);
            // A customer coming from a line still has its line place as CMoveToLocation, and is standing on it.
            // GroupHandleGoingToTable treats "within 1 of CMoveToLocation" as arrived, and the window target only replaces
            // it when MoveCustomersToAssignedLocation's ECB.End plays, so it would start ordering in the line. Without a
            // CMoveToLocation GroupHandleGoingToTable waits.
            Entity member = em.GetBuffer<CGroupMember>(group)[0].Customer;
            em.RemoveComponent<CMoveToLocation>(member);
            em.AddComponentData(set, new COccupiedByGroup { Group = group });
            em.AddComponentData(group, new CAssignedTable { Table = set });
            em.AddComponent<CGroupGoingToTable>(group);
            em.AddComponent<CGroupStateChanged>(group);
            em.AddComponent<CUpdateGroupInstruction>(group);
            // SeatedAt is filled in by WindowWatchdogs, which has the game clock.
            em.AddComponentData(group, new CFtfAtWindow { SeatedAt = -1f });
            CFtfCustomer customer = em.HasComponent<CFtfCustomer>(group) ? em.GetComponentData<CFtfCustomer>(group) : default;
            customer.Truck = truck;
            if (em.HasComponent<CFtfCustomer>(group))
            {
                em.SetComponentData(group, customer);
            }
            else
            {
                em.AddComponentData(group, customer);
            }
            Debug.Log($"[FTF] Seat truck {truck}: group {group} goes to the window (set {set})");
            return true;
        }

        // Sends a customer group away without being served and without a reputation change (the caller charges any loss):
        // CFtfLeaving, the order progress cleared (PrepareToLeave), then vanilla CGroupStartLeaving, which
        // GroupHandleStartLeaving turns into freeing the window and walking off. Used for line customers that are lost or
        // whose truck stops running, window customers of a truck that stops running, and stray groups. Does nothing to a
        // group that is already leaving.
        public static void SendAway(EntityManager em, Entity group, string reason)
        {
            if (!em.Exists(group) || em.HasComponent<CGroupLeaving>(group) || em.HasComponent<CFtfLeaving>(group))
            {
                return;
            }
            em.AddComponent<CFtfLeaving>(group);
            PrepareToLeave(em, group);
            em.AddComponent<CGroupStartLeaving>(group);
            em.AddComponent<CGroupStateChanged>(group);
            int truck = em.HasComponent<CFtfCustomer>(group) ? em.GetComponentData<CFtfCustomer>(group).Truck : -1;
            Debug.Log($"[FTF] Customer group {group} of truck {truck} sent away: {reason}");
        }

        // What vanilla GroupHandleStartLeaving leaves behind, for a group about to get (or that has) CGroupStartLeaving.
        // It removes only the table/menu/stand assignment, CGroupAwaitingOrder, CGroupReadyToOrder and CQueuePosition;
        // GroupHandleChoosingOrder and GroupHandleReadyToOrder have no None filter, so a group sent away while walking
        // or choosing would carry on to order as it walks off. Strips every order and queue state, and the pending
        // request buffer AssignMenuRequests would turn into an order. It also gives members that have neither a
        // CMoveToLocation nor CCustomerLeaving a CMoveToLocation where they stand, because GroupHandleStartLeaving only
        // sends members that have one on their way. Called by SendAway and, for every FTF group with
        // CGroupStartLeaving from any source (patience, vanilla CustomersLeaveOnGameOver, nothing to order), by
        // PrepareLeavingCustomers.
        public static void PrepareToLeave(EntityManager em, Entity group)
        {
            em.RemoveComponent<CFtfInLine>(group);
            em.RemoveComponent<CGroupArrive>(group);
            em.RemoveComponent<CGroupQueue>(group);
            em.RemoveComponent<CGroupPhaseQueue>(group);
            em.RemoveComponent<CQueuePosition>(group);
            em.RemoveComponent<CGroupGoingToTable>(group);
            em.RemoveComponent<CGroupChoosingOrder>(group);
            em.RemoveComponent<CGroupReadyToOrder>(group);
            em.RemoveComponent<CGroupPromptedForOrder>(group);
            em.RemoveComponent<CRequestWaitingForItem>(group);
            em.RemoveComponent<CGroupAwaitingExtra>(group);
            em.RemoveComponent<CGroupEating>(group);
            // The order itself: without it GroupHandleAwaitingOrder (no None filter on leaving) can't pay a customer that
            // is walking away, and GroupHandleEating has nothing to extend. Vanilla RemoveCompletedMenuRequests destroys
            // the requested items once the marker is gone.
            em.RemoveComponent<CWaitingForItem>(group);
            em.RemoveComponent<CWaitingForItem.Marker>(group);
            if (!em.HasComponent<CGroupMember>(group))
            {
                return;
            }
            DynamicBuffer<CGroupMember> members = em.GetBuffer<CGroupMember>(group);
            for (int i = 0; i < members.Length; i++)
            {
                Entity m = members[i].Customer;
                if (em.Exists(m) && !em.HasComponent<CMoveToLocation>(m) && !em.HasComponent<CCustomerLeaving>(m) && em.HasComponent<CPosition>(m))
                {
                    Vector3 at = em.GetComponentData<CPosition>(m).Position;
                    em.AddComponentData(m, new CMoveToLocation { Location = at, DesiredFacing = at, StoppingDistance = 0.1f });
                    members = em.GetBuffer<CGroupMember>(group);
                }
            }
        }

        // Takes the window customer off the window without it leaving, so it can join another truck's line (a lost window
        // customer that transfers). The reverse of Seat plus what the order added since: every table, order and leaving
        // state is removed, the window set's COccupiedByGroup is dropped (the window is free this frame), and patience goes
        // back to an inactive bar, which vanilla UpdateCustomerImpatience ignores. The vanilla window bar
        // (ManageCustomerIndicators: needs CAtTable) and order bubble (GroupOrderIndicator: needs CGroupAwaitingOrder,
        // AwaitingExtra or Eating) remove themselves; the order's requested item entities are destroyed by vanilla
        // RemoveCompletedMenuRequests once the group has no CWaitingForItem.Marker. Only components FTF can safely drop
        // mid-frame are removed here: vanilla systems that ran earlier this frame may have queued ECB.End commands on the
        // group or its member, and a SetComponent on a removed component (or anything on a destroyed entity) would throw
        // at playback. So no entity is destroyed, and the member keeps CCustomerTablePlacement (AssignCustomerLocations
        // SetComponents it every frame while seated; the next window overwrites it). Call before vanilla
        // GroupHandleStartLeaving sees the group (WindowCustomerLost does).
        public static void Unseat(EntityManager em, Entity group)
        {
            if (em.HasComponent<CAssignedTable>(group))
            {
                Entity set = em.GetComponentData<CAssignedTable>(group).Table;
                if (em.Exists(set) && em.HasComponent<COccupiedByGroup>(set) && em.GetComponentData<COccupiedByGroup>(set).Group == group)
                {
                    em.RemoveComponent<COccupiedByGroup>(set);
                }
            }
            em.RemoveComponent<CGroupStartLeaving>(group);
            em.RemoveComponent<CGroupGoingToTable>(group);
            em.RemoveComponent<CGroupChoosingOrder>(group);
            em.RemoveComponent<CGroupReadyToOrder>(group);
            em.RemoveComponent<CGroupPromptedForOrder>(group);
            em.RemoveComponent<CRequestWaitingForItem>(group);
            em.RemoveComponent<CGroupAwaitingOrder>(group);
            em.RemoveComponent<CGroupAwaitingExtra>(group);
            em.RemoveComponent<CGroupEating>(group);
            em.RemoveComponent<CWaitingForItem>(group);
            em.RemoveComponent<CWaitingForItem.Marker>(group);
            em.RemoveComponent<CAssignedTable>(group);
            em.RemoveComponent<CUpdateGroupInstruction>(group);
            em.RemoveComponent<CAtTable>(group);
            em.RemoveComponent<CFtfAtWindow>(group);
            em.SetComponentData(group, new CPatience(PatienceReason.Seating));
            em.SetComponentData(group, new CGroupMealPhase { Phase = MenuPhase.Main });
            em.SetComponentData(group, new CGroupReward { Amount = 0 });
            em.AddComponent<CGroupStateChanged>(group);
        }

        // One line for the dev menu: free, walking, choosing, waiting for which dish, leaving.
        public static string Describe(EntityManager em, int truck)
        {
            if (Hatch(em, truck) == Entity.Null)
            {
                return "no hatch";
            }
            if (HatchSet(em, truck) == Entity.Null)
            {
                return "hatch has no window seat yet";
            }
            Entity group = Customer(em, truck);
            if (group == Entity.Null)
            {
                return "free";
            }
            if (em.HasComponent<CGroupGoingToTable>(group))
            {
                return "customer walking to the window";
            }
            if (em.HasComponent<CGroupChoosingOrder>(group) || em.HasComponent<CGroupReadyToOrder>(group))
            {
                return "customer choosing";
            }
            if (em.HasComponent<CGroupAwaitingOrder>(group) && em.HasComponent<CWaitingForItem>(group))
            {
                var names = new List<string>();
                foreach (CWaitingForItem w in em.GetBuffer<CWaitingForItem>(group))
                {
                    string name = GameData.Main.TryGet(w.ItemID, out Item item) ? item.name : w.ItemID.ToString();
                    names.Add(w.Satisfied ? name + " (done)" : name);
                }
                CPatience patience = em.GetComponentData<CPatience>(group);
                string left = patience.Active && patience.StartTime > 0f ? $", patience {patience.RemainingTime / patience.StartTime:P0}" : "";
                return $"waiting for {(names.Count > 0 ? string.Join(", ", names) : "nothing")}{left}";
            }
            return "customer finishing";
        }

        private static CustomerType GenericType()
        {
            if (_generic != null)
            {
                return _generic;
            }
            foreach (CustomerType type in GameData.Main.Get<CustomerType>())
            {
                if (type.IsGenericGroup)
                {
                    _generic = type;
                    Debug.Log($"[FTF] Generic customer type {type.ID} ({type.name}): {type.Properties.Count} customer properties");
                    break;
                }
            }
            return _generic;
        }
    }
}
