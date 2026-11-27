using System.Collections.Generic;
using FoodTruckFrenzy.Hatch;
using FoodTruckFrenzy.Lot;
using FoodTruckFrenzy.Match;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.AI;

namespace FoodTruckFrenzy.Lines
{
    // Brings the customers (roadmap "Volume", "Choosing a truck", "closing time"). While the service day is open (day,
    // STime.TimeOfDayUnbounded < 1, match running, not practice or game over) customers arrive at ArrivalRules' rate for
    // the trucks that can take customers right now (running, i.e. crewed and not eliminated, and with their dish on the
    // menu), counted every frame, so an elimination or a crew leaving changes the rate at once. When the day opens every
    // such truck gets one straight away, and that is taken off the day's total, so the total stays ArrivalRules.PerDay.
    // The opened day is kept in SFtfMatch.OpenedDay (saved), so a restarted day opens again and a new match starts clean.
    // Each arrival is a plain single customer (FtfWindow.SpawnCustomer: vanilla generic customer type, one member, not a
    // cat) that joins the back of a truck chosen by FtfLines.ChooseTruck. After closing nobody new arrives; vanilla
    // AdvanceTime ends the day once TimeOfDayUnbounded >= 1 and no CCustomerGroup is left, so the lines drain first
    // (served or lost). Also serves the dev menu's "Bring a customer" (CFtfBringCustomerRequest), under the same opening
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

        protected override void Initialise()
        {
            base.Initialise();
            _requests = GetEntityQuery(typeof(CFtfBringCustomerRequest));
        }

        protected override void OnUpdate()
        {
            if (!FTFFeatures.IsMatch(EntityManager) || !Require(out SFtfMatch match))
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
            _due += Time.DeltaTime * ArrivalRules.PerSecond(day, serving);
            if (_due < 1f)
            {
                return;
            }
            int[] lengths = FtfLines.Lengths(EntityManager);
            for (int n = 0; n < MaxPerFrame && _due >= 1f; n++)
            {
                int truck = FtfLines.ChooseTruck(EntityManager, -1, lengths);
                if (truck < 0)
                {
                    _due = 0f;
                    break;
                }
                _due -= 1f;
                if (Bring(truck, now, chosen: true))
                {
                    lengths[truck]++;
                }
            }
        }

