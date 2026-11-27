using System.Collections.Generic;
using System.Reflection;
using FoodTruckFrenzy.Lot;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Match
{
    // Questions other code (and milestones G and H) ask about the match's phase. Host only.
    public static class FtfPhases
    {
        private static World _world;
        private static EntityQuery _phase;

        public static bool TryGet(EntityManager em, out SFtfPhase phase)
        {
            if (_world != em.World)
            {
                _world = em.World;
                _phase = em.CreateEntityQuery(ComponentType.ReadOnly<SFtfPhase>());
            }
            phase = default;
            if (_phase.CalculateEntityCount() != 1)
            {
                return false;
            }
            phase = _phase.GetSingleton<SFtfPhase>();
            return true;
        }

        // The match is in a setup phase: night 0 before everyone has joined, or a running setup timer (roadmap "a team can
        // rename the truck during any setup phase"). False outside a match.
        public static bool InSetup(EntityManager em) =>
            TryGet(em, out SFtfPhase phase) && (phase.Phase == FtfPhase.Waiting || phase.Phase == FtfPhase.Setup);

        public sealed class FlowReport
        {
            public string phase;
            public float remaining;
            public int day;
            public int readyMask;
            public int neededMask;
            public int finalDay;
            public int setupSeconds;
            public bool rosterClosed;
            public bool suddenDeath;
            public bool ended;
            public int winner;
            public float patienceScale;
            public bool clockStopped;
        }

        // Test hook (the harness's "call FoodTruckFrenzy.Match.FtfPhases.Report"): the host's match flow state, or null
        // outside a match.
        public static FlowReport Report()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (!FtfMatchRecord.TryGet(em, out SFtfMatch match) || !TryGet(em, out SFtfPhase phase))
            {
                return null;
            }
            using EntityQuery time = em.CreateEntityQuery(ComponentType.ReadOnly<STime>());
            return new FlowReport
            {
                phase = phase.Phase.ToString(),
                remaining = phase.Remaining,
                day = phase.Day,
                readyMask = phase.ReadyMask,
                neededMask = phase.NeededMask,
                finalDay = match.FinalDay,
                setupSeconds = match.SetupSeconds,
                rosterClosed = match.RosterClosed,
                suddenDeath = match.SuddenDeath,
                ended = match.Ended,
                winner = match.Winner,
                patienceScale = Lines.FtfPatience.Scale(em),
                clockStopped = time.CalculateEntityCount() == 1 && time.GetSingleton<STime>().ForcePause,
            };
        }
    }

    // The match's day (roadmap "How a match runs", "How a match ends"), host only. Each day: timed setup -> 3-second
    // countdown -> service; each night: a short results banner, then the setup timer again for everyone at once.
    //  - Waiting (night 0) -> Setup for day 1 once no player is still joining.
    //  - Setup: SFtfMatch.SetupSeconds of game time (it stops while the game is paused). Countdown when every running
    //    contestant truck's crew stands on its ready pad (UpdateReadyPads, SFtfPhase.ReadyMask), when the timer runs out, or
    //    on vanilla StartNewDay.STriggerStartDay (only the test harness's start_day sets it in a match: vanilla's one
    //    producer, StartPracticePopup, can't open).
    //  - Countdown: FtfConfig.CountdownSeconds; not cancelled by stepping off a pad. At 0 the day starts: carried
    //    appliances are put down in their truck and unopened parcels opened (vanilla StartNewDay refuses both), each
    //    truck's reputation is noted for the banner, then vanilla's own StartNewDay.BecomeDay runs (SDay + 1, day flags,
    //    table update). Day 1's service closes the roster. A sudden-death day stops the clock (STime.ForcePause), so
    //    closing never comes and customers keep arriving.
    //  - Service: vanilla AdvanceTime runs the day and ends it once closing has passed and no customer is left.
    //    In sudden death, SFtfPatienceScale shrinks by a step every SuddenDeathStepSeconds.
    //  - Night (SIsNightTime while in Service): after the final day, the highest reputation wins; a tie at the top starts
    //    sudden death between the tied trucks (the others are eliminated). Otherwise the banner (DayBannerSeconds).
    //  - Results (whenever SFtfMatch.Ended): the clock stops, ResultsSeconds, then back to HQ with
    //    StartSceneTransition(Franchise), what vanilla QuitToLobbyPopup does. Nothing is saved (VanillaFlowPatches).
    // Vanilla's own start of day, warnings, practice mode, restart and end-of-day summary are switched off in
    // VanillaFlowPatches. Same group and order as vanilla StartNewDay, which it replaces.
    [UpdateInGroup(typeof(TimeManagementGroup))]
    [UpdateAfter(typeof(AdvanceTime))]
    public class FtfMatchFlow : RestaurantSystem, IModSystem
    {
        private static readonly MethodInfo BecomeDay = typeof(StartNewDay).GetMethod("BecomeDay", BindingFlags.Instance | BindingFlags.NonPublic);

        private EntityQuery _joining;
        private EntityQuery _recalculate;
        private EntityQuery _held;
        private EntityQuery _parcels;
        private EntityQuery _trucks;
        private EntityQuery _popups;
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
            _requests = GetEntityQuery(typeof(CFtfCrewRequest));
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
            _trucks = GetEntityQuery(typeof(CFtfTruck), typeof(CFtfReputation));
        }

        protected override void OnUpdate()
        {
            if (!Require(out SFtfMatch match) || !FTFFeatures.IsMatch(EntityManager))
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
                    Debug.LogWarning($"[FTF] SGameOver exists in the match ({GetSingleton<SGameOver>().Reason}); the match flow holds");
                }
                return;
            }
            _loggedGameOver = false;
            if (!Require(out SFtfPhase phase))
            {
                phase = new SFtfPhase { Phase = FtfPhase.Waiting, Day = 1, Remaining = FtfConfig.CrewLeftGraceSeconds };
                Set(phase);
                _transitioned = false;
                _loggedMissing = false;
            }
            float dt = Time.DeltaTime;
            if (match.Ended && phase.Phase != FtfPhase.Results)
            {
                phase = Results(phase.Day);
            }
            // Safety net: a vanilla popup that captures everyone's input (or the quit/abandon popup a player opened) stops
            // the players, and HandleNewShop delivers no letters while a CPopup exists, so the timers wait for it.
            if (!_popups.IsEmpty && phase.Phase != FtfPhase.Service)
            {
                if (!_heldByPopup)
                {
                    _heldByPopup = true;
                    Debug.Log($"[FTF] {phase.Phase} timer held while a popup is open ({PopupNames()})");
                }
                Set(phase);
                return;
            }
            if (_heldByPopup)
            {
                _heldByPopup = false;
                Debug.Log($"[FTF] {phase.Phase} timer runs again (no popup open)");
            }
            switch (phase.Phase)
            {
                case FtfPhase.Waiting:
                    phase.Remaining -= dt;
                    if (Has<SIsNightTime>() && _joining.IsEmpty && RequestedPlayersHere(match, phase.Remaining <= 0f))
                    {
                        phase = Setup(match, GetOrDefault<SDay>().Day + 1);
                    }
                    break;
                case FtfPhase.Setup:
                    phase.Remaining -= dt;
                    if (Has<StartNewDay.STriggerStartDay>())
                    {
                        Clear<StartNewDay.STriggerStartDay>();
                        phase = Countdown(phase, "start-day trigger (test/dev)");
                    }
                    else if (phase.NeededMask != 0 && (phase.ReadyMask & phase.NeededMask) == phase.NeededMask)
                    {
                        phase = Countdown(phase, $"all running trucks ready, {Mathf.Max(0f, phase.Remaining):0}s of setup left");
                    }
                    else if (phase.Remaining <= 0f)
                    {
                        phase = Countdown(phase, "setup timer ran out");
                    }
                    break;
                case FtfPhase.Countdown:
                    phase.Remaining -= dt;
                    if (phase.Remaining <= 0f)
                    {
                        phase = StartDay(ref match, phase);
                    }
                    break;
                case FtfPhase.Service:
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
                case FtfPhase.Banner:
                    phase.Remaining -= dt;
                    if (phase.Remaining <= 0f)
                    {
                        phase = Setup(match, phase.Day + 1);
                    }
                    break;
                case FtfPhase.Results:
                    phase.Remaining -= dt;
                    StopClock();
                    if (phase.Remaining <= 0f && !_transitioned)
                    {
                        _transitioned = true;
                        Debug.Log("[FTF] Match over: everyone goes back to HQ");
                        StartSceneTransition(SceneType.Franchise);
                    }
                    break;
            }
            Set(phase);
        }

        // A lobby launch waits on night 0 until every player named in the setup (CFtfCrewRequest) is in the game, at most
        // the crew-left grace period (timedOut); their trucks' grace period started with the match.
        private bool RequestedPlayersHere(SFtfMatch match, bool timedOut)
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
            using (NativeArray<CFtfCrewRequest> requests = _requests.ToComponentDataArray<CFtfCrewRequest>(Allocator.Temp))
            {
                foreach (CFtfCrewRequest r in requests)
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
                Debug.Log($"[FTF] Requested players {string.Join(",", missing)} not here after {FtfConfig.CrewLeftGraceSeconds}s; setup starts without them");
                return true;
            }
            if (!_loggedMissing)
            {
                _loggedMissing = true;
                Debug.Log($"[FTF] Waiting for requested players {string.Join(",", missing)} (at most {FtfConfig.CrewLeftGraceSeconds}s)");
            }
            return false;
        }

        // The final day's result waits while a truck still in has no crew: it can't win, and its grace period decides
        // whether it is in or out (ApplyReputationEvents).
        private bool WaitingForGrace(SFtfMatch match)
        {
            if (match.SuddenDeath || GetOrDefault<SDay>().Day < match.FinalDay)
            {
                return false;
            }
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = FtfTrucks.Find(EntityManager, i);
                if (truck != Entity.Null && FtfTrucks.IsContestant(EntityManager, truck) && !FtfTrucks.IsEliminated(EntityManager, truck)
                    && !FtfTrucks.IsCrewed(EntityManager, truck))
                {
                    if (_loggedGraceWait != i)
                    {
                        _loggedGraceWait = i;
                        Debug.Log($"[FTF] Final day result waits for truck {i}'s grace period (it has no crew)");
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

        private SFtfPhase Setup(SFtfMatch match, int day)
        {
            Debug.Log($"[FTF] Phase: setup for day {day} ({match.SetupSeconds}s){(match.SuddenDeath ? ", sudden death next" : "")}");
            return new SFtfPhase { Phase = FtfPhase.Setup, Remaining = match.SetupSeconds, Day = day };
        }

        private static SFtfPhase Results(int day)
        {
            Debug.Log($"[FTF] Phase: results ({FtfConfig.ResultsSeconds}s), then back to HQ");
            return new SFtfPhase { Phase = FtfPhase.Results, Remaining = FtfConfig.ResultsSeconds, Day = day };
        }

        private SFtfPhase Countdown(SFtfPhase phase, string why)
        {
            Debug.Log($"[FTF] Countdown for day {phase.Day}: {why}");
            phase.Phase = FtfPhase.Countdown;
            phase.Remaining = FtfConfig.CountdownSeconds;
            return phase;
        }

        private SFtfPhase StartDay(ref SFtfMatch match, SFtfPhase phase)
        {
            PutDownCarriedAppliances();
            OpenParcels();
            using (NativeArray<Entity> trucks = _trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity t in trucks)
                {
                    CFtfReputation rep = EntityManager.GetComponentData<CFtfReputation>(t);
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
                Debug.LogWarning($"[FTF] Can't start the day: vanilla StartNewDay {(vanilla != null ? "found" : "missing")}, BecomeDay {(BecomeDay != null ? "found" : "missing")}");
                return phase;
            }
            BecomeDay.Invoke(vanilla, null);
            if (!match.RosterClosed)
            {
                match.RosterClosed = true;
                Debug.Log("[FTF] Roster closed: players joining from now on spectate");
            }
            if (match.SuddenDeath)
            {
                match.SuddenDeathElapsed = 0f;
                Set(new SFtfPatienceScale { Multiplier = 1f });
                _loggedScale = -1;
                StopClock();
            }
            Set(match);
            int day = GetOrDefault<SDay>().Day;
            Debug.Log($"[FTF] Day {day} starts{(match.SuddenDeath ? ": sudden death, the clock is stopped" : "")}");
            return new SFtfPhase { Phase = FtfPhase.Service, Day = day };
        }

        // Vanilla StartNewDay refuses to start the day while an appliance is carried; FTF puts it down in the carrier's
        // truck instead (HeldAppliances.PutDown).
        private void PutDownCarriedAppliances()
        {
            if (_held.IsEmpty)
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            using NativeArray<Entity> held = _held.ToEntityArray(Allocator.Temp);
            foreach (Entity appliance in held)
            {
                Entity player = EntityManager.GetComponentData<CHeldBy>(appliance).Holder;
                if (!EntityManager.Exists(player) || !EntityManager.HasComponent<CPlayer>(player))
                {
                    continue;
                }
                int truck = Require(player, out CFtfCrew crew) ? crew.Truck : -1;
                HeldAppliances.PutDown(EntityManager, TileManager, appliance, player, lot?.Truck(truck));
            }
        }

        // Vanilla StartNewDay refuses to start the day while a parcel is unopened (CPreventStartDayPost); FTF opens them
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
            Debug.Log($"[FTF] Opened {opened} parcels left unopened at the start of the day");
        }

        // The day just served is over (vanilla AdvanceTime.BecomeNight). After the final day: the result or sudden death.
        private SFtfPhase DayOver(ref SFtfMatch match, SFtfPhase phase)
        {
            int day = GetOrDefault<SDay>().Day;
            Debug.Log($"[FTF] Day {day} over: {DayResults(day)}");
            if (!match.SuddenDeath && day >= match.FinalDay)
            {
                FinalDayOver(ref match, day);
                if (match.Ended)
                {
                    return Results(day);
                }
            }
            return new SFtfPhase { Phase = FtfPhase.Banner, Remaining = FtfConfig.DayBannerSeconds, Day = day };
        }

        // Roadmap "Final day": if more than one truck is still in, the highest reputation wins; on a tie for the highest,
        // only the tied trucks go on to sudden death and the others are eliminated.
        private void FinalDayOver(ref SFtfMatch match, int day)
        {
            var left = new List<(int Index, Entity Truck, int Rep)>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                Entity truck = FtfTrucks.Find(EntityManager, i);
                if (truck != Entity.Null && FtfTrucks.IsContestant(EntityManager, truck) && !FtfTrucks.IsEliminated(EntityManager, truck))
                {
                    left.Add((i, truck, EntityManager.GetComponentData<CFtfReputation>(truck).Value));
                }
            }
            if (left.Count == 0)
            {
                FtfMatchEnd.End(EntityManager, -1, $"final day {day} over with no truck left");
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
                    FtfMatchEnd.End(EntityManager, top[0].Index, $"final day {day} over, highest reputation {best}");
                }
                else
                {
                    foreach ((int index, Entity truck, int rep) in left)
                    {
                        if (rep != best)
                        {
                            FtfTrucks.Eliminate(EntityManager, truck, FtfElimination.FinalDay);
                        }
                    }
                    match = GetSingleton<SFtfMatch>();
                    match.SuddenDeath = true;
                    Set(match);
                    Debug.Log($"[FTF] Final day {day} over: reputation tie at {best} between trucks {string.Join(",", top.ConvertAll(t => t.Index))}: sudden death");
                }
            }
            match = GetSingleton<SFtfMatch>();
        }

        private string DayResults(int day)
        {
            var parts = new List<string>();
            using NativeArray<Entity> trucks = _trucks.ToEntityArray(Allocator.Temp);
            foreach (Entity t in trucks)
            {
                CFtfReputation rep = EntityManager.GetComponentData<CFtfReputation>(t);
                CFtfLine line = Require(t, out CFtfLine l) ? l : default;
                bool today = line.CountedDay == day;
                parts.Add($"truck {EntityManager.GetComponentData<CFtfTruck>(t).Index} served {(today ? line.ServedToday : 0)} lost {(today ? line.LostToday : 0)}"
                    + $" reputation {rep.Value} ({rep.Value - rep.DayStart:+0;-0;0}){(Has<CFtfEliminated>(t) ? " out" : "")}");
            }
            return string.Join("; ", parts);
        }

        private void SuddenDeathTick(ref SFtfMatch match, float dt)
        {
            StopClock();
            match.SuddenDeathElapsed += dt;
            Set(match);
            float scale = ReputationRules.SuddenDeathPatienceScale(match.SuddenDeathElapsed);
            Set(new SFtfPatienceScale { Multiplier = scale });
            int percent = Mathf.RoundToInt(scale * 100f);
            if (percent != _loggedScale)
            {
                _loggedScale = percent;
                Debug.Log($"[FTF] Sudden death: patience x{scale:0.00} after {match.SuddenDeathElapsed:0}s");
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

    // The 2-tile ready pad on each truck's apron (roadmap "Ready"): a team is ready while its whole live crew (crew
    // members who don't spectate) stands on it; stepping off un-readies. One entity per truck with vanilla CGroupSelector
    // and a GroupSelector view, so every client draws vanilla's border and fill (KC GroupSelectorView). There is no
    // CSelectorEnabled, so vanilla UpdateSelectorProgress never activates it; it only decays Progress, and this system,
    // after it, overwrites Progress with the share of the crew on the pad. Writes SFtfPhase.ReadyMask (crew complete on
    // the pad) and NeededMask (running contestants) for FtfMatchFlow, and logs readiness changes during setup.
    [UpdateAfter(typeof(UpdateSelectorProgress))]
    public class UpdateReadyPads : GameSystemBase, IModSystem
    {
        private EntityQuery _pads;
        private EntityQuery _players;
        private int _loggedMask = -1;
        private readonly int[] _crew = new int[FtfLot.MaxTrucks];
        private readonly int[] _onPad = new int[FtfLot.MaxTrucks];

        protected override void Initialise()
        {
            base.Initialise();
            _pads = GetEntityQuery(typeof(CFtfReadyPad), typeof(CGroupSelector));
            _players = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPlayer), typeof(CFtfCrew), typeof(CPosition) },
                None = new ComponentType[] { typeof(CFtfSpectator) },
            });
        }

        protected override void OnUpdate()
        {
            if (!Has<SKitchenMarker>() || !Require(out SFtfMatch match) || !Require(out SFtfPhase phase))
            {
                _loggedMask = -1;
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            if (_pads.IsEmpty)
            {
                CreatePads(lot);
            }
            int[] crew = _crew;
            int[] onPad = _onPad;
            System.Array.Clear(crew, 0, crew.Length);
            System.Array.Clear(onPad, 0, onPad.Length);
            using (NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity p in players)
                {
                    CFtfCrew c = EntityManager.GetComponentData<CFtfCrew>(p);
                    FtfTruckSpace space = c.MatchId == match.MatchId ? lot.Truck(c.Truck) : null;
                    if (space == null)
                    {
                        continue;
                    }
                    crew[c.Truck]++;
                    if (PadBounds(space).Contains(EntityManager.GetComponentData<CPosition>(p).Position))
                    {
                        onPad[c.Truck]++;
                    }
                }
            }
            int ready = 0;
            int needed = 0;
            using (NativeArray<Entity> pads = _pads.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity pad in pads)
                {
                    int t = EntityManager.GetComponentData<CFtfReadyPad>(pad).Truck;
                    if (t < 0 || t >= FtfLot.MaxTrucks)
                    {
                        continue;
                    }
                    CGroupSelector selector = EntityManager.GetComponentData<CGroupSelector>(pad);
                    selector.Progress = crew[t] > 0 ? (float)onPad[t] / crew[t] : 0f;
                    EntityManager.SetComponentData(pad, selector);
                    if (crew[t] > 0 && onPad[t] == crew[t])
                    {
                        ready |= 1 << t;
                    }
                    Entity truck = FtfTrucks.Find(EntityManager, t);
                    if (truck != Entity.Null && FtfTrucks.IsRunning(EntityManager, truck))
                    {
                        needed |= 1 << t;
                    }
                }
            }
            phase.ReadyMask = ready;
            phase.NeededMask = needed;
            Set(phase);
            if (phase.Phase != FtfPhase.Setup)
            {
                _loggedMask = -1;
                return;
            }
            if (_loggedMask >= 0 && ready != _loggedMask)
            {
                for (int t = 0; t < lot.TruckCount; t++)
                {
                    bool now = (ready & (1 << t)) != 0;
                    if (now != ((_loggedMask & (1 << t)) != 0))
                    {
                        Debug.Log($"[FTF] Truck {t} {(now ? "ready" : "not ready")} ({onPad[t]}/{crew[t]} crew on the pad)");
                    }
                }
            }
            _loggedMask = ready;
        }

        // The pad's two tiles, as a vanilla selector box (10 high like vanilla's, so height doesn't matter).
        public static Bounds PadBounds(FtfTruckSpace truck)
        {
            Vector3 a = FtfTruckSpace.World(truck.ReadyPad[0]);
            Vector3 b = FtfTruckSpace.World(truck.ReadyPad[1]);
            Vector3 size = new Vector3(Mathf.Abs(a.x - b.x) + 1f, 10f, Mathf.Abs(a.z - b.z) + 1f);
            return new Bounds((a + b) / 2f, size);
        }

        private void CreatePads(FtfLot lot)
        {
            foreach (FtfTruckSpace truck in lot.Trucks)
            {
                Entity pad = EntityManager.CreateEntity(typeof(CFtfReadyPad), typeof(CGroupSelector), typeof(CRequiresView));
                EntityManager.SetComponentData(pad, new CFtfReadyPad { Truck = truck.Index });
                EntityManager.SetComponentData(pad, new CGroupSelector { Bounds = PadBounds(truck) });
                EntityManager.SetComponentData(pad, new CRequiresView { Type = ViewType.GroupSelector });
            }
            Debug.Log($"[FTF] Ready pads created for {lot.TruckCount} trucks");
        }
    }
}
