using System.Collections.Generic;
using RollingRivals.Lines;
using RollingRivals.Match;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Hud
{
    // Host: publishes the match's HUD (HudWire) to every machine's RrHudView, in any scene. It sends to each view when
    // the text changes and again once a second, so a view created late (a client joining mid-match) catches up within a
    // second; the same pattern as AutomationPhase2's SmartGrabberPickerView.UpdateView. Timers are sent in whole seconds,
    // so a quiet match sends about one update a second. Outside a match it sends the "no match" payload, which clears every
    // client's HUD.
    public class SendRrHud : ViewSystemBase, IModSystem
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
            _views = GetEntityQuery(ComponentType.ReadOnly<SRrHudChannel>(), ComponentType.ReadOnly<CLinkedView>());
            _trucks = GetEntityQuery(typeof(CRrTruck), typeof(CRrReputation), typeof(CRrCrewSize));
            _players = GetEntityQuery(typeof(CPlayer), typeof(CRrCrew));
        }

        protected override void OnUpdate()
        {
            if (_views.IsEmpty)
            {
                return;
            }
            float now = UnityEngine.Time.realtimeSinceStartup;
            bool inMatch = RRFeatures.IsMatch(EntityManager) && Has<SRrMatch>() && Has<SRrPhase>();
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
                    Debug.LogWarning($"[RR] HUD payload is {_text.Length} characters; keep it small for the network");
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
            if (!RRFeatures.IsMatch(EntityManager) || !Require(out SRrMatch match) || !Require(out SRrPhase phase))
            {
                return s;
            }
            s.MatchId = match.MatchId;
            s.Phase = PhaseCode(phase.Phase);
            s.Seconds = phase.Phase == RrPhase.Service ? 0 : Mathf.Max(0, Mathf.CeilToInt(phase.Remaining));
            s.Day = phase.Day;
            s.FinalDay = match.FinalDay;
            s.SuddenDeath = match.SuddenDeath;
            s.SuddenDeathNext = match.SuddenDeathNext;
            s.Winner = match.Ended ? match.Winner : -1;
            s.MaxRep = RrConfig.MaxReputation;
            bool hidden = match.SuddenDeath && !match.Ended;
            int shared = GetOrDefault<SMoney>().Amount;

            var trucks = new SortedDictionary<int, Entity>();
            using (NativeArray<Entity> entities = _trucks.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    trucks[EntityManager.GetComponentData<CRrTruck>(e).Index] = e;
                }
            }
            foreach (KeyValuePair<int, Entity> pair in trucks)
            {
                int i = pair.Key;
                Entity e = pair.Value;
                CRrReputation rep = EntityManager.GetComponentData<CRrReputation>(e);
                CRrCrewSize crew = EntityManager.GetComponentData<CRrCrewSize>(e);
                bool isOut = Has<CRrEliminated>(e);
                s.Trucks.Add(new HudTruck
                {
                    Index = i,
                    State = isOut ? 'o' : crew.Count > 0 ? 'r' : 'i',
                    // Out trucks show theirs: 0 for a sudden-death loss, below the tie for the others, so nothing is given away.
                    Rep = hidden && !isOut ? -1 : rep.Value,
                    // v0.2: only customers standing in line or at the window, not those still walking there.
                    Line = RrLines.Standing(EntityManager, i),
                    Crew = crew.Count,
                    Hue = RrTrucks.Hue(EntityManager, e, i),
                    Name = RrTrucks.Name(EntityManager, e, i),
                });
                s.Money[i] = RrTrucks.Money(EntityManager, e, shared);
                {
                    CRrLine taken = Require(e, out CRrLine tl) ? tl : default;
                    s.Takings[i] = taken.CountedDay == phase.Day ? taken.TakenToday : 0;
                }
                if (phase.Phase == RrPhase.Banner && RrTrucks.IsContestant(EntityManager, e))
                {
                    CRrLine line = Require(e, out CRrLine l) ? l : default;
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
                if (match.Ended && Require(e, out CRrResult result))
                {
                    CRrLine line = Require(e, out CRrLine l) ? l : default;
                    s.Results.Add(new HudTruckResult { Index = i, Place = result.Place, Rep = rep.Value, Served = line.ServedTotal, Lost = line.LostTotal });
                }
            }
            s.Results.Sort((a, b) => a.Place.CompareTo(b.Place));

            // v0.2.1-D: the cards in play; the newest is revealed while its setup's reveal runs (SRrPhase.Reveal, until every
            // player readies up, before the setup timer starts).
            List<Cards.CRrCard> cards = Cards.RrCardDraws.InPlay(EntityManager);
            foreach (Cards.CRrCard c in cards)
            {
                s.Cards.Add(new HudCard { Card = c.Card, Day = c.Day });
            }
            s.CardReveal = cards.Count > 0 && phase.Phase == RrPhase.Setup && cards[cards.Count - 1].Day == phase.Day
                && phase.Reveal > 0f;

            using (NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity p in players)
                {
                    CRrCrew crew = EntityManager.GetComponentData<CRrCrew>(p);
                    if (crew.MatchId == match.MatchId)
                    {
                        s.PlayerTruck[EntityManager.GetComponentData<CPlayer>(p).ID] = crew.Truck;
                    }
                }
            }
            return s;
        }

        private static char PhaseCode(RrPhase phase)
        {
            switch (phase)
            {
                case RrPhase.Waiting: return 'W';
                case RrPhase.Setup: return 'S';
                case RrPhase.Countdown: return 'C';
                case RrPhase.Service: return 'V';
                case RrPhase.Banner: return 'B';
                default: return 'R';
            }
        }
    }
}