        // First update of a service day: log the plan and the menu, and give every truck that can take customers one.
        private void OpenDay(SFtfMatch match, int day, float now)
        {
            HashSet<int> dishes = FtfLines.MainMenuDishes(EntityManager);
            var opened = new List<int>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                if (!FtfTrucks.IsRunning(EntityManager, i))
                {
                    continue;
                }
                if (!FtfLines.HasMenu(EntityManager, i, dishes))
                {
                    if (_noMenuLogged.Add(i))
                    {
                        Entity e = FtfTrucks.Find(EntityManager, i);
                        Debug.LogWarning($"[FTF] Truck {i} gets no customers: its dish {EntityManager.GetComponentData<CFtfTruck>(e).Dish}"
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
            Debug.Log($"[FTF] Day {day} opens: {serving} trucks taking customers, about {ArrivalRules.PerDay(day, serving, dayLength):0.0} customers"
                + $" over {dayLength:0}s ({ArrivalRules.PerSecond(day, serving) * 60f:0.00}/min), first customer for trucks {string.Join(",", opened)};"
                + $" main menu dishes {string.Join(",", dishes)}");
        }

        private void HandleRequests(bool open, float now)
        {
            using NativeArray<CFtfBringCustomerRequest> requests = _requests.ToComponentDataArray<CFtfBringCustomerRequest>(Allocator.Temp);
            EntityManager.DestroyEntity(_requests);
            foreach (CFtfBringCustomerRequest r in requests)
            {
                if (!open)
                {
                    Debug.Log($"[FTF] Dev: no customer for truck {r.Truck}: customers only come during the day, before closing, in a running match");
                }
                else if (!FtfTrucks.IsRunning(EntityManager, r.Truck))
                {
                    Debug.Log($"[FTF] Dev: no customer for truck {r.Truck}: it is not running (uncrewed or eliminated)");
                }
                else if (!FtfLines.HasMenu(EntityManager, r.Truck, FtfLines.MainMenuDishes(EntityManager)))
                {
                    Debug.Log($"[FTF] Dev: no customer for truck {r.Truck}: its dish has no main menu item");
                }
                else
                {
                    Bring(r.Truck, now, logPath: true);
                }
            }
        }

        private bool Bring(int truck, float now, bool logPath = false, bool chosen = false)
        {
            Entity group = FtfWindow.SpawnCustomer(EntityManager, truck);
            if (group == Entity.Null)
            {
                return false;
            }
            FtfLines.Join(EntityManager, group, truck, now);
            DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
            Vector3 from = members.Length > 0 ? EntityManager.GetComponentData<CPosition>(members[0].Customer).Position : Vector3.zero;
            string path = "";
            if (logPath)
            {
                FtfTruckSpace space = FtfLot.Host(EntityManager)?.Truck(truck);
                Vector3 to = space != null ? FtfTruckSpace.World(space.WindowTile) : from;
                NavMesh.CalculatePath(from, to, NavMesh.AllAreas, _path);
                path = $"; navmesh path to the window {_path.status}";
            }
            Debug.Log($"[FTF] Arrival: customer {group} for truck {truck} from ({from.x:0.0},{from.z:0.0}){path}{(chosen ? "; " + FtfLines.LastChoice : "")}");
            return true;
        }

        // Trucks that can take customers: running and with their dish on the menu. What ArrivalRules' volume counts.
        private int ServingTrucks(SFtfMatch match)
        {
            HashSet<int> dishes = FtfLines.MainMenuDishes(EntityManager);
            int serving = 0;
            for (int i = 0; i < match.TruckCount; i++)
            {
                if (FtfTrucks.IsRunning(EntityManager, i) && FtfLines.HasMenu(EntityManager, i, dishes))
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
    //    customers leave the lot at no cost (FtfWindow.SendAway), roadmap "Reputation and elimination" and "Dev support".
    //    Customers are never handed on;
    //  - the front of the line is seated at the window as soon as it is free (FtfWindow.Seat), and the line bar resets
    //    (the line advanced);
    //  - everyone else walks to their place (FtfLines.Slot) with a vanilla CMoveToLocation, which CustomerView turns into
    //    NavMeshAgent movement (stopping distance 0.25 like vanilla ManageQueue), and turns to face the window;
    //  - CFtfInLine.Arrived is set the first time a customer is within FtfLines.ArriveDistance of its place. One still
    //    walking WindowArriveTimeoutSeconds after joining is put on its place (CPosition with ForceSnap, which
    //    UpdateViewPositions sends to the view as a forced position, as WindowWatchdogs does at the window);
    //  - CFtfLine.Length is updated (the cheap line-length read).
    // Customers past the last place on the ground (FtfLines.Capacity) all stand at the last place.
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateAfter(typeof(CustomerArrivals))]
    public class ManageLines : RestaurantSystem, IModSystem
    {
        private readonly List<(Entity Group, CFtfInLine Place)>[] _lines = new List<(Entity, CFtfInLine)>[FtfLot.MaxTrucks];
        private EntityQuery _inLine;
        private EntityQuery _leftover;

        protected override void Initialise()
        {
            base.Initialise();
            _leftover = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CFtfCustomer), typeof(CFtfInLine) },
                Any = new ComponentType[]
                {
                    typeof(CGroupChoosingOrder), typeof(CGroupReadyToOrder), typeof(CGroupPromptedForOrder), typeof(CGroupAwaitingOrder),
                    typeof(CGroupAwaitingExtra), typeof(CGroupEating), typeof(CRequestWaitingForItem), typeof(CWaitingForItem),
                    typeof(CWaitingForItem.Marker), typeof(CGroupStartLeaving), typeof(CAssignedTable),
                },
                None = new ComponentType[] { typeof(CFtfLeaving), typeof(CGroupLeaving) },
            });
            for (int i = 0; i < _lines.Length; i++)
            {
                _lines[i] = new List<(Entity, CFtfInLine)>();
            }
            _inLine = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CFtfCustomer), typeof(CFtfInLine), typeof(CGroupMember) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CFtfLeaving) },
            });
        }

        protected override void OnUpdate()
        {
            if (!Require(out SFtfMatch match) || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            CleanLeftoverWindowState();
            float now = Time.TotalTime;
            int truckCount = Mathf.Min(match.TruckCount, _lines.Length);
            foreach (List<(Entity Group, CFtfInLine Place)> list in _lines)
            {
                list.Clear();
            }
            using (NativeArray<Entity> groups = _inLine.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity g in groups)
                {
                    int truck = EntityManager.GetComponentData<CFtfCustomer>(g).Truck;
                    if (truck < 0 || truck >= truckCount)
                    {
                        FtfWindow.SendAway(EntityManager, g, $"in the line of truck {truck}, which doesn't exist");
                        continue;
                    }
                    _lines[truck].Add((g, EntityManager.GetComponentData<CFtfInLine>(g)));
                }
            }
            for (int i = 0; i < truckCount; i++)
            {
                Entity truck = FtfTrucks.Find(EntityManager, i);
                FtfTruckSpace space = lot.Truck(i);
                if (truck == Entity.Null || space == null)
                {
                    continue;
                }
                CFtfLine line = FtfLines.LineOf(EntityManager, truck);
                List<(Entity Group, CFtfInLine Place)> waiting = _lines[i];
                if (!FtfTrucks.IsRunning(EntityManager, truck) || match.Ended)
                {
                    ClearTruck(i, waiting, match.Ended ? "the match is over" : $"truck {i} is not running (uncrewed or eliminated)");
                    waiting.Clear();
                }
                else
                {
                    waiting.Sort(BySeq);
                    if (waiting.Count > 0 && !match.Ended && FtfWindow.IsFree(EntityManager, i))
                    {
                        Entity front = waiting[0].Group;
                        waiting.RemoveAt(0);
                        EntityManager.RemoveComponent<CFtfInLine>(front);
                        if (FtfWindow.Seat(EntityManager, front, i))
                        {
                            line.BarRemaining = 1f;
                        }
                        else
                        {
                            FtfWindow.SendAway(EntityManager, front, "could not be seated at the window");
                        }
                    }
                    for (int k = 0; k < waiting.Count; k++)
                    {
                        Place(lot, space, k, waiting[k].Group, waiting[k].Place, now);
                    }
                }
                line.Length = waiting.Count;
                EntityManager.SetComponentData(truck, line);
            }
        }

        private static int BySeq((Entity Group, CFtfInLine Place) a, (Entity Group, CFtfInLine Place) b) => a.Place.Seq.CompareTo(b.Place.Seq);

        private void ClearTruck(int truck, List<(Entity Group, CFtfInLine Place)> waiting, string why)
        {
            foreach ((Entity group, CFtfInLine _) in waiting)
            {
                FtfWindow.SendAway(EntityManager, group, why);
            }
            Entity window = FtfWindow.Customer(EntityManager, truck);
            if (window != Entity.Null)
            {
                FtfWindow.SendAway(EntityManager, window, why);
            }
        }

        private void Place(FtfLot lot, FtfTruckSpace space, int k, Entity group, CFtfInLine inLine, float now)
        {
            DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
            if (members.Length == 0)
            {
                return;
            }
            Entity m = members[0].Customer;
            Vector3 slot = FtfLines.Slot(lot, space, k);
            // Everyone in the line faces the truck's window.
            Vector3 ahead = FtfTruckSpace.World(space.WindowTile);
            if (!Require(m, out CMoveToLocation move) || (move.Location - slot).sqrMagnitude > 0.0001f)
            {
                Set(m, new CMoveToLocation { Location = slot, DesiredFacing = ahead, StoppingDistance = 0.25f });
            }
            if (inLine.Arrived || !Require(m, out CPosition pos))
            {
                return;
            }
            if ((pos.Position - slot).sqrMagnitude < FtfLines.ArriveDistance * FtfLines.ArriveDistance)
            {
                inLine.Arrived = true;
                EntityManager.SetComponentData(group, inLine);
            }
            else if (now - inLine.JoinedAt > FtfConfig.WindowArriveTimeoutSeconds)
            {
                Vector3 from = pos.Position;
                EntityManager.SetComponentData(m, new CPosition(slot, Quaternion.LookRotation(ahead - slot, Vector3.up)));
                inLine.Arrived = true;
                EntityManager.SetComponentData(group, inLine);
                Debug.LogWarning($"[FTF] Line customer of truck {space.Index} not arriving after {FtfConfig.WindowArriveTimeoutSeconds}s"
                    + $" (at ({from.x:0.0},{from.z:0.0}), dist {Vector3.Distance(from, slot):0.0}); put on its place {k}");
            }
        }

        // A window customer that transfers to another line is unseated (FtfWindow.Unseat) inside UpdateCustomerStatesGroup, but
        // vanilla systems that already looked at it that frame have queued order state on command buffers that play later:
        // GroupHandleChoosingOrder (no leaving filter) can queue CGroupReadyToOrder on ECB.StateChanges (played by
        // CustomerStateChangesBarrier, OrderLast in that group), and AssignMenuRequests can add CWaitingForItem + its marker on
        // ECB.End. Left alone, a line customer would carry an order and an active vanilla bar, and could be seated with it.
        // Any CFtfInLine group (not being sent away) with such state is put back to a plain waiting customer, before anyone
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
                Debug.Log($"[FTF] Line customer {group} of truck {EntityManager.GetComponentData<CFtfCustomer>(group).Truck} had window state"
                    + " left over after a transfer; cleared");
                FtfWindow.Unseat(EntityManager, group);
            }
        }
    }

    // The line bar of every running truck (roadmap: "the line bar, shared by everyone waiting behind [the window
    // customer]. It runs only while someone is waiting in line and resets each time the line advances"). Host side it is
    // CFtfLine.BarRemaining, draining by dt / FtfPatience.LineSeconds while at least one line customer has arrived at its
    // place, during the day, in a running match. At 0 the arrived customer that has waited longest (lowest Seq) is lost
    // (FtfLines.Lose: transfer or leave, and the lost-customer event) and the bar starts again from full; one expiry
    // removes one customer. ManageLines refills it whenever the front is seated.
    //
    // Drawn with vanilla views only, so every client sees it: one entity per truck with CCustomerIndicator, CPosition
    // and CRequiresView { CustomerIndicator, World }, the same view vanilla ManageCustomerIndicators makes for a seated
    // group (the window bar). Vanilla CustomerIndicatorView.UpdateView (job0: every CLinkedView + CCustomerIndicator)
    // copies HasPatience, Patience, PatienceReason, PatienceFactors and the drink fields into its network-safe ViewData;
    // the bar is drawn as Patience squared and flashes below 0.5. Queue is the patience reason, so the bar shows vanilla's
    // queue icon; no patience factors (icons) and no drink, exactly like vanilla's own window bar. The entity has no
    // CIndicator: vanilla DestroyOrphanedIndicators would delete it (its source would need CHasIndicator). It sits just
    // above the front place of the line. It exists only while the bar runs, so an idle line shows nothing.
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateAfter(typeof(ManageLines))]
    public class TickLineBars : RestaurantSystem, IModSystem
    {
        private readonly Entity[] _oldest = new Entity[FtfLot.MaxTrucks];
        private readonly int[] _oldestSeq = new int[FtfLot.MaxTrucks];
        private readonly bool[] _shown = new bool[FtfLot.MaxTrucks];
        private readonly Entity[] _have = new Entity[FtfLot.MaxTrucks];
        private EntityQuery _inLine;
        private EntityQuery _indicators;

        protected override void Initialise()
        {
            base.Initialise();
            _inLine = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CFtfCustomer), typeof(CFtfInLine) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CFtfLeaving) },
            });
            _indicators = GetEntityQuery(typeof(CFtfLineBarIndicator));
        }

        protected override void OnUpdate()
        {
            if (!FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            bool hasMatch = Require(out SFtfMatch match);
            FtfLot lot = FtfLot.Host(EntityManager);
            int truckCount = hasMatch && lot != null ? Mathf.Min(match.TruckCount, FtfLot.MaxTrucks) : 0;
            bool ticking = hasMatch && !match.Ended && Has<SIsDayTime>() && !Has<SGameOver>();
            // Paused like vanilla UpdateCustomerImpatience pauses the window bar: the no-patience cheat, an open restart-day popup.
            bool frozen = Has<SCheatNoPatienceDecrease>() || Has<RestartDayPopup.SPopup>();

            // The arrived customer that has waited longest in each line.
            Entity[] oldest = _oldest;
            int[] oldestSeq = _oldestSeq;
            System.Array.Clear(oldest, 0, oldest.Length);
            using (NativeArray<Entity> groups = _inLine.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity g in groups)
                {
                    CFtfInLine place = EntityManager.GetComponentData<CFtfInLine>(g);
                    int t = EntityManager.GetComponentData<CFtfCustomer>(g).Truck;
                    if (place.Arrived && t >= 0 && t < oldest.Length && (oldest[t] == Entity.Null || place.Seq < oldestSeq[t]))
                    {
                        oldest[t] = g;
                        oldestSeq[t] = place.Seq;
                    }
                }
            }

            bool[] shown = _shown;
            System.Array.Clear(shown, 0, shown.Length);
            float now = Time.TotalTime;
            for (int i = 0; i < truckCount; i++)
            {
                Entity truck = FtfTrucks.Find(EntityManager, i);
                if (truck == Entity.Null)
                {
                    continue;
                }
                CFtfLine line = FtfLines.LineOf(EntityManager, truck);
                if (!ticking || oldest[i] == Entity.Null || !FtfTrucks.IsRunning(EntityManager, truck))
                {
                    line.BarRunning = false;
                    line.BarRemaining = 1f;
                }
                else
                {
                    if (!line.BarRunning)
                    {
                        line.BarRunning = true;
                        line.BarRemaining = 1f;
                    }
                    if (!frozen)
                    {
                        line.BarRemaining -= Time.DeltaTime / FtfPatience.LineSeconds(EntityManager, truck);
                    }
                    if (line.BarRemaining <= 0f)
                    {
                        // Lose may move the customer to another truck's line, which only touches that truck's CFtfLine.
                        EntityManager.SetComponentData(truck, line);
                        FtfLines.Lose(EntityManager, oldest[i], atWindow: false, now);
                        line = EntityManager.GetComponentData<CFtfLine>(truck);
                        line.BarRemaining = 1f;
                    }
                }
                EntityManager.SetComponentData(truck, line);
                shown[i] = line.BarRunning;
            }
            DrawBars(lot, shown);
        }

        // Keeps exactly one indicator entity per truck whose bar runs, and none for the others.
        private void DrawBars(FtfLot lot, bool[] shown)
        {
            Entity[] have = _have;
            System.Array.Clear(have, 0, have.Length);
            if (!_indicators.IsEmpty)
            {
                using NativeArray<Entity> indicators = _indicators.ToEntityArray(Allocator.Temp);
                foreach (Entity e in indicators)
                {
                    int t = EntityManager.GetComponentData<CFtfLineBarIndicator>(e).Truck;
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
                Entity truck = FtfTrucks.Find(EntityManager, t);
                FtfTruckSpace space = lot?.Truck(t);
                if (truck == Entity.Null || space == null)
                {
                    continue;
                }
                Entity bar = have[t];
                if (bar == Entity.Null)
                {
                    bar = EntityManager.CreateEntity(typeof(CFtfLineBarIndicator), typeof(CCustomerIndicator), typeof(CPosition), typeof(CRequiresView));
                    EntityManager.SetComponentData(bar, new CFtfLineBarIndicator { Truck = t });
                    EntityManager.SetComponentData(bar, new CRequiresView { Type = ViewType.CustomerIndicator, ViewMode = ViewMode.World });
                    EntityManager.SetComponentData(bar, new CPosition(FtfLines.Slot(lot, space, 0) + new Vector3(0f, 0.1f, 0f)));
                    Debug.Log($"[FTF] Line bar shown for truck {t} ({FtfPatience.LineSeconds(EntityManager, truck):0}s)");
                }
                EntityManager.SetComponentData(bar, new CCustomerIndicator
                {
                    HasPatience = true,
                    Patience = Mathf.Clamp01(EntityManager.GetComponentData<CFtfLine>(truck).BarRemaining),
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
    //   WaitForFood      = FtfPatience.WindowSeconds x player factor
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
        private readonly float[] _logged = new float[Lot.FtfLot.MaxTrucks];
        private EntityQuery _atWindow;
        private EntityQuery _players;

        protected override void Initialise()
        {
            base.Initialise();
            _atWindow = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CFtfCustomer), typeof(CFtfAtWindow), typeof(CCustomerSettings) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CFtfLeaving) },
            });
            _players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
        }

        protected override void OnUpdate()
        {
            if (_atWindow.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            float factor = DifficultyHelpers.PatiencePlayerCountModifier(_players.CalculateEntityCount());
            using NativeArray<Entity> groups = _atWindow.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                int index = EntityManager.GetComponentData<CFtfCustomer>(group).Truck;
                Entity truck = FtfTrucks.Find(EntityManager, index);
                float real = FtfPatience.WindowSeconds(EntityManager, truck);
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
                    int dish = truck != Entity.Null ? EntityManager.GetComponentData<CFtfTruck>(truck).Dish : 0;
                    Debug.Log($"[FTF] Window patience truck {index}: {real:0.0}s (base {FtfConfig.WindowPatienceSeconds}s, dish {dish}"
                        + $" {FtfPatience.Stars(dish)} stars: recipe bonus x{FtfPatience.RecipeBonus(dish):0.00}, scale x{FtfPatience.Scale(EntityManager):0.00});"
                        + $" after delivery {real * DeliveredRatio:0.0}s; player factor {factor:0.00}, table modifier {table:0.00}"
                        + $" (bar {real * table:0.0}s)");
                }
            }
        }
    }

    // The booking desk (any appliance with CAccelerateTimeAfterDuration) makes vanilla BringNextCustomerAfterDuration jump
    // STime forward to the next vanilla scheduled customer, or with no schedule (FTF drops it) straight to closing time,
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
            if (_desks.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            Debug.Log($"[FTF] {_desks.CalculateEntityCount()} booking desks disabled (no time skip in a match)");
            EntityManager.RemoveComponent<CAccelerateTimeAfterDuration>(_desks);
        }
    }
}
