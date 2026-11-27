using System.Collections.Generic;
using FoodTruckFrenzy.Lines;
using FoodTruckFrenzy.Match;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Hud
{
    // Host: publishes the match's HUD (HudWire) to every machine's FtfHudView, in any scene. It sends to each view when
    // the text changes and again once a second, so a view created late (a client joining mid-match) catches up within a
    // second; the same pattern as AutomationPhase2's SmartGrabberPickerView.UpdateView. Timers are sent in whole seconds,
    // so a quiet match sends about one update a second. Outside a match it sends the "no match" payload, which clears every
    // client's HUD.
    public class SendFtfHud : ViewSystemBase, IModSystem
    {
        private const float ResendEvery = 1f;
        private const int WarnBytes = 2048;

        private readonly Dictionary<ViewIdentifier, (string Text, float At)> _sent = new Dictionary<ViewIdentifier, (string, float)>();
        private EntityQuery _views;
        private EntityQuery _trucks;
        private EntityQuery _players;
        private bool _warnedSize;

        protected override void Initialise()
        {
            base.Initialise();
            _views = GetEntityQuery(ComponentType.ReadOnly<SFtfHudChannel>(), ComponentType.ReadOnly<CLinkedView>());
            _trucks = GetEntityQuery(typeof(CFtfTruck), typeof(CFtfReputation), typeof(CFtfCrewSize));
            _players = GetEntityQuery(typeof(CPlayer), typeof(CFtfCrew));
        }

        protected override void OnUpdate()
        {
            if (_views.IsEmpty)
            {
                return;
            }
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool inMatch = FTFFeatures.IsMatch(EntityManager) && Has<SFtfMatch>() && Has<SFtfPhase>();
            if (!inMatch)
            {
                // Outside a match: only the one clearing payload, once per view, nothing built.
                SendToViews(NoMatch, now, resend: false);
                return;
            }
            // In a match the payload is rebuilt at most RebuildEvery (timers are whole seconds, so nothing visible is
            // lost) and sent when it changed, or again after ResendEvery for views created late.
            if (_text == null || now >= _nextBuild)
            {
                _nextBuild = now + RebuildEvery;
                _text = HudWire.Encode(Build());
                if (_text.Length > WarnBytes && !_warnedSize)
                {
                    _warnedSize = true;
                    Debug.LogWarning($"[FTF] HUD payload is {_text.Length} characters; keep it small for the network");
                }
            }
            SendToViews(_text, now, resend: true);
        }

        private void SendToViews(string text, float now, bool resend)
        {
            using NativeArray<Entity> views = _views.ToEntityArray(Allocator.Temp);
            foreach (Entity e in views)
            {
                ViewIdentifier id = EntityManager.GetComponentData<CLinkedView>(e).Identifier;
                if (!_sent.TryGetValue(id, out (string Text, float At) last) || !ReferenceEquals(last.Text, text) && last.Text != text
                    || (resend && now - last.At > ResendEvery))
                {
                    SendUpdate(id, new AchievementDistributionView.ViewData { Achievement = text });
                    _sent[id] = (text, now);
                }
            }
        }

        private static readonly string NoMatch = HudWire.Encode(new HudState());
        private const float RebuildEvery = 0.1f;
        private string _text;
        private float _nextBuild;

        private HudState Build()
        {
            var s = new HudState();
            if (!FTFFeatures.IsMatch(EntityManager) || !Require(out SFtfMatch match) || !Require(out SFtfPhase phase))
            {
                return s;
            }
            s.MatchId = match.MatchId;
            s.Phase = PhaseCode(phase.Phase);
            s.Seconds = phase.Phase == FtfPhase.Service ? 0 : Mathf.Max(0, Mathf.CeilToInt(phase.Remaining));
            s.Day = phase.Day;
            s.FinalDay = match.FinalDay;
            s.SuddenDeath = match.SuddenDeath;
            s.Winner = match.Ended ? match.Winner : -1;
            s.MaxRep = FtfConfig.MaxReputation;
            bool hidden = match.SuddenDeath && !match.Ended;
            int shared = GetOrDefault<SMoney>().Amount;

            var trucks = new SortedDictionary<int, Entity>();
            using (NativeArray<Entity> entities = _trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    trucks[EntityManager.GetComponentData<CFtfTruck>(e).Index] = e;
                }
            }
            foreach (KeyValuePair<int, Entity> pair in trucks)
            {
                int i = pair.Key;
                Entity e = pair.Value;
                CFtfReputation rep = EntityManager.GetComponentData<CFtfReputation>(e);
                CFtfCrewSize crew = EntityManager.GetComponentData<CFtfCrewSize>(e);
                bool isOut = Has<CFtfEliminated>(e);
                s.Trucks.Add(new HudTruck
                {
                    Index = i,
                    State = isOut ? 'o' : crew.Count > 0 ? 'r' : 'i',
                    Rep = hidden ? -1 : rep.Value,
                    Line = FtfLines.Length(EntityManager, i),
                    Crew = crew.Count,
                    Hue = FtfTrucks.Hue(EntityManager, e, i),
                    Name = FtfTrucks.Name(EntityManager, e, i),
                });
                s.Money[i] = FtfTrucks.Money(EntityManager, e, shared);
                {
                    CFtfLine taken = Require(e, out CFtfLine tl) ? tl : default;
                    s.Takings[i] = taken.CountedDay == phase.Day ? taken.TakenToday : 0;
                }
                if (phase.Phase == FtfPhase.Banner && FtfTrucks.IsContestant(EntityManager, e))
                {
                    CFtfLine line = Require(e, out CFtfLine l) ? l : default;
                    bool today = line.CountedDay == phase.Day;
                    s.Banner.Add(new HudTruckDay
                    {
                        Index = i,
                        Served = today ? line.ServedToday : 0,
                        Lost = today ? line.LostToday : 0,
                        RepChange = hidden ? 0 : rep.Value - rep.DayStart,
                        Out = isOut,
                    });
                }
                if (match.Ended && Require(e, out CFtfResult result))
                {
                    CFtfLine line = Require(e, out CFtfLine l) ? l : default;
                    s.Results.Add(new HudTruckResult { Index = i, Place = result.Place, Rep = rep.Value, Served = line.ServedTotal, Lost = line.LostTotal });
                }
            }
            s.Results.Sort((a, b) => a.Place.CompareTo(b.Place));

            using (NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity p in players)
                {
                    CFtfCrew crew = EntityManager.GetComponentData<CFtfCrew>(p);
                    if (crew.MatchId == match.MatchId)
                    {
                        s.PlayerTruck[EntityManager.GetComponentData<CPlayer>(p).ID] = crew.Truck;
                    }
                }
            }
            return s;
        }

        private static char PhaseCode(FtfPhase phase)
        {
            switch (phase)
            {
                case FtfPhase.Waiting: return 'W';
                case FtfPhase.Setup: return 'S';
                case FtfPhase.Countdown: return 'C';
                case FtfPhase.Service: return 'V';
                case FtfPhase.Banner: return 'B';
                default: return 'R';
            }
        }
    }
}
