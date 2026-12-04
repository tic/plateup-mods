using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using RollingRivals.Cards;
using RollingRivals.Economy;
using RollingRivals.Lines;
using RollingRivals.Recipes;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // One modifier of a dev stat: a named source (a card, the day, a config value) that multiplies or adds to the value.
    public readonly struct RrStatMod
    {
        public readonly string Source;
        public readonly float Value;
        public readonly bool IsAdd;

        private RrStatMod(string source, float value, bool isAdd)
        {
            Source = source;
            Value = value;
            IsAdd = isAdd;
        }

        public static RrStatMod Mul(string source, float factor) => new RrStatMod(source, factor, false);

        public static RrStatMod Add(string source, float amount) => new RrStatMod(source, amount, true);

        // Neutral modifiers (x1, +0) are hidden in the panel.
        public bool Neutral => IsAdd ? Mathf.Abs(Value) < 1e-6f : Mathf.Abs(Value - 1f) < 1e-6f;

        public override string ToString() => IsAdd ? $"{(Value >= 0 ? "+" : "")}{Value:0.###} {Source}" : $"x{Value:0.###} {Source}";
    }

    // One row of the panel: base, the modifiers applied in order, and the effective value the gameplay code returns.
    // Mismatch: base with the modifiers applied is not the effective value, i.e. a factor the gameplay code applies has
    // no row modifier (or the other way round). Text rows have no numbers.
    public sealed class RrStatRow
    {
        public string Section;
        public string Name;
        public int Truck = -1;
        public float Base;
        public float Effective;
        public string Unit = "";
        public List<RrStatMod> Mods = new List<RrStatMod>();
        public string Text;
        public bool Mismatch;

        public string Key => RrDevStats.KeyOf(Name);

        public string Format(float v) => Unit == "%" ? $"{v * 100f:0.##}%" : Unit == "s" ? $"{v:0.0}s" : $"{v:0.###}{Unit}";

        public string ModsText => string.Join("  ", Mods.Where(m => !m.Neutral).Select(m => m.ToString()));
    }

    // Passed to each stat provider. Truck is -1 for the global providers; TruckEntity is that truck's entity otherwise.
    public sealed class RrStatContext
    {
        public EntityManager Em;
        public SRrMatch Match;
        public int Day;
        public int Truck = -1;
        public Entity TruckEntity = Entity.Null;
        internal string Section;
        internal List<RrStatRow> Rows;

        // A number with its base, the modifiers that make it, and the effective value read from the gameplay code.
        public void Row(string name, float baseValue, float effective, string unit, params RrStatMod[] mods)
        {
            var row = new RrStatRow { Section = Section, Name = name, Truck = Truck, Base = baseValue, Effective = effective, Unit = unit ?? "" };
            row.Mods.AddRange(mods);
            float v = baseValue;
            foreach (RrStatMod m in mods)
            {
                v = m.IsAdd ? v + m.Value : v * m.Value;
            }
            row.Mismatch = Mathf.Abs(v - effective) > Mathf.Max(1e-4f, Mathf.Abs(effective) * 1e-3f);
            Rows.Add(row);
        }

        // A plain line (a list, a state).
        public void Text(string name, string value) =>
            Rows.Add(new RrStatRow { Section = Section, Name = name, Truck = Truck, Text = value });

        // "Rush Hour x2, Slow Day" for the given cards in play; "cards" when none is.
        public static string Cards(params RrCard[] cards)
        {
            List<string> parts = new List<string>();
            foreach (RrCard c in cards)
            {
                int n = RrCardEffects.Of(c);
                if (n > 0)
                {
                    parts.Add(n > 1 ? $"{RrCards.Name(c)} x{n}" : RrCards.Name(c));
                }
            }
            return parts.Count == 0 ? "cards" : string.Join(", ", parts);
        }
    }

    // The dev stats panel's data (host, in a match): a registry of stat providers, each adding rows to a section, run
    // every refresh. Global providers run once; per-truck providers once per truck (section "Truck N"). Every value is
    // read from the getter the gameplay code uses (ArrivalRules, RrPatience, RrCardEffects, TruckMoney.PaymentFactor,
    // ReputationRules, ...), never a copy of its formula; the modifiers name the factors so the panel can show where a
    // number comes from, and a row whose modifiers don't multiply out to the effective value is flagged.
    //
    // Adding a row (one line, e.g. from a new card's file):
    //   RrDevStats.Global("Customers", c => c.Row("Thief chance", 0f, Thieves.Chance, "%", RrStatMod.Add(RrStatContext.Cards(RrCard.Thieves), Thieves.Chance)));
    //   RrDevStats.PerTruck(c => c.Row("Customer cut", 1f, Rep.CustomerCut(c.Em, c.Truck), "x", RrStatMod.Mul("Reputation Matters", Rep.CustomerCut(c.Em, c.Truck))));
    // Register once (a static constructor or the mod's OnPostActivate); the panel and the test hook pick it up.
    public static class RrDevStats
    {
        private static readonly List<(string Section, Action<RrStatContext> Provider)> GlobalProviders = new List<(string, Action<RrStatContext>)>();
        private static readonly List<Action<RrStatContext>> TruckProviders = new List<Action<RrStatContext>>();
        private static bool _builtIn;
        private static bool? _shown;

        // Whether the panel draws: the dev menu's toggle, else the devStatsPanel setting.
        public static bool Shown
        {
            get => _shown ?? RrConfig.DevStatsPanel;
            set => _shown = value;
        }

        public static readonly HashSet<string> Collapsed = new HashSet<string>();

        public static void Global(string section, Action<RrStatContext> provider)
        {
            BuiltIn();
            GlobalProviders.Add((section, provider));
        }

        public static void PerTruck(Action<RrStatContext> provider)
        {
            BuiltIn();
            TruckProviders.Add(provider);
        }

        // Every row now, globals first, then per truck. Empty when no RR match runs on this machine (clients).
        public static List<RrStatRow> Collect(EntityManager em)
        {
            BuiltIn();
            var rows = new List<RrStatRow>();
            if (!RrMatchRecord.TryGet(em, out SRrMatch match))
            {
                return rows;
            }
            var c = new RrStatContext { Em = em, Match = match, Day = RrMatchRecord.Day(em), Rows = rows };
            foreach ((string section, Action<RrStatContext> provider) in GlobalProviders)
            {
                c.Section = section;
                Run(provider, c);
            }
            for (int i = 0; i < match.TruckCount; i++)
            {
                c.Truck = i;
                c.TruckEntity = RrTrucks.Find(em, i);
                if (c.TruckEntity == Entity.Null)
                {
                    continue;
                }
                string state = RrTrucks.IsEliminated(em, c.TruckEntity) ? ", out" : RrTrucks.IsCrewed(em, c.TruckEntity) ? "" : ", uncrewed";
                c.Section = $"Truck {i}{state}";
                foreach (Action<RrStatContext> provider in TruckProviders)
                {
                    Run(provider, c);
                }
            }
            return rows;
        }

        private static void Run(Action<RrStatContext> provider, RrStatContext c)
        {
            try
            {
                provider(c);
            }
            catch (Exception e)
            {
                c.Text("provider error", e.GetType().Name + ": " + e.Message);
            }
        }

        // "Window patience" -> "windowPatience" (the test hook's keys).
        public static string KeyOf(string name)
        {
            string[] words = name.Split(new[] { ' ', '-', '/', '(', ')', ',', '.' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Concat(words.Select((w, i) => i == 0 ? w.ToLowerInvariant() : char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant()));
        }

        // The built-in rows. Order is the panel's order.
        private static void BuiltIn()
        {
            if (_builtIn)
            {
                return;
            }
            _builtIn = true;

            AddGlobal("Cards", c =>
            {
                List<RrCard> cards = RrCardDraws.Cards(c.Em);
                string list = string.Join(", ", cards.GroupBy(x => x).Select(g => g.Count() > 1 ? $"{RrCards.Name(g.Key)} x{g.Count()}" : RrCards.Name(g.Key)));
                c.Text("In play", cards.Count == 0 ? "none" : list);
            });

            AddGlobal("Customers", c =>
            {
                int serving = CustomerArrivals.ServingTrucks(c.Em, c.Match.TruckCount);
                float perTruck = RrConfig.BaseCustomersPerTruck / 100f * 60f;
                c.Row("Arrivals /min", perTruck, ArrivalRules.PerSecond(c.Day, serving) * 60f, "/min",
                    RrStatMod.Mul($"{serving} trucks", serving),
                    RrStatMod.Mul("volume", RrConfig.CustomerVolume),
                    RrStatMod.Mul($"day {c.Day}", ArrivalRules.DayFactor(c.Day)),
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.RushHour, RrCard.SlowDay), RrCardEffects.CustomerFactor));
                if (c.Match.SuddenDeath)
                {
                    c.Text("Sudden death", $"{ArrivalRules.SuddenDeathPerSecond(c.Match.SuddenDeathElapsed, c.Match.FinalDay, serving) * 60f:0.##}/min"
                        + $" (one per truck every {ArrivalRules.SuddenDeathInterval(c.Match.SuddenDeathElapsed, c.Match.FinalDay):0.0}s; replaces the rate)");
                }
                float dayLength = DayLength(c.Em);
                c.Row("Customers today", ArrivalRules.PerSecond(c.Day, serving), ArrivalRules.PerDay(c.Day, serving, dayLength), "",
                    RrStatMod.Mul("s of service", dayLength));
                float transfer = RrConfig.TransferChance;
                float eff = RrCardEffects.TransferChance(transfer);
                c.Row("Transfer chance", transfer, eff, "%", RrStatMod.Add(RrStatContext.Cards(RrCard.FickleCrowd, RrCard.HotPotato), eff - transfer));
                if (RrConfig.Persuasion)
                {
                    c.Text("Persuasion", $"{PersuadeCustomers.Chance(1f) * 100f:0.##}%/s at full line patience, {PersuadeCustomers.Chance(0f) * 100f:0.##}%/s at none,"
                        + $" range {RrConfig.PersuasionRange:0.#} tiles{(RrConfig.DevPersuasionChance >= 0f ? " (dev override)" : "")}");
                }
                else
                {
                    c.Text("Persuasion", "off");
                }
                float variant = RrConfig.VariantOrderChance;
                float variantEff = RrCardEffects.VariantChance(variant);
                c.Row("Variant order chance", variant, variantEff, "%", RrStatMod.Add(RrStatContext.Cards(RrCard.AdventurousEaters), variantEff - variant));
            });

            AddGlobal("Patience", c =>
            {
                c.Row("Card patience factor", 1f, RrCardEffects.PatienceFactor, "x",
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.ShortFuse, RrCard.EasygoingCrowd, RrCard.SkeletonCrew), RrCardEffects.PatienceFactor));
                c.Row("Ordering time factor", 1f, RrCardEffects.OrderTimeFactor, "x",
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.Indecisive), RrCardEffects.OrderTimeFactor));
                c.Row("Sudden death squeeze", 1f, RrPatience.Scale(c.Em), "x", RrStatMod.Mul("sudden death", RrPatience.Scale(c.Em)));
                c.Text("Step-up bonus", $"+{RrConfig.StepUpPatienceBonus * 100f:0}% of a window bar (at most full)");
                c.Text("Lone-truck drain", LoneTruckDrain.LoneTruck >= 0
                    ? $"truck {LoneTruckDrain.LoneTruck} x{LoneTruckDrain.Factor(LoneTruckDrain.LoneTruck):0.##} ({LoneTruckDrain.Elapsed:0}s)"
                    : LoneTruckDrain.Closed ? $"closed, {LoneTruckDrain.TrucksWaiting} trucks waiting" : "not closed");
            });

            AddGlobal("Appliances", c =>
            {
                c.Row("Process speed", 1f, RrCardEffects.SpeedFactor, "x",
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.FaultyWiring, RrCard.FaultyEquipment), RrCardEffects.SpeedFactor));
                c.Text("Apron appliances", RrCardEffects.ApronOff ? "broken in service (Nothing Under the Sun)" : "working");
            });

            AddGlobal("Payment", c =>
            {
                c.Row("Card payment factor", 1f, RrCardEffects.PaymentFactor, "x",
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.SlowDay, RrCard.Inflation, RrCard.TightMargins), RrCardEffects.PaymentFactor));
                c.Row("Promo chance (x0.5)", 0f, RrCardEffects.PromoChance, "%", RrStatMod.Add(RrStatContext.Cards(RrCard.PromoCodes), RrCardEffects.PromoChance));
                c.Row("Tip chance (x2)", 0f, RrCardEffects.TipChance, "%", RrStatMod.Add(RrStatContext.Cards(RrCard.BigTippers), RrCardEffects.TipChance));
                c.Text("Catering Job", RrCardEffects.Catering ? "window pays nothing, paid at night" : "no");
            });

            AddGlobal("Shop", c =>
            {
                c.Row("Letter price factor", 1f, RrCardEffects.LetterPriceFactor, "x",
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.Inflation, RrCard.PriceGouging), RrCardEffects.LetterPriceFactor));
            });

            AddGlobal("Reputation", c =>
            {
                c.Row("Loss penalty", RrConfig.CustomerLostPenalty, ReputationRules.LossPenalty(false), "",
                    RrStatMod.Add(RrStatContext.Cards(RrCard.BadReviews), RrCardEffects.LossBonus),
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.FoodCritics, RrCard.HighStakes), RrCardEffects.LossMultiplier));
                c.Row("Loss (transferred in)", RrConfig.TransferredCustomerLostPenalty, ReputationRules.LossPenalty(true), "",
                    RrStatMod.Add(RrStatContext.Cards(RrCard.BadReviews), RrCardEffects.LossBonus),
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.FoodCritics, RrCard.HighStakes), RrCardEffects.LossMultiplier));
                c.Row("Loss (variant order)", ReputationRules.LossPenalty(false), ReputationRules.LossPenalty(false, true), "",
                    RrStatMod.Add(RrStatContext.Cards(RrCard.PickyEaters), RrCardEffects.VariantLossExtra));
                if (RrCardEffects.FoodSnobs)
                {
                    c.Text("Food Snobs", $"{RrConfig.FoodSnobsChance * 100f:0}% of served customers leave without paying (no rep change, may move truck)");
                }
                // Cards set 2 (one line each, see "How to add a row").
                if (RrCardEffects.DoubleDipper)
                {
                    c.Text("Double Dipper", $"{RrConfig.DoubleDipperChance * 100f:0}% of served customers join another truck's line (once)");
                }
                if (RrCardEffects.BadNeighbors)
                {
                    c.Text("Bad Neighbors", $"other trucks lose {RrConfig.BadNeighborsLoss} when one loses a customer");
                }
                if (RrCardEffects.RoughStart)
                {
                    c.Text("Rough Start", $"-{RrConfig.RoughStartPerDay} x day at day start (not below 1)");
                }
                if (RrCardEffects.Thieves)
                {
                    c.Text("5 Finger Discount", $"{RrConfig.ThiefChance * 100f:0.#}% per {RrConfig.ThiefRollSeconds:0}s, thief speed x{RrConfig.ThiefSpeed:0.##}");
                }
                if (RrCardEffects.EatAnything)
                {
                    c.Text("I'll Eat Anything", $"wrong dish pays {RrConfig.EatAnythingPayment * 100f:0}%");
                }
                if (RrCardEffects.StickySituation)
                {
                    c.Text("Sticky Situation", "medium mess on every free kitchen/apron tile at day start");
                }
            });

            TruckProviders.Add(c =>
            {
                int i = c.Truck;
                int rep = c.Em.GetComponentData<CRrReputation>(c.TruckEntity).Value;
                float reward = RrHandicap.RewardFactor(c.Em, i);
                c.Text("Reputation", $"{rep} / {RrConfig.MaxReputation}, money {TruckMoney.Get(c.Em, i)}, reroll {TruckMoney.RerollCost(c.Em, i)}");
                if (RrCardEffects.ReputationMatters)
                {
                    float repShare = RrCardEffects.CustomerShare(rep);
                    c.Row("Customer share", 1f, repShare, "%", RrStatMod.Mul("Reputation Matters", repShare));
                }

                // Expected customers today: the day's total x this truck's share of the customer weights (line lengths
                // ignored; RrLines.ChooseTruck also divides by them).
                int serving = CustomerArrivals.ServingTrucks(c.Em, c.Match.TruckCount);
                float total = 0f;
                for (int t = 0; t < c.Match.TruckCount; t++)
                {
                    total += RrLines.CustomerWeight(c.Em, t);
                }
                float weight = RrLines.CustomerWeight(c.Em, i);
                float share = total > 0f ? weight / total : 0f;
                float perDay = ArrivalRules.PerDay(c.Day, serving, DayLength(c.Em));
                c.Row("Expected customers", perDay, perDay * share, "", RrStatMod.Mul($"share (weight {weight:0.##} of {total:0.##})", share));

                int dish = c.Em.GetComponentData<CRrTruck>(c.TruckEntity).Dish;
                RrStatMod recipe = RrStatMod.Mul($"recipe {RrPatience.Stars(dish)}*", RrPatience.RecipeBonus(dish));
                RrStatMod squeeze = RrStatMod.Mul("sudden death", RrPatience.Scale(c.Em));
                RrStatMod cards = RrStatMod.Mul(RrStatContext.Cards(RrCard.ShortFuse, RrCard.EasygoingCrowd, RrCard.SkeletonCrew), RrCardEffects.PatienceFactor);
                RrStatMod lone = RrStatMod.Mul("lone-truck drain", 1f / LoneTruckDrain.Factor(i));
                c.Row("Window patience", RrConfig.WindowPatienceSeconds, RrPatience.WindowSeconds(c.Em, c.TruckEntity), "s", recipe, squeeze, cards, lone);
                c.Row("Line patience", RrConfig.LinePatienceSeconds, RrPatience.LineSeconds(c.Em, c.TruckEntity), "s", recipe, squeeze, cards, lone);

                c.Row("Payment factor", RrConfig.PaymentMultiplier, TruckMoney.PaymentFactor(c.Em, i, false), "x",
                    RrStatMod.Mul("short-handed", reward),
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.SlowDay, RrCard.Inflation, RrCard.TightMargins), RrCardEffects.PaymentFactor));
                c.Row("Serve gain", RrConfig.ReputationPerServe, ReputationRules.AfterServe(0, reward), "",
                    RrStatMod.Add(RrStatContext.Cards(RrCard.WordOfMouth), RrCardEffects.ServeBonus),
                    RrStatMod.Mul(RrStatContext.Cards(RrCard.HighStakes), RrCardEffects.GainMultiplier),
                    RrStatMod.Mul("short-handed", reward));

                List<DishVariants.Variant> variants = TruckVariants.Enabled(c.Em, i, out _);
                c.Text("Variants", variants.Count == 0 ? "none" : string.Join(", ", variants.Select(v => DishVariants.ItemName(v.Ingredient)))
                    + $" (pay x{RrConfig.VariantPaymentMultiplier:0.##})");
            });
        }

        private static void AddGlobal(string section, Action<RrStatContext> provider) => GlobalProviders.Add((section, provider));

        private static float DayLength(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<STime>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<STime>().DayLength : 0f;
        }

        // ---- Test hooks (MechChef's `call`) ----

        // Every row: { global: { section: { key: row } }, trucks: [ { key: row } ], mismatches, rows }. A row is
        // { base, effective, mods, mismatch } or { text }.
        public static Dictionary<string, object> Report()
        {
            List<RrStatRow> rows = Collect(World.DefaultGameObjectInjectionWorld.EntityManager);
            var global = new Dictionary<string, object>();
            var trucks = new List<Dictionary<string, object>>();
            var mismatches = new List<string>();
            foreach (RrStatRow r in rows)
            {
                Dictionary<string, object> target;
                if (r.Truck < 0)
                {
                    if (!global.TryGetValue(r.Section, out object s))
                    {
                        s = new Dictionary<string, object>();
                        global[r.Section] = s;
                    }
                    target = (Dictionary<string, object>)s;
                }
                else
                {
                    while (trucks.Count <= r.Truck)
                    {
                        trucks.Add(new Dictionary<string, object>());
                    }
                    target = trucks[r.Truck];
                }
                target[r.Key] = r.Text != null
                    ? new Dictionary<string, object> { ["text"] = r.Text }
                    : new Dictionary<string, object> { ["base"] = r.Base, ["effective"] = r.Effective, ["mods"] = r.ModsText, ["mismatch"] = r.Mismatch };
                if (r.Mismatch)
                {
                    mismatches.Add($"{r.Section}/{r.Name}");
                }
            }
            return new Dictionary<string, object>
            {
                ["shown"] = Shown,
                ["rows"] = rows.Count,
                ["global"] = global,
                ["trucks"] = trucks,
                ["mismatches"] = string.Join(",", mismatches),
                ["drawnRows"] = RrDevStatsPanel.DrawnRows,
            };
        }

        // Shows or hides the panel (the dev menu's toggle). Returns the new state.
        public static bool SetShown(bool shown)
        {
            Shown = shown;
            return Shown;
        }

        // Collapses or expands a section by name ("Customers", "Truck 1"; a truck section matches by its start).
        public static string SetCollapsed(string section, bool collapsed)
        {
            if (collapsed)
            {
                Collapsed.Add(section);
            }
            else
            {
                Collapsed.Remove(section);
            }
            return string.Join(",", Collapsed);
        }
    }
}
