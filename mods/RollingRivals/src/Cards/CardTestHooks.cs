using System.Collections.Generic;
using System.Linq;
using Kitchen;
using KitchenData;
using RollingRivals.Lines;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Collections;
using Unity.Entities;

namespace RollingRivals.Cards
{
    // Host counters of card effects that happened, for the test hooks (RrCardTestHooks.Report); reset by ResetStats.
    public static class RrCardStats
    {
        public static int Promos;
        public static int Tips;
        public static int Snobs;
        public static int Bursts;
        // Cards set 2.
        public static int Dips;
        public static int Neighbors;
        public static int TurnedAway;
        public static int Messes;
        public static int RoughStarts;

        public static void Reset()
        {
            Promos = 0;
            Tips = 0;
            Snobs = 0;
            Bursts = 0;
            Dips = 0;
            Neighbors = 0;
            TurnedAway = 0;
            Messes = 0;
            RoughStarts = 0;
        }
    }

    // Test hooks for v0.2.1-D (MechChef's `call`). Host side; each does nothing unless called.
    public static class RrCardTestHooks
    {
        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        // The cards in play and every number they add up to, as the rules read them, plus what happened.
        public static Dictionary<string, object> Report()
        {
            EntityManager em = Em;
            List<CRrCard> inPlay = RrCardDraws.InPlay(em);
            Entity truck0 = RrTrucks.Find(em, 0);
            var r = new Dictionary<string, object>
            {
                { "total", inPlay.Count },
                { "names", string.Join(",", inPlay.Select(c => RrCards.Name((RrCard)c.Card))) },
                { "cards", inPlay.Select(c => $"{c.Day}:{((RrCard)c.Card)}{(c.Forced ? "*" : "")}").ToList() },
                { "nonEasyTagClash", TagClash(inPlay.Select(c => (RrCard)c.Card).ToList()) },
                { "customerFactor", RrCardEffects.CustomerFactor },
                { "paymentFactor", RrCardEffects.PaymentFactor },
                { "promoChance", RrCardEffects.PromoChance },
                { "tipChance", RrCardEffects.TipChance },
                { "patienceFactor", RrCardEffects.PatienceFactor },
                { "orderTimeFactor", RrCardEffects.OrderTimeFactor },
                { "orderTimeScaled", IndecisiveOrdering.Count },
                { "orderTimeBase", IndecisiveOrdering.LastBase },
                { "orderTimeRatio", IndecisiveOrdering.LastBase > 0f ? IndecisiveOrdering.LastScaled / IndecisiveOrdering.LastBase : 0f },
                { "letterPriceFactor", RrCardEffects.LetterPriceFactor },
                { "transferChance", RrCardEffects.TransferChance(RrConfig.TransferChance) },
                { "serveGain", ReputationRules.AfterServe(10, 1f) - 10 },
                { "lossPenalty", ReputationRules.LossPenalty(false) },
                { "lossPenaltyVariant", ReputationRules.LossPenalty(false, true) },
                { "variantChance", RrCardEffects.VariantChance(RrConfig.VariantOrderChance) },
                { "speedFactor", RrCardEffects.SpeedFactor },
                { "apronOff", RrCardEffects.ApronOff },
                { "lunchRush", RrCardEffects.LunchRush },
                { "catering", RrCardEffects.Catering },
                { "foodSnobs", RrCardEffects.FoodSnobs },
                { "promos", RrCardStats.Promos },
                { "tips", RrCardStats.Tips },
                { "snobs", RrCardStats.Snobs },
                { "bursts", RrCardStats.Bursts },
                // Cards set 2.
                { "doubleDipper", RrCardEffects.DoubleDipper },
                { "badNeighbors", RrCardEffects.BadNeighbors },
                { "stickySituation", RrCardEffects.StickySituation },
                { "reputationMatters", RrCardEffects.ReputationMatters },
                { "roughStart", RrCardEffects.RoughStart },
                { "customerShareAt0", RrCardEffects.CustomerShare(0) },
                { "customerShareAtMax", RrCardEffects.CustomerShare(RrConfig.MaxReputation) },
                { "customerShareAtHalf", RrCardEffects.CustomerShare(RrConfig.MaxReputation / 2) },
                { "roughStartLossDay3", RrCardEffects.RoughStartLoss(3) },
                { "dips", RrCardStats.Dips },
                { "neighbors", RrCardStats.Neighbors },
                { "turnedAway", RrCardStats.TurnedAway },
                { "messes", RrCardStats.Messes },
                { "roughStarts", RrCardStats.RoughStarts },
                { "messesOnLot", DayStartCards.CountMesses(em) },
                { "windowSeconds0", truck0 != Entity.Null ? RrPatience.WindowSeconds(em, truck0) : 0f },
                { "lineSeconds0", truck0 != Entity.Null ? RrPatience.LineSeconds(em, truck0) : 0f },
                { "arrivalsPerMinDay1", ArrivalRules.PerSecond(1, 2) * 60f },
                { "speedProbe", SpeedProbe(out float baseSpeed, out string pair) },
                { "speedProbeBase", baseSpeed },
                { "speedProbePair", pair },
            };
            int disabled = 0;
            int preventUse = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrCardDisabled>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    disabled++;
                    if (em.HasComponent<CPreventUse>(e))
                    {
                        preventUse++;
                    }
                }
            }
            float speed = (float)r["speedProbe"];
            r["speedRatio"] = baseSpeed > 0f ? speed / baseSpeed : 0f;
            r["windowRatio0"] = truck0 != Entity.Null
                ? RrPatience.WindowSeconds(em, truck0) / (RrConfig.WindowPatienceSeconds * RrPatience.RecipeBonus(em.GetComponentData<CRrTruck>(truck0).Dish) * RrPatience.Scale(em))
                : 0f;
            var reps = new List<int>();
            var rerolls = new List<int>();
            for (int i = 0; i < RrLot.MaxTrucks; i++)
            {
                Entity t = RrTrucks.Find(em, i);
                if (t != Entity.Null)
                {
                    reps.Add(em.GetComponentData<CRrReputation>(t).Value);
                    rerolls.Add(Economy.TruckMoney.RerollCost(em, i));
                }
            }
            r["reputation"] = reps;
            r["rerollCost"] = rerolls;
            int letters = 0;
            int priced = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrOwned>(), ComponentType.ReadOnly<CLetterBlueprint>()))
            using (NativeArray<CLetterBlueprint> found = q.ToComponentDataArray<CLetterBlueprint>(Allocator.Temp))
            {
                foreach (CLetterBlueprint l in found)
                {
                    letters++;
                    priced += l.Price == RrCardDraws.Price(l.ApplianceID, RrCardEffects.LetterPriceFactor) ? 1 : 0;
                }
            }
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrOwned>(), ComponentType.ReadOnly<CApplianceBlueprint>(), ComponentType.ReadOnly<CForSale>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    CApplianceBlueprint bp = em.GetComponentData<CApplianceBlueprint>(e);
                    if (!bp.IsCopy)
                    {
                        letters++;
                        priced += em.GetComponentData<CForSale>(e).Price == RrCardDraws.Price(bp.Appliance, RrCardEffects.LetterPriceFactor) ? 1 : 0;
                    }
                }
            }
            r["letters"] = letters;
            r["lettersPriced"] = priced;
            r["apronDisabled"] = disabled;
            r["apronPreventUse"] = preventUse;
            r["apronAppliances"] = ApronAppliances(em);
            return r;
        }

        // Puts a card in play now (name or id), as if drawn today. Returns its name, or "" if unknown.
        public static string Add(string card)
        {
            RrCard c = RrCards.Parse(card);
            if (c == RrCard.None)
            {
                return "";
            }
            RrCardDraws.Add(Em, c, RrMatchRecord.Day(Em), forced: true);
            return RrCards.Name(c);
        }

        // The RR cards in vanilla's pause-menu card list (GameInfo.AllCurrentCards), joined with " | ".
        public static string MenuLines()
        {
            RrPauseCards.Sync();
            return string.Join(" | ", RrPauseCards.Names());
        }

        // Opens and closes vanilla's pause card list for a player (PauseCardsView).
        public static string OpenPauseCards()
        {
            using (EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<CPlayer>()))
            using (NativeArray<CPlayer> players = q.ToComponentDataArray<CPlayer>(Allocator.Temp))
            {
                foreach (CPlayer p in players)
                {
                    bool local;
                    try
                    {
                        local = Players.Main.Get(p.ID).IsLocalUser;
                    }
                    catch (System.Exception)
                    {
                        local = false;
                    }
                    if (local)
                    {
                        return PauseCardsView.Open(p.ID);
                    }
                }
            }
            return "no local player";
        }

        public static string ClosePause() => PauseCardsView.Close();

        // Every card as its vanilla card shows it ("Name: description"), joined with " | ".
        public static string Descriptions() => string.Join(" | ", RrCards.All.Select(d => $"{d.Name}: {new RrCardInfo(d).Description}"));

        public static int Clear()
        {
            int n = RrCardEffects.Total;
            RrCardDraws.RemoveAll(Em);
            return n;
        }

        public static string ResetStats()
        {
            RrCardStats.Reset();
            return "ok";
        }

        // Fires a serve or a lost customer at a truck through the normal events (ApplyReputationEvents applies them).
        public static string Serve(int truck)
        {
            Entity e = Em.CreateEntity();
            Em.AddComponentData(e, new CRrServedEvent { Truck = truck });
            return "ok";
        }

        public static string Lose(int truck, bool transferredIn, bool variant)
        {
            Entity e = Em.CreateEntity();
            Em.AddComponentData(e, new CRrCustomerLostEvent { Truck = truck, TransferredIn = transferredIn, MovedTo = -1, Variant = variant });
            return "ok";
        }

        // The schedule over many simulated matches of finalDay days, with the real draw and the real rules: how many
        // drawn cards broke a rule (a non-easy card twice, two non-easy cards sharing a tag, a card on day 1, a slot's
        // difficulty not drawn when one was available), and what each day drew.
        public static Dictionary<string, object> Simulate(int finalDay, int matches)
        {
            var rng = new System.Random(12345);
            int violations = 0;
            int fallbacks = 0;
            var perDay = new SortedDictionary<int, Dictionary<RrCardDifficulty, int>>();
            var firstViolation = "";
            for (int m = 0; m < matches; m++)
            {
                var inPlay = new List<RrCard>();
                for (int day = 1; day <= finalDay + 1; day++)
                {
                    RrCards.Slot slot = RrCards.SlotFor(day, finalDay);
                    if (slot == RrCards.Slot.None)
                    {
                        continue;
                    }
                    RrCardDifficulty wanted = RrCards.Roll(slot, rng.NextDouble());
                    RrCard card = RrCards.Draw(wanted, inPlay, rng.NextDouble, out RrCardDifficulty from);
                    bool ok = card != RrCard.None && RrCards.Allowed(card, inPlay) && day > 1 && day <= finalDay;
                    if (from != wanted)
                    {
                        fallbacks++;
                    }
                    inPlay.Add(card);
                    ok &= TagClash(inPlay) == 0;
                    if (!ok)
                    {
                        violations++;
                        if (firstViolation.Length == 0)
                        {
                            firstViolation = $"match {m} day {day}: {card} with {string.Join(",", inPlay)}";
                        }
                    }
                    if (!perDay.TryGetValue(day, out Dictionary<RrCardDifficulty, int> counts))
                    {
                        counts = new Dictionary<RrCardDifficulty, int>();
                        perDay[day] = counts;
                    }
                    RrCardDifficulty d = RrCards.Def(card)?.Difficulty ?? RrCardDifficulty.None;
                    counts.TryGetValue(d, out int n);
                    counts[d] = n + 1;
                }
            }
            var days = new List<string>();
            var slots = new List<string>();
            for (int day = 1; day <= finalDay + 1; day++)
            {
                slots.Add($"{day}:{RrCards.SlotFor(day, finalDay)}");
                if (perDay.TryGetValue(day, out Dictionary<RrCardDifficulty, int> counts))
                {
                    days.Add($"{day}:" + string.Join("/", counts.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Value}")));
                }
            }
            return new Dictionary<string, object>
            {
                { "violations", violations },
                { "firstViolation", firstViolation },
                { "fallbacks", fallbacks },
                { "slots", string.Join(" ", slots) },
                { "draws", string.Join(" ", days) },
                { "daysDrawing", perDay.Count },
                { "lastDrawDay", perDay.Count > 0 ? perDay.Keys.Max() : 0 },
            };
        }

        // Pairs of non-easy cards in play that share a tag (must always be 0), or a non-easy card twice.
        public static int TagClash(List<RrCard> cards)
        {
            int clashes = 0;
            for (int i = 0; i < cards.Count; i++)
            {
                RrCardDef a = RrCards.Def(cards[i]);
                if (a == null || a.Difficulty == RrCardDifficulty.Easy || a.Difficulty == RrCardDifficulty.Fixed)
                {
                    continue;
                }
                for (int j = i + 1; j < cards.Count; j++)
                {
                    RrCardDef b = RrCards.Def(cards[j]);
                    if (b != null && b.Difficulty != RrCardDifficulty.Easy && b.Difficulty != RrCardDifficulty.Fixed && (a.Card == b.Card || a.Tag == b.Tag))
                    {
                        clashes++;
                    }
                }
            }
            return clashes;
        }

        // Appliances standing on any truck's apron (not carried).
        private static int ApronAppliances(EntityManager em)
        {
            RrLot lot = RrLot.Host(em);
            if (lot == null)
            {
                return 0;
            }
            int n = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CAppliance>(), ComponentType.ReadOnly<CPosition>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found)
                {
                    if (em.HasComponent<CHeldBy>(e))
                    {
                        continue;
                    }
                    lot.Locate(em.GetComponentData<CPosition>(e).Position, out RrArea area);
                    if (area == RrArea.Apron)
                    {
                        n++;
                    }
                }
            }
            return n;
        }

        // The speed vanilla's process lookup gives now (with the card patch) for the first good (item, appliance) process
        // pair in the game data, and the same lookup with the card patch bypassed.
        private static float SpeedProbe(out float baseSpeed, out string pair)
        {
            baseSpeed = 0f;
            pair = "";
            ProcessesView view = GameData.Main.ProcessesView;
            foreach (Appliance a in GameData.Main.Get<Appliance>())
            {
                foreach (Item item in GameData.Main.Get<Item>())
                {
                    ProcessSpeedCard.Bypass = true;
                    bool found = view.GetRelevantProcess(item.ID, a.ID, out ApplianceProcessPair raw);
                    ProcessSpeedCard.Bypass = false;
                    if (!found || raw.IsBad || raw.Speed <= 0f)
                    {
                        continue;
                    }
                    view.GetRelevantProcess(item.ID, a.ID, out ApplianceProcessPair scaled);
                    baseSpeed = raw.Speed;
                    pair = $"{item.name} on {a.name}";
                    return scaled.Speed;
                }
            }
            return 0f;
        }
    }
}
