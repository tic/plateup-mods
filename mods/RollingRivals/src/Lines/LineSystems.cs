using System.Collections.Generic;
using RollingRivals.Hatch;
using RollingRivals.Lot;
using RollingRivals.Match;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace RollingRivals.Lines
{
    // Brings the customers (roadmap "Volume", "Choosing a truck", "closing time"). While the service day is open (day,
    // STime.TimeOfDayUnbounded < 1, match running, not practice or game over) customers arrive at ArrivalRules' rate for
    // the trucks that can take customers right now (running, i.e. crewed and not eliminated, and with their dish on the
    // menu), counted every frame, so an elimination or a crew leaving changes the rate at once. When the day opens every
    // such truck gets one straight away, and that is taken off the day's total, so the total stays ArrivalRules.PerDay.
    // The opened day is kept in SRrMatch.OpenedDay (saved), so a restarted day opens again and a new match starts clean.
    // Each arrival is a plain single customer (RrWindow.SpawnCustomer: vanilla generic customer type, one member, not a
    // cat) that joins the back of a truck chosen by RrLines.ChooseTruck. After closing nobody new arrives; vanilla
    // AdvanceTime ends the day once TimeOfDayUnbounded >= 1 and no CCustomerGroup is left, so the lines drain first
    // (served or lost). Also serves the dev menu's "Bring a customer" (CRrBringCustomerRequest), under the same opening
    // rules.
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateAfter(typeof(CreateCustomerGroup))]
    public class CustomerArrivals : RestaurantSystem, IModSystem
    {
        // A frame hitch must not dump a crowd at once.
        private const int MaxPerFrame = 3;

        private readonly HashSet<int> _noMenuLogged = new HashSet<int>();
        private readonly NavMeshPath _path = new NavMeshPath();
        private EntityQuery _requests;
        private float _due;
        private bool _bursting;

        protected override void Initialise()
        {
            base.Initialise();
            _requests = GetEntityQuery(typeof(CRrBringCustomerRequest));
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager) || !Require(out SRrMatch match))
            {
                _noMenuLogged.Clear();
                _due = 0f;
                return;
            }
            bool open = !match.Ended && Has<SIsDayTime>() && !Has<SPracticeMode>() && !Has<SGameOver>()
                && GetOrDefault<STime>().TimeOfDayUnbounded < 1f;
            float now = Time.TotalTime;
            if (!_requests.IsEmpty)
            {
                HandleRequests(open, now);
            }
            if (!open)
            {
                _due = 0f;
                return;
            }
            int day = GetOrDefault<SDay>().Day;
            if (day != match.OpenedDay)
            {
                match.OpenedDay = day;
                Set(match);
                OpenDay(match, day, now);
                return;
            }
            int serving = ServingTrucks(match);
            float rate = match.SuddenDeath
                ? ArrivalRules.SuddenDeathPerSecond(match.SuddenDeathElapsed, match.FinalDay, serving)
                : ArrivalRules.PerSecond(day, serving);
            _due += Time.DeltaTime * rate;
            if (_due < 1f)
            {
                _bursting = false;
                return;
            }
            // v0.2.1-D Lunch Rush: the same number of customers, held back until a burst of LunchRushBurstPerTruck per
            // serving truck is due, then sent in together (MaxPerFrame a frame). Not in sudden death, which has its own pace.
            if (Cards.RrCardEffects.LunchRush && !match.SuddenDeath && !_bursting)
            {
                int burst = Mathf.Max(2, serving * RrConfig.LunchRushBurstPerTruck);
                if (_due < burst)
                {
                    return;
                }
                _bursting = true;
                Cards.RrCardStats.Bursts++;
                Debug.Log($"[RR] Lunch Rush: a burst of {Mathf.FloorToInt(_due)} customers for {serving} trucks");
            }
            int[] lengths = RrLines.Lengths(EntityManager);
            for (int n = 0; n < MaxPerFrame && _due >= 1f; n++)
            {
                int truck = RrLines.ChooseTruck(EntityManager, -1, lengths);
                if (truck < 0)
                {
                    _due = 0f;
                    break;
                }
                _due -= 1f;
                // Cards set 2, Reputation Matters: a truck with lower reputation loses part of its arrivals.
                if (!Cards.RrCustomerCards.KeepsArrival(EntityManager, match, truck))
                {
                    continue;
                }
                if (Bring(truck, now, chosen: true))
                {
                    lengths[truck]++;
                }
            }
        }

        // First update of a service day: log the plan and the menu, and give every truck that can take customers one.
        private void OpenDay(SRrMatch match, int day, float now)
        {
            HashSet<int> dishes = RrLines.MainMenuDishes(EntityManager);
            var opened = new List<int>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                if (!RrTrucks.IsRunning(EntityManager, i))
                {
                    continue;
                }
                if (!RrLines.HasMenu(EntityManager, i, dishes))
                {
                    if (_noMenuLogged.Add(i))
                    {
                        Entity e = RrTrucks.Find(EntityManager, i);
                        Debug.LogWarning($"[RR] Truck {i} gets no customers: its dish {EntityManager.GetComponentData<CRrTruck>(e).Dish}"
                            + $" has no main menu item in the run (main items come from dishes {string.Join(",", dishes)})");
                    }
                    continue;
                }
                if (Bring(i, now, logPath: true))
                {
                    opened.Add(i);
                }
            }
            _due = -opened.Count;
            int serving = ServingTrucks(match);
            float dayLength = GetOrDefault<STime>().DayLength;
            Debug.Log($"[RR] Day {day} opens: {serving} trucks taking customers, about {ArrivalRules.PerDay(day, serving, dayLength):0.0} customers"
                + $" over {dayLength:0}s ({ArrivalRules.PerSecond(day, serving) * 60f:0.00}/min), first customer for trucks {string.Join(",", opened)};"
                + $" main menu dishes {string.Join(",", dishes)}");
        }

        private void HandleRequests(bool open, float now)
        {
            using NativeArray<CRrBringCustomerRequest> requests = _requests.ToComponentDataArray<CRrBringCustomerRequest>(Allocator.Temp);
            EntityManager.DestroyEntity(_requests);
            foreach (CRrBringCustomerRequest r in requests)
            {
                if (!open)
                {
                    Debug.Log($"[RR] Dev: no customer for truck {r.Truck}: customers only come during the day, before closing, in a running match");
                }
                else if (!RrTrucks.IsRunning(EntityManager, r.Truck))
                {
                    Debug.Log($"[RR] Dev: no customer for truck {r.Truck}: it is not running (uncrewed or eliminated)");
                }
                else if (!RrLines.HasMenu(EntityManager, r.Truck, RrLines.MainMenuDishes(EntityManager)))
                {
                    Debug.Log($"[RR] Dev: no customer for truck {r.Truck}: its dish has no main menu item");
                }
                else
                {
                    Bring(r.Truck, now, logPath: true);
                }
            }
        }

        private bool Bring(int truck, float now, bool logPath = false, bool chosen = false)
        {
            Entity group = RrWindow.SpawnCustomer(EntityManager, truck);
            if (group == Entity.Null)
            {
                return false;
            }
            RrLines.Join(EntityManager, group, truck, now);
            DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
            Vector3 from = members.Length > 0 ? EntityManager.GetComponentData<CPosition>(members[0].Customer).Position : Vector3.zero;
            string path = "";
            if (logPath)
            {
                RrTruckSpace space = RrLot.Host(EntityManager)?.Truck(truck);
                Vector3 to = space != null ? RrTruckSpace.World(space.WindowTile) : from;
                NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _path);
                path = $"; navmesh path to the window {_path.status}";
            }
            Debug.Log($"[RR] Arrival: customer {group} for truck {truck} from ({from.x:0.0},{from.z:0.0}){path}{(chosen ? "; " + RrLines.LastChoice : "")}");
            return true;
        }

        private int ServingTrucks(SRrMatch match) => ServingTrucks(EntityManager, match.TruckCount);

        // Trucks that can take customers: running and with their dish on the menu. What ArrivalRules' volume counts (also
        // read by the dev stats panel, Match/RrDevStats.cs).
        public static int ServingTrucks(EntityManager em, int truckCount)
        {
            HashSet<int> dishes = RrLines.MainMenuDishes(em);
            int serving = 0;
            for (int i = 0; i < truckCount; i++)
            {
                if (RrTrucks.IsRunning(em, i) && RrLines.HasMenu(em, i, dishes))
                {
                    serving++;
                }
            }
            return serving;
        }
    }

    // Keeps every truck's line in order, every frame:
    //  - first, window state left on a line customer is cleared (CleanLeftoverWindowState, below);
    //  - a truck that is not running (uncrewed or eliminated), and every truck once the match is over: its line and window
    //    customers leave the lot at no cost (RrWindow.SendAway), roadmap "Reputation and elimination" and "Dev support".
    //    Except in sudden death (v0.2): an eliminated truck's customers are dealt round robin to the trucks still running
    //    (DealOut);
    //  - the front of the line is seated at the window as soon as it is free (RrWindow.Seat); v0.2.1: its window bar
    //    will start at min(1, its line patience + StepUpPatienceBonus) (CRrStepUp, ApplyStepUpPatience). The others'
    //    line patience is not reset;
    //  - everyone else walks to their place (RrLines.Slot) with a vanilla CMoveToLocation, which CustomerView turns into
    //    NavMeshAgent movement (stopping distance 0.25 like vanilla ManageQueue), and turns to face the window;
    //  - CRrInLine.Arrived is set the first time a customer is within RrLines.ArriveDistance of its place. One still
    //    walking WindowArriveTimeoutSeconds after joining is put on its place (CPosition with ForceSnap, which
    //    UpdateViewPositions sends to the view as a forced position, as WindowWatchdogs does at the window);
    //  - CRrLine.Length is updated (the cheap line-length read).
    // Customers past the last place on the ground (RrLines.Capacity) all stand at the last place.
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateAfter(typeof(CustomerArrivals))]
    public class ManageLines : RestaurantSystem, IModSystem
    {
        private readonly List<(Entity Group, CRrInLine Place)>[] _lines = new List<(Entity, CRrInLine)>[RrLot.MaxTrucks];
        private EntityQuery _inLine;
        private EntityQuery _leftover;

        protected override void Initialise()
        {
            base.Initialise();
            _leftover = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CRrInLine) },
                Any = new ComponentType[]
                {
                    typeof(CGroupChoosingOrder), typeof(CGroupReadyToOrder), typeof(CGroupPromptedForOrder), typeof(CGroupAwaitingOrder),
                    typeof(CGroupAwaitingExtra), typeof(CGroupEating), typeof(CRequestWaitingForItem), typeof(CWaitingForItem),
                    typeof(CWaitingForItem.Marker), typeof(CGroupStartLeaving), typeof(CAssignedTable),
                },
                None = new ComponentType[] { typeof(CRrLeaving), typeof(CGroupLeaving) },
            });
            for (int i = 0; i < _lines.Length; i++)
            {
                _lines[i] = new List<(Entity, CRrInLine)>();
            }
            _inLine = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CRrInLine), typeof(CGroupMember) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CRrLeaving) },
            });
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            CleanLeftoverWindowState();
            float now = Time.TotalTime;
            int truckCount = Mathf.Min(match.TruckCount, _lines.Length);
            foreach (List<(Entity Group, CRrInLine Place)> list in _lines)
            {
                list.Clear();
            }
            using (NativeArray<Entity> groups = _inLine.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity g in groups)
                {
                    int truck = EntityManager.GetComponentData<CRrCustomer>(g).Truck;
                    if (truck < 0 || truck >= truckCount)
                    {
                        RrWindow.SendAway(EntityManager, g, $"in the line of truck {truck}, which doesn't exist");
                        continue;
                    }
                    _lines[truck].Add((g, EntityManager.GetComponentData<CRrInLine>(g)));
                }
            }
            for (int i = 0; i < truckCount; i++)
            {
                Entity truck = RrTrucks.Find(EntityManager, i);
                RrTruckSpace space = lot.Truck(i);
                if (truck == Entity.Null || space == null)
                {
                    continue;
                }
                CRrLine line = RrLines.LineOf(EntityManager, truck);
                List<(Entity Group, CRrInLine Place)> waiting = _lines[i];
                if (!RrTrucks.IsRunning(EntityManager, truck) || match.Ended)
                {
                    if (match.SuddenDeath && !match.Ended && RrTrucks.IsEliminated(EntityManager, truck))
                    {
                        waiting.Sort(BySeq);
                        DealOut(i, waiting, now);
                    }
                    else
                    {
                        ClearTruck(i, waiting, match.Ended ? "the match is over" : $"truck {i} is not running (uncrewed or eliminated)");
                    }
                    waiting.Clear();
                }
                else
                {
                    waiting.Sort(BySeq);
                    if (waiting.Count > 0 && !match.Ended && RrWindow.IsFree(EntityManager, i))
                    {
                        Entity front = waiting[0].Group;
                        // v0.2.1 (playtest 6): the window bar starts at min(1, its line patience + the step-up bonus).
                        float lineLeft = Mathf.Clamp01(waiting[0].Place.LineRemaining);
                        waiting.RemoveAt(0);
                        EntityManager.RemoveComponent<CRrInLine>(front);
                        if (RrWindow.Seat(EntityManager, front, i))
                        {
                            float fraction = Mathf.Min(1f, lineLeft + RrConfig.StepUpPatienceBonus);
                            if (fraction < 1f)
                            {
                                EntityManager.AddComponentData(front, new CRrStepUp { Fraction = fraction, LineRemaining = lineLeft });
                            }
                            else
                            {
                                Debug.Log($"[RR] Step-up truck {i}: line patience {lineLeft:0.000} + bonus {RrConfig.StepUpPatienceBonus:0.00}"
                                    + $" -> window bar full; customer {front}");
                            }
                        }
                        else
                        {
                            RrWindow.SendAway(EntityManager, front, "could not be seated at the window");
                        }
                    }
                    for (int k = 0; k < waiting.Count; k++)
                    {
                        Place(lot, space, k, waiting[k].Group, waiting[k].Place, now);
                    }
                }
                line.Length = waiting.Count;
                line.Standing = 0;
                foreach ((Entity group, CRrInLine _) in waiting)
                {
                    // Place() may have just set Arrived on the entity, so read it back rather than the copy in the list.
                    if (Has<CRrInLine>(group) && GetComponent<CRrInLine>(group).Arrived)
                    {
                        line.Standing++;
                    }
                }
                EntityManager.SetComponentData(truck, line);
            }
        }

        private static int BySeq((Entity Group, CRrInLine Place) a, (Entity Group, CRrInLine Place) b) => a.Place.Seq.CompareTo(b.Place.Seq);

        // v0.2 sudden death: an eliminated truck's customers are dealt round robin to the trucks still running (RrLines,
        // "sudden death"), the window customer first, then the line front to back. With no truck left they leave.
        private void DealOut(int truck, List<(Entity Group, CRrInLine Place)> waiting, float now)
        {
            var order = new List<(Entity Group, bool AtWindow)>();
            Entity window = RrWindow.Customer(EntityManager, truck);
            if (window != Entity.Null && !Has<CRrLeaving>(window) && !Has<CGroupStartLeaving>(window) && !Has<CGroupLeaving>(window))
            {
                order.Add((window, true));
            }
            foreach ((Entity group, CRrInLine _) in waiting)
            {
                order.Add((group, false));
            }
            if (order.Count == 0)
            {
                return;
            }
            int start = RrLines.DealNext[truck];
            int last = start >= 0 && RrTrucks.IsRunning(EntityManager, start) ? start : truck;
            RrLines.DealNext[truck] = -1;
            var counts = new Dictionary<int, int>();
            foreach ((Entity group, bool atWindow) in order)
            {
                int to = RrLines.NextRunning(EntityManager, last, truck);
                if (!RrLines.MoveTo(EntityManager, group, to, atWindow, now))
                {
                    RrWindow.SendAway(EntityManager, group, $"truck {truck} is out and no truck is left to take it");
                    continue;
                }
                last = to;
                counts.TryGetValue(to, out int n);
                counts[to] = n + 1;
            }
            var parts = new List<string>();
            foreach (KeyValuePair<int, int> c in counts)
            {
                parts.Add($"{c.Value} to truck {c.Key}");
            }
            Debug.Log($"[RR] Sudden death: truck {truck} is out; its {order.Count} customers are dealt out: {string.Join(", ", parts)}");
        }

        private void ClearTruck(int truck, List<(Entity Group, CRrInLine Place)> waiting, string why)
        {
            foreach ((Entity group, CRrInLine _) in waiting)
            {
                RrWindow.SendAway(EntityManager, group, why);
            }
            Entity window = RrWindow.Customer(EntityManager, truck);
            if (window != Entity.Null)
            {
                RrWindow.SendAway(EntityManager, window, why);
            }
        }

        private void Place(RrLot lot, RrTruckSpace space, int k, Entity group, CRrInLine inLine, float now)
        {
            DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
            if (members.Length == 0)
            {
                return;
            }
            Entity m = members[0].Customer;
            Vector3 slot = RrLines.Slot(lot, space, k);
            // Everyone in the line faces the truck's window.
            Vector3 ahead = RrTruckSpace.World(space.WindowTile);
            if (!Require(m, out CMoveToLocation move) || (move.Location - slot).sqrMagnitude > 0.0001f)
            {
                Set(m, new CMoveToLocation { Location = slot, DesiredFacing = ahead, StoppingDistance = 0.25f });
            }
            if (inLine.Arrived || !Require(m, out CPosition pos))
            {
                return;
            }
            if ((pos.Position - slot).sqrMagnitude < RrLines.ArriveDistance * RrLines.ArriveDistance)
            {
                inLine.Arrived = true;
                EntityManager.SetComponentData(group, inLine);
            }
            else if (now - inLine.JoinedAt > RrConfig.WindowArriveTimeoutSeconds)
            {
                Vector3 from = pos.Position;
                EntityManager.SetComponentData(m, new CPosition(slot, Quaternion.LookRotation(ahead - slot, Vector3.up)));
                inLine.Arrived = true;
                EntityManager.SetComponentData(group, inLine);
                Debug.LogWarning($"[RR] Line customer of truck {space.Index} not arriving after {RrConfig.WindowArriveTimeoutSeconds}s"
                    + $" (at ({from.x:0.0},{from.z:0.0}), dist {Vector3.Distance(from, slot):0.0}); put on its place {k}");
            }
        }

        // A window customer that transfers to another line is unseated (RrWindow.Unseat) inside UpdateCustomerStatesGroup, but
        // vanilla systems that already looked at it that frame have queued order state on command buffers that play later:
        // GroupHandleChoosingOrder (no leaving filter) can queue CGroupReadyToOrder on ECB.StateChanges (played by
        // CustomerStateChangesBarrier, OrderLast in that group), and AssignMenuRequests can add CWaitingForItem + its marker on
        // ECB.End. Left alone, a line customer would carry an order and an active vanilla bar, and could be seated with it.
        // Any CRrInLine group (not being sent away) with such state is put back to a plain waiting customer, before anyone
        // is seated this frame.
        private void CleanLeftoverWindowState()
        {
            if (_leftover.IsEmpty)
            {
                return;
            }
            using NativeArray<Entity> groups = _leftover.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                Debug.Log($"[RR] Line customer {group} of truck {EntityManager.GetComponentData<CRrCustomer>(group).Truck} had window state"
                    + " left over after a transfer; cleared");
                RrWindow.Unseat(EntityManager, group);
            }
        }
    }

    // Line patience (v0.2.1, playtest 6; before, one bar per truck that reset each time the line advanced, so it never
    // mattered). Each line customer has its own CRrInLine.LineRemaining (1 full), draining by dt / RrPatience.LineSeconds
    // while it has arrived at its place, during the day, in a running match; walking customers don't drain. It is not
    // reset when someone ahead is served or lost. A customer whose line patience reaches 0 is lost (RrLines.Lose:
    // transfer or leave, and the lost-customer event, as before). When it steps up to the window its line patience sets
    // its window bar (ManageLines, ApplyStepUpPatience). Cards and the lone-truck ramp change LineSeconds, so they apply.
    //
    // The truck's line bar shows the line patience of the arrived customer nearest the front (CRrLine.BarRemaining,
    // BarRunning while anyone has arrived). Drawn with vanilla views only, so every client sees it: one entity per truck
    // with CCustomerIndicator, CPosition and CRequiresView { CustomerIndicator, World }, the same view vanilla
    // ManageCustomerIndicators makes for a seated group (the window bar). Vanilla CustomerIndicatorView.UpdateView (job0:
    // every CLinkedView + CCustomerIndicator) copies HasPatience, Patience, PatienceReason, PatienceFactors and the drink
    // fields into its network-safe ViewData; the bar is drawn as Patience squared and flashes below 0.5. Queue is the
    // patience reason, so the bar shows vanilla's queue icon; no patience factors (icons) and no drink, exactly like
    // vanilla's own window bar. The entity has no CIndicator: vanilla DestroyOrphanedIndicators would delete it (its
    // source would need CHasIndicator). It sits just above the front place of the line. It exists only while the bar
    // runs, so an idle line shows nothing.
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateAfter(typeof(ManageLines))]
    public class TickLineBars : RestaurantSystem, IModSystem
    {
        private readonly int[] _frontSeq = new int[RrLot.MaxTrucks];
        private readonly float[] _frontLeft = new float[RrLot.MaxTrucks];
        private readonly bool[] _shown = new bool[RrLot.MaxTrucks];
        private readonly Entity[] _have = new Entity[RrLot.MaxTrucks];
        private EntityQuery _inLine;
        private EntityQuery _indicators;

        protected override void Initialise()
        {
            base.Initialise();
            _inLine = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CRrInLine) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CRrLeaving) },
            });
            _indicators = GetEntityQuery(typeof(CRrLineBarIndicator));
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            bool hasMatch = Require(out SRrMatch match);
            RrLot lot = RrLot.Host(EntityManager);
            int truckCount = hasMatch && lot != null ? Mathf.Min(match.TruckCount, RrLot.MaxTrucks) : 0;
            bool ticking = hasMatch && !match.Ended && Has<SIsDayTime>() && !Has<SGameOver>();
            // Paused like vanilla UpdateCustomerImpatience pauses the window bar: the no-patience cheat, an open restart-day popup.
            bool frozen = Has<SCheatNoPatienceDecrease>() || Has<RestartDayPopup.SPopup>();
            float now = Time.TotalTime;

            for (int t = 0; t < truckCount; t++)
            {
                _frontSeq[t] = int.MaxValue;
                _frontLeft[t] = 1f;
            }
            using (NativeArray<Entity> groups = _inLine.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity g in groups)
                {
                    CRrInLine place = EntityManager.GetComponentData<CRrInLine>(g);
                    int t = EntityManager.GetComponentData<CRrCustomer>(g).Truck;
                    if (!ticking || !place.Arrived || t < 0 || t >= truckCount)
                    {
                        continue;
                    }
                    Entity truck = RrTrucks.Find(EntityManager, t);
                    if (truck == Entity.Null || !RrTrucks.IsRunning(EntityManager, truck))
                    {
                        continue;
                    }
                    if (!frozen)
                    {
                        place.LineRemaining -= Time.DeltaTime / RrPatience.LineSeconds(EntityManager, truck);
                        EntityManager.SetComponentData(g, place);
                    }
                    if (place.LineRemaining <= 0f)
                    {
                        // Lose may move the customer to another truck's line (Join gives it fresh line patience).
                        RrLines.Lose(EntityManager, g, atWindow: false, now);
                        continue;
                    }
                    if (place.Seq < _frontSeq[t])
                    {
                        _frontSeq[t] = place.Seq;
                        _frontLeft[t] = place.LineRemaining;
                    }
                }
            }

            bool[] shown = _shown;
            System.Array.Clear(shown, 0, shown.Length);
            for (int i = 0; i < truckCount; i++)
            {
                Entity truck = RrTrucks.Find(EntityManager, i);
                if (truck == Entity.Null)
                {
                    continue;
                }
                CRrLine line = RrLines.LineOf(EntityManager, truck);
                line.BarRunning = _frontSeq[i] != int.MaxValue;
                line.BarRemaining = line.BarRunning ? Mathf.Clamp01(_frontLeft[i]) : 1f;
                EntityManager.SetComponentData(truck, line);
                shown[i] = line.BarRunning;
            }
            DrawBars(lot, shown);
        }

        // Keeps exactly one indicator entity per truck whose bar runs, and none for the others.
        private void DrawBars(RrLot lot, bool[] shown)
        {
            Entity[] have = _have;
            System.Array.Clear(have, 0, have.Length);
            if (!_indicators.IsEmpty)
            {
                using NativeArray<Entity> indicators = _indicators.ToEntityArray(Allocator.Temp);
                foreach (Entity e in indicators)
                {
                    int t = EntityManager.GetComponentData<CRrLineBarIndicator>(e).Truck;
                    if (t < 0 || t >= have.Length || !shown[t] || have[t] != Entity.Null)
                    {
                        EntityManager.DestroyEntity(e);
                        continue;
                    }
                    have[t] = e;
                }
            }
            for (int t = 0; t < shown.Length; t++)
            {
                if (!shown[t])
                {
                    continue;
                }
                Entity truck = RrTrucks.Find(EntityManager, t);
                RrTruckSpace space = lot?.Truck(t);
                if (truck == Entity.Null || space == null)
                {
                    continue;
                }
                Entity bar = have[t];
                if (bar == Entity.Null)
                {
                    bar = EntityManager.CreateEntity(typeof(CRrLineBarIndicator), typeof(CCustomerIndicator), typeof(CPosition), typeof(CRequiresView));
                    EntityManager.SetComponentData(bar, new CRrLineBarIndicator { Truck = t });
                    EntityManager.SetComponentData(bar, new CRequiresView { Type = ViewType.CustomerIndicator, ViewMode = ViewMode.World });
                    EntityManager.SetComponentData(bar, new CPosition(RrLines.Slot(lot, space, 0) + new Vector3(0f, 0.1f, 0f)));
                    Debug.Log($"[RR] Line bar shown for truck {t} ({RrPatience.LineSeconds(EntityManager, truck):0}s)");
                }
                EntityManager.SetComponentData(bar, new CCustomerIndicator
                {
                    HasPatience = true,
                    Patience = Mathf.Clamp01(EntityManager.GetComponentData<CRrLine>(truck).BarRemaining),
                    PatienceReason = PatienceReason.Queue,
                });
            }
        }
    }

    // The window bar is the window customer's own vanilla patience (CPatience, drawn by ManageCustomerIndicators at the
    // hatch while the group has CAtTable): WaitForFood once the order is taken, then GetFoodDelivered after the first
    // main of a multi-item order is delivered (HandleDeliveryPatience starts that phase full). Its length comes from
    // CCustomerSettings.Patience[reason], which vanilla UpdateCustomerGroupSettings re-derives every frame for seated
    // groups as BasePatience x the table set's CTableSetModifier.PatienceModifiers (ApplyModifiers with offset 0; the
    // modifiers are Ones unless decorations or decor appliances near the table change them, ApplyTableModifiers /
    // ApplyDecorationModifiers), and UpdateCustomerImpatience drains it at dt x PatiencePlayerCountModifier(players)
    // (players = CPlayer + CPosition). So BasePatience is set every frame it differs to
    //   WaitForFood      = RrPatience.WindowSeconds x player factor
    //   GetFoodDelivered = WindowSeconds x vanilla's own ratio (PatienceValues.Default: 15 s / 90 s) x player factor,
    // so the bar lasts WindowSeconds of real time whatever the session size, times the hatch's table modifier: since the
    // user's decision of 2026-11-26 an appliance touching the hatch (HatchEffectRange) changes the bar as vanilla would
    // (before, the modifier was divided out, so a debuff only showed its icon). Not
    // neutralised (decor is out of the shop until milestone F decides): the modifiers' flags (BonusPatienceWhenNearby
    // halves the drain with a player within 2) and additive FoodDeliverBonus, and the dish's own ExtraTimeGranted, which
    // AssignMenuRequests adds to the bar (allow_over) when the order is taken, so a dish that grants time has a longer bar.
    [UpdateBefore(typeof(UpdateCustomerGroupSettings))]
    public class ApplyWindowPatience : GameSystemBase, IModSystem
    {
        private static readonly float DeliveredRatio = PatienceValues.Default.GetFoodDelivered / PatienceValues.Default.WaitForFood;

        // Last WindowSeconds logged per truck, so the log shows each truck's length once and again only when it changes.
        private readonly float[] _logged = new float[Lot.RrLot.MaxTrucks];
        private EntityQuery _atWindow;
        private EntityQuery _players;

        protected override void Initialise()
        {
            base.Initialise();
            _atWindow = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CRrAtWindow), typeof(CCustomerSettings) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CRrLeaving) },
            });
            _players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
        }

        protected override void OnUpdate()
        {
            if (_atWindow.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            float factor = DifficultyHelpers.PatiencePlayerCountModifier(_players.CalculateEntityCount());
            using NativeArray<Entity> groups = _atWindow.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                int index = EntityManager.GetComponentData<CRrCustomer>(group).Truck;
                Entity truck = RrTrucks.Find(EntityManager, index);
                float real = RrPatience.WindowSeconds(EntityManager, truck);
                // Vanilla multiplies this by the hatch's table modifier (PatienceValues.ApplyModifiers); only logged here.
                float table = 1f;
                if (Require(group, out CAssignedTable assigned) && Require(assigned.Table, out CTableSetModifier modifier))
                {
                    table = modifier.PatienceModifiers.WaitForFood;
                }
                float wait = real * factor;
                float delivered = real * DeliveredRatio * factor;
                CCustomerSettings settings = EntityManager.GetComponentData<CCustomerSettings>(group);
                if (Mathf.Abs(settings.BasePatience.WaitForFood - wait) < 0.01f && Mathf.Abs(settings.BasePatience.GetFoodDelivered - delivered) < 0.01f)
                {
                    continue;
                }
                settings.BasePatience.WaitForFood = wait;
                settings.BasePatience.GetFoodDelivered = delivered;
                EntityManager.SetComponentData(group, settings);
                if (index >= 0 && index < _logged.Length && Mathf.Abs(_logged[index] - (real * table)) > 0.5f)
                {
                    _logged[index] = real * table;
                    int dish = truck != Entity.Null ? EntityManager.GetComponentData<CRrTruck>(truck).Dish : 0;
                    Debug.Log($"[RR] Window patience truck {index}: {real:0.0}s (base {RrConfig.WindowPatienceSeconds}s, dish {dish}"
                        + $" {RrPatience.Stars(dish)} stars: recipe bonus x{RrPatience.RecipeBonus(dish):0.00}, scale x{RrPatience.Scale(EntityManager):0.00});"
                        + $" after delivery {real * DeliveredRatio:0.0}s; player factor {factor:0.00}, table modifier {table:0.00}"
                        + $" (bar {real * table:0.0}s)");
                }
            }
        }
    }

    // The booking desk (any appliance with CAccelerateTimeAfterDuration) makes vanilla BringNextCustomerAfterDuration jump
    // STime forward to the next vanilla scheduled customer, or with no schedule (RR drops it) straight to closing time,
    // and pays 3 + day/2. In a match that would let one team end everyone's service early, so the property is removed
    // from every such appliance: the desk stays as furniture and does nothing. (Milestone F's removal list keeps it out of
    // the shop.)
    public class DisableBookingDesks : RestaurantSystem, IModSystem
    {
        private EntityQuery _desks;

        protected override void Initialise()
        {
            base.Initialise();
            _desks = GetEntityQuery(typeof(CAccelerateTimeAfterDuration));
        }

        protected override void OnUpdate()
        {
            if (_desks.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            Debug.Log($"[RR] {_desks.CalculateEntityCount()} booking desks disabled (no time skip in a match)");
            EntityManager.RemoveComponent<CAccelerateTimeAfterDuration>(_desks);
        }
    }
}
