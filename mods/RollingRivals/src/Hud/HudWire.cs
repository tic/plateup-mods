using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RollingRivals.Hud
{
    // Everything a client draws for the match, as the host computed it.
    public sealed class HudState
    {
        public int MatchId;
        // N no match, W waiting, S setup, C countdown, V service, B banner, R results.
        public char Phase = 'N';
        public int Seconds;
        public int Day;
        public int FinalDay;
        public bool SuddenDeath;
        // The night after a final-day tie: the next service day is sudden death (wired as suddenDeath 2).
        public bool SuddenDeathNext;
        public int Winner = -1;
        // The reputation bar's full length (RrConfig.MaxReputation on the host).
        public int MaxRep = 100;
        public List<HudTruck> Trucks = new List<HudTruck>();
        // CPlayer.ID -> truck index, -1 for a spectator with no truck.
        public Dictionary<int, int> PlayerTruck = new Dictionary<int, int>();
        // Truck index -> money (milestone F: per truck; until then every truck shows the shared SMoney).
        public Dictionary<int, int> Money = new Dictionary<int, int>();
        // Truck index -> coins its customers paid it today (host CRrLine.TakenToday; absent from older payloads).
        public Dictionary<int, int> Takings = new Dictionary<int, int>();
        // Banner (phase B) and results (phase R): one line per truck.
        public List<HudTruckDay> Banner = new List<HudTruckDay>();
        public List<HudTruckResult> Results = new List<HudTruckResult>();
        // v0.2.1-D: the cards in play, in draw order (card id, day drawn), and whether the newest is being revealed now
        // (the start of its setup, until every player readies up).
        public List<HudCard> Cards = new List<HudCard>();
        public bool CardReveal;

        public bool InMatch => Phase != 'N';
    }

    public sealed class HudTruck
    {
        public int Index;
        // r running, o out (eliminated), i inert (no crew).
        public char State;
        // -1 while hidden (sudden death).
        public int Rep;
        public int Line;
        public int Crew;
        // 0..19 into vanilla's colour palette (HSVToRGB(0.05 Hue, 0.75, 0.75)).
        public int Hue;
        public string Name = "";
    }

    public sealed class HudCard
    {
        public int Card;
        public int Day;
    }

    public sealed class HudTruckDay
    {
        public int Index;
        public int Served;
        public int Lost;
        public int RepChange;
        public bool Out;
    }

    public sealed class HudTruckResult
    {
        public int Index;
        public int Place;
        public int Rep;
        public int Served;
        public int Lost;
    }

    // The HUD's wire format: one string the host sends in vanilla AchievementDistributionView.ViewData.Achievement (a
    // vanilla MessagePack type, so it reaches clients; mod view types arrive as null, see AutomationPhase2's
    // GAME_INTERNALS "Mod view/response types don't cross the network"). Records are separated by '\n', fields by ';'.
    // The first record starts with the version tag; a client that doesn't know the version draws nothing.
    //   RR1;matchId;phase;seconds;day;finalDay;suddenDeath 0/1/2 (2: next day);winner;maxRep
    //   T;index;state r/o/i;rep (-1 hidden);line;crew;hue;name        one per truck
    //   P;playerId:truck,...                                           every player in the match (-1: spectator)
    //   M;truck:money,...
    //   E;truck:takings today,...                                     coins customers paid each truck today
    //   B;index:served:lost:repChange:out 0/1,...                      banner only
    //   R;index:place:rep:served:lost,...                              results only
    //   K;reveal 0/1;card:day,...                                      v0.2.1-D cards in play (Cards.RrCard ids)
    // About 0.5 KB for four trucks.
    public static class HudWire
    {
        public const string Version = "RR1";
        public const int MaxNameLength = 24;

        public static string Encode(HudState s)
        {
            var sb = new StringBuilder(512);
            sb.Append(Version).Append(';').Append(N(s.MatchId)).Append(';').Append(s.Phase).Append(';').Append(N(s.Seconds)).Append(';')
                .Append(N(s.Day)).Append(';').Append(N(s.FinalDay)).Append(';').Append(s.SuddenDeath ? '1' : s.SuddenDeathNext ? '2' : '0').Append(';').Append(N(s.Winner))
                .Append(';').Append(N(s.MaxRep));
            if (!s.InMatch)
            {
                return sb.ToString();
            }
            foreach (HudTruck t in s.Trucks)
            {
                sb.Append("\nT;").Append(N(t.Index)).Append(';').Append(t.State).Append(';').Append(N(t.Rep)).Append(';').Append(N(t.Line))
                    .Append(';').Append(N(t.Crew)).Append(';').Append(N(t.Hue)).Append(';').Append(CleanName(t.Name));
            }
            sb.Append("\nP;");
            Join(sb, s.PlayerTruck);
            sb.Append("\nM;");
            Join(sb, s.Money);
            if (s.Takings.Count > 0)
            {
                sb.Append("\nE;");
                Join(sb, s.Takings);
            }
            if (s.Banner.Count > 0)
            {
                sb.Append("\nB;");
                for (int i = 0; i < s.Banner.Count; i++)
                {
                    HudTruckDay d = s.Banner[i];
                    sb.Append(i > 0 ? "," : "").Append(N(d.Index)).Append(':').Append(N(d.Served)).Append(':').Append(N(d.Lost)).Append(':')
                        .Append(N(d.RepChange)).Append(':').Append(d.Out ? '1' : '0');
                }
            }
            if (s.Cards.Count > 0)
            {
                sb.Append("\nK;").Append(s.CardReveal ? '1' : '0').Append(';');
                for (int i = 0; i < s.Cards.Count; i++)
                {
                    sb.Append(i > 0 ? "," : "").Append(N(s.Cards[i].Card)).Append(':').Append(N(s.Cards[i].Day));
                }
            }
            if (s.Results.Count > 0)
            {
                sb.Append("\nR;");
                for (int i = 0; i < s.Results.Count; i++)
                {
                    HudTruckResult r = s.Results[i];
                    sb.Append(i > 0 ? "," : "").Append(N(r.Index)).Append(':').Append(N(r.Place)).Append(':').Append(N(r.Rep)).Append(':')
                        .Append(N(r.Served)).Append(':').Append(N(r.Lost));
                }
            }
            return sb.ToString();
        }

        // False (and an error) for anything that isn't a complete payload of this version.
        public static bool TryDecode(string text, out HudState s, out string error)
        {
            s = null;
            error = "";
            if (string.IsNullOrEmpty(text))
            {
                error = "empty";
                return false;
            }
            string[] records = text.Split('\n');
            string[] head = records[0].Split(';');
            if (head.Length != 9 || head[0] != Version)
            {
                error = $"not a {Version} payload (starts '{(records[0].Length > 12 ? records[0].Substring(0, 12) : records[0])}')";
                return false;
            }
            var state = new HudState();
            if (!TryN(head[1], out state.MatchId) || head[2].Length != 1 || !TryN(head[3], out state.Seconds) || !TryN(head[4], out state.Day)
                || !TryN(head[5], out state.FinalDay) || !TryN(head[7], out state.Winner) || !TryN(head[8], out state.MaxRep))
            {
                error = "bad header";
                return false;
            }
            state.Phase = head[2][0];
            state.SuddenDeath = head[6] == "1";
            state.SuddenDeathNext = head[6] == "2";
            for (int r = 1; r < records.Length; r++)
            {
                string rec = records[r];
                if (rec.StartsWith("T;"))
                {
                    string[] f = rec.Split(new[] { ';' }, 8);
                    var t = new HudTruck();
                    if (f.Length != 8 || !TryN(f[1], out t.Index) || f[2].Length != 1 || !TryN(f[3], out t.Rep) || !TryN(f[4], out t.Line)
                        || !TryN(f[5], out t.Crew) || !TryN(f[6], out t.Hue))
                    {
                        error = $"bad truck record '{rec}'";
                        return false;
                    }
                    t.State = f[2][0];
                    t.Name = f[7];
                    state.Trucks.Add(t);
                }
                else if (rec.StartsWith("P;"))
                {
                    Pairs(rec.Substring(2), state.PlayerTruck);
                }
                else if (rec.StartsWith("M;"))
                {
                    Pairs(rec.Substring(2), state.Money);
                }
                else if (rec.StartsWith("E;"))
                {
                    Pairs(rec.Substring(2), state.Takings);
                }
                else if (rec.StartsWith("B;"))
                {
                    foreach (int[] v in Tuples(rec.Substring(2), 5))
                    {
                        state.Banner.Add(new HudTruckDay { Index = v[0], Served = v[1], Lost = v[2], RepChange = v[3], Out = v[4] == 1 });
                    }
                }
                else if (rec.StartsWith("K;") && rec.Length >= 4)
                {
                    state.CardReveal = rec[2] == '1';
                    foreach (int[] v in Tuples(rec.Length > 4 ? rec.Substring(4) : "", 2))
                    {
                        state.Cards.Add(new HudCard { Card = v[0], Day = v[1] });
                    }
                }
                else if (rec.StartsWith("R;"))
                {
                    foreach (int[] v in Tuples(rec.Substring(2), 5))
                    {
                        state.Results.Add(new HudTruckResult { Index = v[0], Place = v[1], Rep = v[2], Served = v[3], Lost = v[4] });
                    }
                }
            }
            s = state;
            return true;
        }

        public static string CleanName(string name)
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "")
            {
                if (c != ';' && c != '\n' && c != '\r' && c != ':' && c != ',' && sb.Length < MaxNameLength)
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static void Join(StringBuilder sb, Dictionary<int, int> pairs)
        {
            bool first = true;
            foreach (KeyValuePair<int, int> p in pairs)
            {
                sb.Append(first ? "" : ",").Append(N(p.Key)).Append(':').Append(N(p.Value));
                first = false;
            }
        }

        private static void Pairs(string text, Dictionary<int, int> into)
        {
            foreach (int[] v in Tuples(text, 2))
            {
                into[v[0]] = v[1];
            }
        }

        private static IEnumerable<int[]> Tuples(string text, int size)
        {
            foreach (string item in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = item.Split(':');
                if (parts.Length != size)
                {
                    continue;
                }
                var values = new int[size];
                bool ok = true;
                for (int i = 0; i < size && ok; i++)
                {
                    ok = TryN(parts[i], out values[i]);
                }
                if (ok)
                {
                    yield return values;
                }
            }
        }

        private static string N(int i) => i.ToString(CultureInfo.InvariantCulture);

        private static bool TryN(string s, out int i) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out i);
    }

    // The HUD's strings, built once per payload (RrHudClient.Receive) so RrHudView.OnGUI, which runs several times a
    // frame, allocates nothing.
    public sealed class HudTexts
    {
        public sealed class TruckText
        {
            public UnityEngine.Color Stripe;
            public string Status;
            public string Rep;
        }

        public readonly List<TruckText> Trucks = new List<TruckText>();
        public string Info = "";
        public string Countdown = "";
        public string PanelTitle = "";
        public readonly List<string> PanelRows = new List<string>();
        public string PanelFooter = "";
        // v0.2.1-D: "Cards: Rush Hour x2 · Faulty Wiring" (empty with no card), and the new card's reveal (title and
        // effect; empty when not revealing).
        public string Cards = "";
        public string RevealTitle = "";
        public string RevealText = "";

        public static HudTexts Build(HudState s)
        {
            var t = new HudTexts();
            foreach (HudTruck truck in s.Trucks)
            {
                t.Trucks.Add(new TruckText
                {
                    Stripe = UnityEngine.Color.HSVToRGB(0.05f * truck.Hue, 0.75f, 0.75f),
                    Status = truck.State == 'o' ? "OUT" : truck.State == 'i' ? "NO CREW" : $"line {truck.Line}",
                    Rep = truck.Rep >= 0 ? truck.Rep.ToString(CultureInfo.InvariantCulture) : "?",
                });
            }
            // "Day X / N" (or "Sudden death") is in vanilla's day label, top right (RrHudClient.ApplyDayLabel); this line under
            // the strip only says what the phase asks for.
            t.Info = "";
            switch (s.Phase)
            {
                case 'W': t.Info = "Waiting for players"; break;
                // During the card reveal vanilla's own ready view (prompt and ticks) is the only cue, as in vanilla: no RR line.
                case 'S': t.Info = s.CardReveal ? ""
                    : $"Setup {s.Seconds / 60}:{s.Seconds % 60:00}   ·   press ready to start"; break;
                case 'C': t.Info = "Get ready"; break;
                case 'R': t.Info = "Match over"; break;
            }
            t.Countdown = s.Seconds.ToString(CultureInfo.InvariantCulture);
            t.Cards = CardsLine(s);
            if (s.CardReveal && s.Cards.Count > 0)
            {
                RollingRivals.Cards.RrCardDef def = RollingRivals.Cards.RrCards.Def((RollingRivals.Cards.RrCard)s.Cards[s.Cards.Count - 1].Card);
                if (def != null)
                {
                    bool sd = def.Card == RollingRivals.Cards.RrCard.SuddenDeath;
                    t.RevealTitle = sd ? "Sudden Death" : $"Day {s.Day} card: {def.Name}";
                    t.RevealText = sd ? "The first truck to lose a customer is out. More in the pause menu's Cards."
                        : $"{DifficultyName(def.Difficulty)}: {def.Effect}";
                }
            }
            if (s.Phase == 'B')
            {
                foreach (HudTruckDay d in s.Banner)
                {
                    string name = NameOf(s, d.Index);
                    t.PanelRows.Add(d.Out ? $"{name}: OUT   (served {d.Served}, lost {d.Lost})"
                        : $"{name}: served {d.Served}, lost {d.Lost}, reputation {(s.SuddenDeath ? "?" : (d.RepChange >= 0 ? "+" : "") + d.RepChange)}");
                }
                t.PanelTitle = s.SuddenDeathNext ? $"Day {s.Day} over: a tie! Sudden death next" : $"Day {s.Day} over";
                t.PanelFooter = $"Setup starts in {s.Seconds}s";
            }
            else if (s.Phase == 'R')
            {
                foreach (HudTruckResult r in s.Results)
                {
                    t.PanelRows.Add($"{r.Place}.  {NameOf(s, r.Index)}   reputation {r.Rep}, served {r.Served}, lost {r.Lost}");
                }
                t.PanelTitle = s.Winner >= 0 ? $"{NameOf(s, s.Winner)} wins!" : "Match over: no winner";
                t.PanelFooter = $"Back to HQ in {s.Seconds}s";
            }
            return t;
        }

        // "Cards: Rush Hour x2 · Faulty Wiring", in draw order, copies counted.
        public static string CardsLine(HudState s)
        {
            if (s.Cards.Count == 0)
            {
                return "";
            }
            var order = new List<int>();
            var counts = new Dictionary<int, int>();
            foreach (HudCard c in s.Cards)
            {
                if (!counts.ContainsKey(c.Card))
                {
                    order.Add(c.Card);
                    counts[c.Card] = 0;
                }
                counts[c.Card]++;
            }
            var parts = new List<string>();
            foreach (int id in order)
            {
                string name = RollingRivals.Cards.RrCards.Name((RollingRivals.Cards.RrCard)id);
                parts.Add(counts[id] > 1 ? $"{name} x{counts[id]}" : name);
            }
            return "Cards: " + string.Join("  ·  ", parts);
        }

        public static string DifficultyName(RollingRivals.Cards.RrCardDifficulty d) =>
            d == RollingRivals.Cards.RrCardDifficulty.Fixed ? "Fixed" : d.ToString();

        private static string NameOf(HudState s, int index)
        {
            foreach (HudTruck t in s.Trucks)
            {
                if (t.Index == index)
                {
                    return t.Name;
                }
            }
            return $"Truck {index + 1}";
        }
    }
}
