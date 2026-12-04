using System.Collections.Generic;
using System.Reflection;
using RollingRivals.Lot;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Questions other code (and milestones G and H) ask about the match's phase. Host only.
    public static class RrPhases
    {
        private static World _world;
        private static EntityQuery _phase;

        public static bool TryGet(EntityManager em, out SRrPhase phase)
        {
            if (_world != em.World)
            {
                _world = em.World;
                _phase = em.CreateEntityQuery(ComponentType.ReadOnly<SRrPhase>());
            }
            phase = default;
            if (_phase.CalculateEntityCount() != 1)
            {
                return false;
            }
            phase = _phase.GetSingleton<SRrPhase>();
            return true;
        }

        // The match is in a setup phase: night 0 before everyone has joined, or a running setup timer (roadmap "a team can
        // rename the truck during any setup phase"). False outside a match.
        public static bool InSetup(EntityManager em) =>
            TryGet(em, out SRrPhase phase) && (phase.Phase == RrPhase.Waiting || phase.Phase == RrPhase.Setup);

        public sealed class FlowReport
        {
            public string phase;
            public float remaining;
            public float reveal;
            public bool inputFrozen;
            public int day;
            public int readyMask;
            public int neededMask;
            public int finalDay;
            public int setupSeconds;
            public bool rosterClosed;
            public bool suddenDeath;
            public bool suddenDeathNext;
            public bool ended;
            public int winner;
            public float patienceScale;
            public bool clockStopped;
        }

        // Test hook (the harness's "call RollingRivals.Match.RrPhases.Report"): the host's match flow state, or null
        // outside a match.
        public static FlowReport Report()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (!RrMatchRecord.TryGet(em, out SRrMatch match) || !TryGet(em, out SRrPhase phase))
            {
                return null;
            }
            using EntityQuery time = em.CreateEntityQuery(ComponentType.ReadOnly<STime>());
            return new FlowReport
            {
                phase = phase.Phase.ToString(),
                remaining = phase.Remaining,
                reveal = phase.Reveal,
                inputFrozen = RrInputFreeze.Frozen(em),
                day = phase.Day,
                readyMask = phase.ReadyMask,
                neededMask = phase.NeededMask,
                finalDay = match.FinalDay,
                setupSeconds = match.SetupSeconds,
                rosterClosed = match.RosterClosed,
                suddenDeath = match.SuddenDeath,
                suddenDeathNext = match.SuddenDeathNext,
                ended = match.Ended,
                winner = match.Winner,
                patienceScale = Lines.RrPatience.Scale(em),
                clockStopped = time.CalculateEntityCount() == 1 && time.GetSingleton<STime>().ForcePause,
            };
        }
    }

    // The match's day (roadmap "How a match runs", "How a match ends"), host only. Each day: timed setup -> 3-second
    // countdown -> service; each night: a short results banner, then the setup timer again for everyone at once.
    //  - Waiting (night 0) -> Setup for day 1 once no player is still joining.
    //  - Setup: SRrMatch.SetupSeconds of game time (it stops while the game is paused). Countdown when every player on a
    //    running truck has pressed ready in vanilla's ready view (v0.2: RrReadyUp, SRrPhase.ReadyMask), when the timer runs out, or
    //    on vanilla StartNewDay.STriggerStartDay (only MechChef's start_day sets it in a match: vanilla's one
    //    producer, StartPracticePopup, can't open).
    //    A setup whose day drew a card starts with the card reveal (SRrPhase.Reveal): it stays up until every player on a
    //    running truck readies up (or the optional cardRevealSeconds fallback runs out). Players can't move or interact
    //    meanwhile (RrInputFreeze) but can ready up (RrRevealReady), and the setup timer waits until it is over. That
    //    ready only dismisses the card: the ready state is cleared and players ready up again to start the day.
    //  - Countdown: RrConfig.CountdownSeconds; not cancelled once started. At 0 the day starts: carried
    //    appliances are put down in their truck and unopened parcels opened (vanilla StartNewDay refuses both), each
    //    truck's reputation is noted for the banner, then vanilla's own StartNewDay.BecomeDay runs (SDay + 1, day flags,
    //    table update). Day 1's service closes the roster. A sudden-death day stops the clock (STime.ForcePause), so
    //    closing never comes and customers keep arriving.
    //  - Service: vanilla AdvanceTime runs the day and ends it once closing has passed and no customer is left.
    //    In sudden death (v0.2), SRrPatienceScale follows ReputationRules.SuddenDeathPatienceScale and arrivals
    //    ArrivalRules.SuddenDeathPerSecond, both from SRrMatch.SuddenDeathElapsed.
    //  - Night (SIsNightTime while in Service): after the final day, the highest reputation wins; a tie at the top starts
    //    sudden death between the tied trucks (the others are eliminated). Otherwise the banner (DayBannerSeconds).
    //  - Results (whenever SRrMatch.Ended): the clock stops, ResultsSeconds, then back to HQ with
    //    StartSceneTransition(Franchise), what vanilla QuitToLobbyPopup does. Nothing is saved (VanillaFlowPatches).
    // Vanilla's own start of day, warnings, practice mode, restart and end-of-day summary are switched off in
    // VanillaFlowPatches. Same group and order as vanilla StartNewDay, which it replaces.
    [UpdateInGroup(typeof(TimeManagementGroup))]
    [UpdateAfter(typeof(AdvanceTime))]
    public class RrMatchFlow : RestaurantSystem, IModSystem
    {
        private static readonly MethodInfo BecomeDay = typeof(StartNewDay).GetMethod("BecomeDay", BindingFlags.Instance | BindingFlags.NonPublic);

        private EntityQuery _joining;
        private EntityQuery _recalculate;
        private EntityQuery _held;
        private EntityQuery _parcels;
        private EntityQuery _trucks;
        private EntityQuery _popups;
        private EntityQuery _readyView;
        private EntityQuery _requests;
        private EntityQuery _players;
        private bool _transitioned;
        private int _loggedScale = -1;
        private bool _loggedGameOver;
        private bool _heldByPopup;
        private bool _loggedMissing;
        private int _loggedGraceWait = -1;

        protected override void Initialise()
        {
            base.Initialise();
            _popups = GetEntityQuery(typeof(CPopup));
            _readyView = GetEntityQuery(typeof(SStartDayWarnings), typeof(CPlayersReadyToStart));
            _requests = GetEntityQuery(typeof(CRrCrewRequest));
            _players = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPlayer) },
                None = new ComponentType[] { typeof(CJoiningPlayer) },
            });
            _joining = GetEntityQuery(typeof(CJoiningPlayer));
            _recalculate = GetEntityQuery(typeof(CRequireStartDayWarningRecalculation));
            _held = GetEntityQuery(typeof(CHeldAppliance), typeof(CHeldBy));
            _parcels = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CLetter), typeof(CPreventStartDayPost), typeof(CPosition) },
                Any = new ComponentType[] { typeof(CLetterAppliance), typeof(CLetterIngredient) },
            });
            _trucks = GetEntityQuery(typeof(CRrTruck), typeof(CRrReputation));
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match) || !RRFeatures.IsMatch(EntityManager))
            {
                _transitioned = false;
                return;
            }
            // Vanilla appliance moves ask ManageStartDayWarnings to recount (CRequireStartDayWarningRecalculation); without
            // the warnings singleton it never runs, so the requests would pile up.
            if (!_recalculate.IsEmpty)
            {
                EntityManager.DestroyEntity(_recalculate);
            }
            // Every vanilla source of SGameOver is neutralised in a match (VanillaFlowPatches); this only guards against an
            // unknown one: never move on, never start a day, under a game over.
            if (Has<SGameOver>())
            {
                if (!_loggedGameOver)
                {
                    _loggedGameOver = true;
                    Debug.LogWarning($"[RR] SGameOver exists in the match ({GetSingleton<SGameOver>().Reason}); the match flow holds");
                }
                return;
            }
            _loggedGameOver = false;
            if (!Require(out SRrPhase phase))
            {
                phase = new SRrPhase { Phase = RrPhase.Waiting, Day = 1, Remaining = RrConfig.CrewLeftGraceSeconds };
                Set(phase);
                _transitioned = false;
                _loggedMissing = false;
            }
            float dt = Time.DeltaTime;
            if (match.Ended && phase.Phase != RrPhase.Results)
            {
                phase = Results(phase.Day);
            }
            // Safety net: a vanilla popup that captures everyone's input (or the quit/abandon popup a player opened) stops
            // the players, and HandleNewShop delivers no letters while a CPopup exists, so the timers wait for it.
            if (!_popups.IsEmpty && phase.Phase != RrPhase.Service)
            {
                if (!_heldByPopup)
                {
                    _heldByPopup = true;
                    Debug.Log($"[RR] {phase.Phase} timer held while a popup is open ({PopupNames()})");
                }
                Set(phase);
                return;
            }
            if (_heldByPopup)
            {
                _heldByPopup = false;
                Debug.Log($"[RR] {phase.Phase} timer runs again (no popup open)");
            }
            switch (phase.Phase)
            {
                case RrPhase.Waiting:
                    phase.Remaining -= dt;
                    if (Has<SIsNightTime>() && _joining.IsEmpty && RequestedPlayersHere(match, phase.Remaining <= 0f))
                    {
                        phase = Setup(match, GetOrDefault<SDay>().Day + 1);
                    }
                    break;
                case RrPhase.Setup:
                    // The card reveal comes off the top of the setup, not out of it: the timer waits until it ends. It
                    // stays up until every player on a running truck has readied up in vanilla's ready view (RrReadyUp;
                    // RrRevealReady lets the press through the freeze). That ready only dismisses the card: the ready
                    // view is destroyed so RrReadyUp makes a fresh one with nobody ready, and the day isn't started.
                    // cardRevealSeconds > 0 is an optional fallback timeout (default 0: none).
                    bool revealEnded = false;
                    if (phase.Reveal > 0f)
                    {
                        string why = null;
                        if (phase.NeededMask != 0 && (phase.ReadyMask & phase.NeededMask) == phase.NeededMask)
                        {
                            why = "every player ready";
                        }
                        else if (RrConfig.CardRevealSeconds > 0)
                        {
                            phase.Reveal = Mathf.Max(0f, phase.Reveal - dt);
                            if (phase.Reveal <= 0f)
                            {
                                why = $"fallback timeout, {RrConfig.CardRevealSeconds}s";
                            }
                        }
                        if (why != null)
                        {
                            revealEnded = true;
                            phase.Reveal = 0f;
                            phase.ReadyMask = 0;
                            EntityManager.DestroyEntity(_readyView);
                            Debug.Log($"[RR] Card reveal over for day {phase.Day} ({why}): ready state cleared, the setup timer starts");
                        }
                    }
                    else
                    {
                        phase.Remaining -= dt;
                    }
                    if (Has<StartNewDay.STriggerStartDay>())
                    {
                        Clear<StartNewDay.STriggerStartDay>();
                        phase = Countdown(phase, "start-day trigger (test/dev)");
                    }
                    else if (phase.Reveal <= 0f && !revealEnded && phase.NeededMask != 0 && (phase.ReadyMask & phase.NeededMask) == phase.NeededMask)
                    {
                        phase = Countdown(phase, $"every player ready, {Mathf.Max(0f, phase.Remaining):0}s of setup left");
                    }
                    else if (phase.Remaining <= 0f)
                    {
                        phase = Countdown(phase, "setup timer ran out");
                    }
                    break;
                case RrPhase.Countdown:
                    phase.Remaining -= dt;
                    if (phase.Remaining <= 0f)
                    {
                        phase = StartDay(ref match, phase);
                    }
                    break;
                case RrPhase.Service:
                    if (Has<SIsNightTime>())
                    {
                        if (!WaitingForGrace(match))
                        {
                            phase = DayOver(ref match, phase);
                        }
                    }
                    else if (match.SuddenDeath)
                    {
                        SuddenDeathTick(ref match, dt);
                    }
                    break;
                case RrPhase.Banner:
                    phase.Remaining -= dt;
                    if (phase.Remaining <= 0f)
                    {
                        phase = Setup(match, phase.Day + 1);
                    }
                    break;
                case RrPhase.Results:
                    phase.Remaining -= dt;
                    StopClock();
                    if (phase.Remaining <= 0f && !_transitioned)
                    {
                        _transitioned = true;
                        Debug.Log("[RR] Match over: everyone goes back to HQ");
                        StartSceneTransition(SceneType.Franchise);
                    }
                    break;
            }
            Set(phase);
        }

        // A lobby launch waits on night 0 until every player named in the setup (CRrCrewRequest) is in the game, at most
        // the crew-left grace period (timedOut); their trucks' grace period started with the match.
        private bool RequestedPlayersHere(SRrMatch match, bool timedOut)
        {
            if (!match.FromLobby || _requests.IsEmpty)
            {
                return true;
            }
            var present = new HashSet<int>();
            using (NativeArray<CPlayer> players = _players.ToComponentDataArray<CPlayer>(Allocator.Temp))
            {
                foreach (CPlayer p in players)
                {
                    present.Add(p.ID);
                }
            }
            var missing = new List<int>();
            using (NativeArray<CRrCrewRequest> requests = _requests.ToComponentDataArray<CRrCrewRequest>(Allocator.Temp))
            {
                foreach (CRrCrewRequest r in requests)
                {
                    if (!present.Contains(r.PlayerId))
                    {
                        missing.Add(r.PlayerId);
                    }
                }
            }
            if (missing.Count == 0)
            {
                return true;
            }
            if (timedOut)
            {
                Debug.Log($"[RR] Requested players {string.Join(",", missing)} not here after {RrConfig.CrewLeftGraceSeconds}s; setup starts without them");
                return true;
            }
            if (!_loggedMissing)
            {
                _loggedMissing = true;
                Debug.Log($"[RR] Waiting for requested players {string.Join(",", missing)} (at most {RrConfig.CrewLeftGraceSeconds}s)");
            }
            return false;
        }

        // The final day's result waits while a truck still in has no crew: it can't win, and its grace period decides
        // whether it is in or out (ApplyReputationEvents).
        private bool WaitingForGrace(SRrMatch match)
        {
            if (match.SuddenDeath || GetOrDefault<SDay>().Day < match.FinalDay)
            {
                return false;
            }
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = RrTrucks.Find(EntityManager, i);
                if (truck != Entity.Null && RrTrucks.IsContestant(EntityManager, truck) && !RrTrucks.IsEliminated(EntityManager, truck)
                    && !RrTrucks.IsCrewed(EntityManager, truck))
                {
                    if (_loggedGraceWait != i)
                    {
                        _loggedGraceWait = i;
                        Debug.Log($"[RR] Final day result waits for truck {i}'s grace period (it has no crew)");
                    }
                    return true;
                }
            }
            _loggedGraceWait = -1;
            return false;
        }

        private string PopupNames()
        {
            var names = new List<string>();
            using NativeArray<Entity> popups = _popups.ToEntityArray(Allocator.Temp);
            foreach (Entity p in popups)
            {
                names.Add(Has<ManagePopups.CManagedPopup>(p) ? GetComponent<ManagePopups.CManagedPopup>(p).PopupType.ToString()
                    : Has<CRequiresView>(p) ? GetComponent<CRequiresView>(p).Type.ToString() : p.ToString());
            }
            return string.Join(", ", names);
        }

        private SRrPhase Setup(SRrMatch match, int day)
        {
            Debug.Log($"[RR] Phase: setup for day {day} ({match.SetupSeconds}s){(match.SuddenDeathNext ? ", sudden death next" : "")}");
            // v0.2.1-D: the day's card is drawn (or the Sudden Death card added) as its setup starts.
            Cards.RrCardDraws.OnSetup(EntityManager, match, day);
            // v0.2.1 playtest: a card drawn for this day is revealed first (players frozen), then the setup timer runs.
            List<Cards.CRrCard> cards = Cards.RrCardDraws.InPlay(EntityManager);
            // Reveal > 0 while the card is up: the fallback timeout's seconds left, or 1 (not counted down) with none.
            float reveal = cards.Count > 0 && cards[cards.Count - 1].Day == day ? Mathf.Max(1f, RrConfig.CardRevealSeconds) : 0f;
            return new SRrPhase { Phase = RrPhase.Setup, Remaining = match.SetupSeconds, Day = day, Reveal = reveal };
        }

        private static SRrPhase Results(int day)
        {
            Debug.Log($"[RR] Phase: results ({RrConfig.ResultsSeconds}s), then back to HQ");
            return new SRrPhase { Phase = RrPhase.Results, Remaining = RrConfig.ResultsSeconds, Day = day };
        }

        private SRrPhase Countdown(SRrPhase phase, string why)
        {
            Debug.Log($"[RR] Countdown for day {phase.Day}: {why}");
            phase.Phase = RrPhase.Countdown;
            phase.Remaining = RrConfig.CountdownSeconds;
            return phase;
        }

        private SRrPhase StartDay(ref SRrMatch match, SRrPhase phase)
        {
            PutDownCarriedAppliances();
            OpenParcels();
            using (NativeArray<Entity> trucks = _trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity t in trucks)
                {
                    CRrReputation rep = EntityManager.GetComponentData<CRrReputation>(t);
                    rep.DayStart = rep.Value;
                    EntityManager.SetComponentData(t, rep);
                }
            }
            if (ModPreload.IsModded && !Has<SModdedRun>())
            {
                Set<SModdedRun>();
            }
            StartNewDay vanilla = World.GetExistingSystem<StartNewDay>();
            if (vanilla == null || BecomeDay == null)
            {
                Debug.LogWarning($"[RR] Can't start the day: vanilla StartNewDay {(vanilla != null ? "found" : "missing")}, BecomeDay {(BecomeDay != null ? "found" : "missing")}");
                return phase;
            }
            BecomeDay.Invoke(vanilla, null);
            if (!match.RosterClosed)
            {
                match.RosterClosed = true;
                Debug.Log("[RR] Roster closed: players joining from now on spectate");
            }
            if (match.SuddenDeathNext)
            {
                // The night after the final-day tie was an ordinary night; sudden death starts with this day.
                match.SuddenDeathNext = false;
                match.SuddenDeath = true;
            }
            if (match.SuddenDeath)
            {
                match.SuddenDeathElapsed = 0f;
                Set(new SRrPatienceScale { Multiplier = 1f });
                _loggedScale = -1;
                StopClock();
            }
            Set(match);
            int day = GetOrDefault<SDay>().Day;
            Debug.Log($"[RR] Day {day} starts{(match.SuddenDeath ? ": sudden death, the clock is stopped" : "")}");
            return new SRrPhase { Phase = RrPhase.Service, Day = day };
        }

        // Vanilla StartNewDay refuses to start the day while an appliance is carried; RR puts it down in the carrier's
        // truck instead (HeldAppliances.PutDown).
        private void PutDownCarriedAppliances()
        {
            if (_held.IsEmpty)
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            using NativeArray<Entity> held = _held.ToEntityArray(Allocator.Temp);
            foreach (Entity appliance in held)
            {
                Entity player = EntityManager.GetComponentData<CHeldBy>(appliance).Holder;
                if (!EntityManager.Exists(player) || !EntityManager.HasComponent<CPlayer>(player))
                {
                    continue;
                }
                int truck = Require(player, out CRrCrew crew) ? crew.Truck : -1;
                HeldAppliances.PutDown(EntityManager, TileManager, appliance, player, lot?.Truck(truck));
            }
        }

        // Vanilla StartNewDay refuses to start the day while a parcel is unopened (CPreventStartDayPost); RR opens them
        // where they stand, exactly as RM OpenApplianceParcel.Perform and OpenIngredientParcel.Perform do. Blueprint
        // letters (no CPreventStartDayPost) are left alone.
        private void OpenParcels()
        {
            if (_parcels.IsEmpty)
            {
                return;
            }
            bool weak = GetOrDefault<SGlobalStatusList>().Has(RestaurantStatus.HeatWeakStartingAppliances);
            int opened = 0;
            using NativeArray<Entity> parcels = _parcels.ToEntityArray(Allocator.Temp);
            foreach (Entity parcel in parcels)
            {
                CPosition pos = EntityManager.GetComponentData<CPosition>(parcel);
                Entity created = EntityManager.CreateEntity();
                if (Require(parcel, out CLetterAppliance appliance))
                {
                    EntityManager.AddComponentData(created, new CCreateAppliance { ID = appliance.ApplianceID });
                    EntityManager.AddComponentData(created, new CPosition(pos));
                    if (Require(parcel, out CModifiers modifiers))
                    {
                        EntityManager.AddComponentData(created, modifiers);
                    }
                    if (Require(parcel, out CPlant plant))
                    {
                        EntityManager.AddComponentData(created, plant);
                    }
                }
                else
                {
                    CLetterIngredient ingredient = EntityManager.GetComponentData<CLetterIngredient>(parcel);
                    int provider = GameData.Main.ReferableObjects.DefaultProvider.ID;
                    if (GameData.Main.TryGet(ingredient.IngredientID, out Item item, warn_if_fail: true))
                    {
                        Appliance dedicated = item.DedicatedProvider;
                        if (weak && dedicated != null && dedicated.WeakVariant != null)
                        {
                            dedicated = dedicated.WeakVariant;
                        }
                        provider = dedicated == null ? provider : dedicated.ID;
                    }
                    EntityManager.AddComponentData(created, new CCreateAppliance { ID = provider });
                    EntityManager.AddComponentData(created, CItemProvider.InfiniteItemProvider(ingredient.IngredientID));
                    EntityManager.AddComponentData(created, new CPosition(pos));
                }
                EntityManager.DestroyEntity(parcel);
                opened++;
            }
            Debug.Log($"[RR] Opened {opened} parcels left unopened at the start of the day");
        }

        // The day just served is over (vanilla AdvanceTime.BecomeNight). After the final day: the result or sudden death.
        private SRrPhase DayOver(ref SRrMatch match, SRrPhase phase)
        {
            int day = GetOrDefault<SDay>().Day;
            // v0.2.1-D Catering Job: the day's pay, before the banner shows the day's takings.
            Cards.RrCardDraws.OnDayOver(EntityManager, match, day);
            Debug.Log($"[RR] Day {day} over: {DayResults(day)}");
            if (!match.SuddenDeath && !match.SuddenDeathNext && day >= match.FinalDay)
            {
                FinalDayOver(ref match, day);
                if (match.Ended)
                {
                    return Results(day);
                }
            }
            return new SRrPhase { Phase = RrPhase.Banner, Remaining = RrConfig.DayBannerSeconds, Day = day };
        }

        // Roadmap "Final day": if more than one truck is still in, the highest reputation wins; on a tie for the highest,
        // only the tied trucks go on to sudden death and the others are eliminated.
        private void FinalDayOver(ref SRrMatch match, int day)
        {
            var left = new List<(int Index, Entity Truck, int Rep)>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = RrTrucks.Find(EntityManager, i);
                if (truck != Entity.Null && RrTrucks.IsContestant(EntityManager, truck) && !RrTrucks.IsEliminated(EntityManager, truck))
                {
                    left.Add((i, truck, EntityManager.GetComponentData<CRrReputation>(truck).Value));
                }
            }
            if (left.Count == 0)
            {
                RrMatchEnd.End(EntityManager, -1, $"final day {day} over with no truck left");
            }
            else
            {
                int best = int.MinValue;
                foreach ((int _, Entity _, int rep) in left)
                {
                    best = Mathf.Max(best, rep);
                }
                List<(int Index, Entity Truck, int Rep)> top = left.FindAll(t => t.Rep == best);
                if (top.Count == 1)
                {
                    RrMatchEnd.End(EntityManager, top[0].Index, $"final day {day} over, highest reputation {best}");
                }
                else
                {
                    foreach ((int index, Entity truck, int rep) in left)
                    {
                        if (rep != best)
                        {
                            RrTrucks.Eliminate(EntityManager, truck, RrElimination.FinalDay);
                        }
                    }
                    match = GetSingleton<SRrMatch>();
                    match.SuddenDeathNext = true;
                    Set(match);
                    Debug.Log($"[RR] Final day {day} over: reputation tie at {best} between trucks {string.Join(",", top.ConvertAll(t => t.Index))}: sudden death after the night");
                }
            }
            match = GetSingleton<SRrMatch>();
        }

        private string DayResults(int day)
        {
            var parts = new List<string>();
            using NativeArray<Entity> trucks = _trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity t in trucks)
            {
                CRrReputation rep = EntityManager.GetComponentData<CRrReputation>(t);
                CRrLine line = Require(t, out CRrLine l) ? l : default;
                bool today = line.CountedDay == day;
                parts.Add($"truck {EntityManager.GetComponentData<CRrTruck>(t).Index} served {(today ? line.ServedToday : 0)} lost {(today ? line.LostToday : 0)}"
                    + $" reputation {rep.Value} ({rep.Value - rep.DayStart:+0;-0;0}){(Has<CRrEliminated>(t) ? " out" : "")}");
            }
            return string.Join("; ", parts);
        }

        private void SuddenDeathTick(ref SRrMatch match, float dt)
        {
            StopClock();
            match.SuddenDeathElapsed += dt;
            Set(match);
            float scale = ReputationRules.SuddenDeathPatienceScale(match.SuddenDeathElapsed);
            Set(new SRrPatienceScale { Multiplier = scale });
            int percent = Mathf.RoundToInt(scale * 100f);
            if (percent != _loggedScale)
            {
                _loggedScale = percent;
                Debug.Log($"[RR] Sudden death: patience x{scale:0.00} after {match.SuddenDeathElapsed:0}s");
            }
        }

        private void StopClock()
        {
            if (Require(out STime time) && !time.ForcePause)
            {
                time.ForcePause = true;
                Set(time);
            }
        }
    }

    // v0.2 (playtest 1: "replace the ready up square with players pressing a button to start the day, same as they would
    // in a regular restaurant"): vanilla's own ready flow. During setup the host keeps one entity like vanilla
    // CreateStartDayWarning's (skipped in a match): SStartDayWarnings, CPlayersReadyToStart, CCaptureInput for all users
    // with passthrough (players keep moving), and the StartDayMessage screen view at the top of the screen. Each player
    // presses the ready button (Interact3) for their checkmark; once everyone has, vanilla's view fills its meter and
    // reports IsComplete, which StartDayWarningView.UpdateView writes to CPlayersReadyToStart.Ready. That makes every
    // running truck ready (SRrPhase.ReadyMask = NeededMask) and RrMatchFlow starts the countdown, as it did for the ready
    // pads. Vanilla ManageStartDayWarnings is skipped in a match (VanillaFlowPatches), so the only warning is
    // PlayersNotReady (no table, post or popup warnings, which mean nothing here). Only players on running trucks are
    // asked: PruneReadyInputs drops spectators (eliminated crews, late joiners) from the view's players. The entity is
    // removed when setup ends, so each setup starts with nobody ready. During the card reveal the same view dismisses the
    // card: RrMatchFlow destroys the entity when everyone is ready, and the next one made here starts with nobody ready.
    public class RrReadyUp : GameSystemBase, IModSystem
    {
        private EntityQuery _ready;
        private bool _loggedReady;

        protected override void Initialise()
        {
            base.Initialise();
            _ready = GetEntityQuery(typeof(SStartDayWarnings), typeof(CPlayersReadyToStart));
        }

        protected override void OnUpdate()
        {
            bool inMatch = Has<SKitchenMarker>() && RRFeatures.IsMatch(EntityManager) && Require(out SRrMatch match) && !match.Ended;
            if (!inMatch || !Require(out SRrPhase phase) || phase.Phase != RrPhase.Setup)
            {
                if (!_ready.IsEmpty && RRFeatures.IsMatch(EntityManager))
                {
                    EntityManager.DestroyEntity(_ready);
                }
                _loggedReady = false;
                return;
            }
            if (_ready.IsEmpty)
            {
                Create();
                Debug.Log($"[RR] Ready-up shown for day {phase.Day}: every player on a running truck presses ready");
            }
            Entity e = _ready.GetSingletonEntity();
            bool ready = EntityManager.GetComponentData<CPlayersReadyToStart>(e).Ready;
            SStartDayWarnings warnings = EntityManager.GetComponentData<SStartDayWarnings>(e);
            warnings.PlayersNotReady = WarningLevel.Error.If(!ready);
            EntityManager.SetComponentData(e, warnings);
            int needed = 0;
            for (int t = 0; t < RrLot.MaxTrucks; t++)
            {
                Entity truck = RrTrucks.Find(EntityManager, t);
                if (truck != Entity.Null && RrTrucks.IsRunning(EntityManager, truck))
                {
                    needed |= 1 << t;
                }
            }
            phase.NeededMask = needed;
            phase.ReadyMask = ready ? needed : 0;
            Set(phase);
            if (ready != _loggedReady)
            {
                _loggedReady = ready;
                string when = phase.Reveal > 0f ? " during the card reveal" : "";
                Debug.Log($"[RR] Ready-up{when} {(ready ? "complete: every player is ready" : "no longer complete")}");
            }
        }

        private void Create()
        {
            Entity entity = EntityManager.CreateEntity(typeof(CRequiresView), typeof(CPosition), typeof(SStartDayWarnings), typeof(CCaptureInput),
                typeof(CCapturePassthrough), typeof(CPlayersReadyToStart));
            EntityManager.SetComponentData(entity, new CCaptureInput { AllUsers = true });
            EntityManager.SetComponentData(entity, new CRequiresView { Type = ViewType.StartDayMessage, ViewMode = ViewMode.Screen });
            EntityManager.SetComponentData(entity, new CPosition(new Vector3(0.5f, 0.95f, 0f)));
            EntityManager.SetComponentData(entity, new SStartDayWarnings { PlayersNotReady = WarningLevel.Error });
        }
    }

    // Spectators (CRrSpectator: eliminated crews, late joiners) and players with no truck aren't asked to ready up: they are
    // taken out of the ready view's captured players each frame, after vanilla SetupUserInputCaptures rebuilt the list
    // (at the end of the previous frame) and before StartDayWarningView.UpdateView reads it.
    [UpdateInGroup(typeof(ViewSystemsGroup))]
    [UpdateBefore(typeof(StartDayWarningView.UpdateView))]
    public class PruneReadyInputs : GenericSystemBase, IModSystem
    {
        private EntityQuery _ready;

        protected override void Initialise()
        {
            base.Initialise();
            _ready = GetEntityQuery(typeof(CPlayersReadyToStart), typeof(CCapturedUserInput));
        }

        protected override void OnUpdate()
        {
            if (_ready.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> entities = _ready.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                DynamicBuffer<CCapturedUserInput> users = EntityManager.GetBuffer<CCapturedUserInput>(e);
                for (int i = users.Length - 1; i >= 0; i--)
                {
                    Entity user = users[i].User;
                    if (!EntityManager.Exists(user) || Has<CRrSpectator>(user) || !Has<CRrCrew>(user))
                    {
                        users.RemoveAt(i);
                    }
                }
            }
        }
    }
}
