using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using KitchenLib.DevUI;
using KitchenMods;
using RollingRivals.Cards;
using RollingRivals.Hatch;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Host-only dev actions behind the dev menu (RrDevMenu), public so MechChef's `call` runs the same code path:
    //  - Cards: put any card in play or take one out, live, in the running match (repeats and tag conflicts allowed; a
    //    conflicting card is starred), and copy the cards in play to devCards for the next match.
    //  - Window customer: served (its order is marked complete, so vanilla pays and RR counts the serve as usual) or
    //    failed (its window patience is set to run out, so it walks away and RR charges the loss as usual).
    //  - End the day now: the day ends as if the clock ran out, every customer still on the lot leaves without a
    //    reputation change, and night starts (RrDevEndDay). Not in sudden death, which has no day end.
    // Every method answers with a short line for the menu and the test logs.
    public static class RrDevActions
    {
        private static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        public const string ConflictWarning = "* = conflicts with another card in play (a non-easy card twice, or two non-easy cards with the same tag):"
            + " the draw never allows it, so the effects will likely be incompatible";

        private static bool InMatch(EntityManager em) => RRFeatures.IsMatch(em) && RrMatchRecord.TryGet(em, out SRrMatch m) && !m.Ended;

        // ---- Cards ----

        // Adds a card (name or id) to the running match now, as if drawn today (forced). Its effects apply at once
        // (RrCardDraws.Add); the HUD payload carries it to the clients' HUD and pause-menu card list.
        public static string AddCard(string card)
        {
            EntityManager em = Em;
            RrCard c = RrCards.Parse(card);
            if (c == RrCard.None)
            {
                return $"unknown card '{card}'";
            }
            if (!InMatch(em))
            {
                return "no RR match running";
            }
            bool conflict = Conflicts(c, RrCardDraws.Cards(em));
            RrCardDraws.Add(em, c, RrMatchRecord.Day(em), forced: true);
            string line = $"added {RrCards.Name(c)}{(conflict ? " * (conflicts with a card in play)" : "")}";
            Debug.Log($"[RR] Dev: {line}");
            return line;
        }

        // Takes one copy of a card out of the running match (the newest). The effects are recounted at once; letter
        // prices are set again if the card changed them. Tight Margins' reroll discount already given stays.
        public static string RemoveCard(string card)
        {
            EntityManager em = Em;
            RrCard c = RrCards.Parse(card);
            if (c == RrCard.None)
            {
                return $"unknown card '{card}'";
            }
            Entity found = Entity.Null;
            int foundDay = int.MinValue;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CRrCard>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    CRrCard rc = em.GetComponentData<CRrCard>(e);
                    if (rc.Card == (int)c && rc.Day >= foundDay)
                    {
                        found = e;
                        foundDay = rc.Day;
                    }
                }
            }
            if (found == Entity.Null)
            {
                return $"{RrCards.Name(c)} is not in play";
            }
            float priceBefore = RrCardEffects.LetterPriceFactor;
            em.DestroyEntity(found);
            RrCardEffects.SetCounts(RrCardDraws.Cards(em));
            if (!Mathf.Approximately(priceBefore, RrCardEffects.LetterPriceFactor))
            {
                RrCardDraws.Reprice(em);
            }
            string line = $"removed {RrCards.Name(c)}; effects: {RrCardEffects.Describe()}";
            Debug.Log($"[RR] Dev: {line}");
            return line;
        }

        public static string ClearCards()
        {
            EntityManager em = Em;
            int n = RrCardDraws.Cards(em).Count;
            float priceBefore = RrCardEffects.LetterPriceFactor;
            RrCardDraws.RemoveAll(em);
            if (!Mathf.Approximately(priceBefore, RrCardEffects.LetterPriceFactor))
            {
                RrCardDraws.Reprice(em);
            }
            Debug.Log($"[RR] Dev: removed all {n} cards in play");
            return $"removed {n} cards";
        }

        // Whether adding `card` to `inPlay` breaks the draw rule (RrCards.Allowed). Easy cards never conflict; the fixed
        // Sudden Death card conflicts outside sudden death only as a repeat.
        public static bool Conflicts(RrCard card, IEnumerable<RrCard> inPlay)
        {
            RrCardDef def = RrCards.Def(card);
            if (def == null || def.Difficulty == RrCardDifficulty.Easy)
            {
                return false;
            }
            if (def.Difficulty == RrCardDifficulty.Fixed)
            {
                return inPlay.Contains(card);
            }
            return !RrCards.Allowed(card, inPlay);
        }

        // Each card in play, starred when it clashes with another one in play.
        public static List<string> InPlayLines(EntityManager em)
        {
            List<RrCard> cards = RrCardDraws.Cards(em);
            var lines = new List<string>();
            for (int i = 0; i < cards.Count; i++)
            {
                var others = new List<RrCard>(cards);
                others.RemoveAt(i);
                lines.Add((Conflicts(cards[i], others) ? "* " : "") + RrCards.Name(cards[i]));
            }
            return lines;
        }

        // Test hook: the cards in play (starred as in the menu), whether the warning shows, the effects line, and devCards.
        public static Dictionary<string, object> CardsReport()
        {
            EntityManager em = Em;
            List<string> lines = InPlayLines(em);
            return new Dictionary<string, object>
            {
                { "inPlay", string.Join(",", lines) },
                { "count", lines.Count },
                { "starred", lines.Count(l => l.StartsWith("*")) },
                { "warning", lines.Any(l => l.StartsWith("*")) ? ConflictWarning : "" },
                { "effects", RrCardEffects.Describe() },
                { "total", RrCardEffects.Total },
                { "devCards", RrConfig.DevCards },
            };
        }

        // The cards in play become devCards, so the next match starts with them (empty clears it). Without a match,
        // clears devCards.
        public static string SaveCardsForNextMatch()
        {
            EntityManager em = Em;
            string list = RRFeatures.IsMatch(em) ? string.Join(",", RrCardDraws.Cards(em).Where(c => c != RrCard.SuddenDeath)) : "";
            RrConfig.SetDevCards(list);
            Debug.Log($"[RR] Dev: devCards for the next match: '{list}'");
            return $"next match starts with: {(list.Length == 0 ? "no cards" : list)}";
        }

        public static string AddDevCard(string card)
        {
            RrCard c = RrCards.Parse(card);
            if (c == RrCard.None)
            {
                return $"unknown card '{card}'";
            }
            string current = RrConfig.DevCards;
            RrConfig.SetDevCards(current.Length == 0 ? c.ToString() : current + "," + c);
            return $"devCards: {RrConfig.DevCards}";
        }

        public static string ClearDevCards()
        {
            RrConfig.SetDevCards("");
            return "devCards cleared";
        }

        // ---- The window customer ----

        // The truck's window customer gets its whole order: every main request is marked satisfied, so vanilla
        // GroupHandleAwaitingOrder pays it (per-truck money, cards, tips as usual) and ServeWindowCustomers counts the serve
        // and raises the reputation event. Only once it has ordered.
        public static string ServeWindow(int truck)
        {
            EntityManager em = Em;
            Entity group = WindowGroup(em, truck, out string why);
            if (group == Entity.Null)
            {
                return why;
            }
            if (!em.HasComponent<CGroupAwaitingOrder>(group) || !em.HasComponent<CWaitingForItem>(group))
            {
                return $"truck {truck}'s window customer hasn't ordered yet";
            }
            DynamicBuffer<CWaitingForItem> items = em.GetBuffer<CWaitingForItem>(group);
            int marked = 0;
            int reward = 0;
            for (int i = 0; i < items.Length; i++)
            {
                CWaitingForItem w = items[i];
                if (!w.Satisfied)
                {
                    w.Satisfied = true;
                    items[i] = w;
                    marked++;
                    // What vanilla GrantMoneyForSatisfactions adds for a delivered item (the item's reward); no item
                    // is delivered here, so that system never runs for it.
                    if (!w.IsSide && KitchenData.GameData.Main.TryGet(w.ItemID, out KitchenData.Item item))
                    {
                        reward += item.Reward;
                    }
                }
            }
            if (reward > 0 && em.HasComponent<CGroupReward>(group))
            {
                CGroupReward r = em.GetComponentData<CGroupReward>(group);
                r.Amount += reward;
                em.SetComponentData(group, r);
            }
            Debug.Log($"[RR] Dev: truck {truck}'s window customer served ({marked} requests marked complete, reward {reward})");
            return $"truck {truck}: window customer served";
        }

        // The truck's window customer walks away: its window patience runs out now, so vanilla UpdateCustomerImpatience
        // sends it off and WindowCustomerLost charges the loss (transfer, sudden death and cards as usual).
        public static string FailWindow(int truck)
        {
            EntityManager em = Em;
            Entity group = WindowGroup(em, truck, out string why);
            if (group == Entity.Null)
            {
                return why;
            }
            if (!em.HasComponent<CPatience>(group) || !em.GetComponentData<CPatience>(group).Active)
            {
                return $"truck {truck}'s window customer isn't waiting yet (no patience running)";
            }
            CPatience patience = em.GetComponentData<CPatience>(group);
            patience.RemainingTime = 0f;
            em.SetComponentData(group, patience);
            Debug.Log($"[RR] Dev: truck {truck}'s window customer fails (patience set to run out)");
            return $"truck {truck}: window customer fails";
        }

        private static Entity WindowGroup(EntityManager em, int truck, out string why)
        {
            why = "";
            bool day;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SIsDayTime>()))
            {
                day = !q.IsEmptyIgnoreFilter;
            }
            if (!InMatch(em) || !day)
            {
                why = "only during service in a running RR match";
                return Entity.Null;
            }
            Entity group = RrWindow.Customer(em, truck);
            if (group == Entity.Null || !em.HasComponent<CRrAtWindow>(group))
            {
                why = $"truck {truck} has no customer at its window";
                return Entity.Null;
            }
            if (em.HasComponent<CRrLeaving>(group) || em.HasComponent<CRrServed>(group) || em.HasComponent<CGroupLeaving>(group))
            {
                why = $"truck {truck}'s window customer is already leaving";
                return Entity.Null;
            }
            return group;
        }

        // Test hook: one truck's reputation, money, served/lost counts and window state, to check the actions' effects.
        public static Dictionary<string, object> TruckReport(int truck)
        {
            EntityManager em = Em;
            Entity e = RrTrucks.Find(em, truck);
            if (e == Entity.Null)
            {
                return new Dictionary<string, object> { { "found", false } };
            }
            CRrLine line = em.HasComponent<CRrLine>(e) ? em.GetComponentData<CRrLine>(e) : default;
            Entity group = RrWindow.Customer(em, truck);
            return new Dictionary<string, object>
            {
                { "found", true },
                { "rep", em.HasComponent<CRrReputation>(e) ? em.GetComponentData<CRrReputation>(e).Value : 0 },
                { "money", Economy.TruckMoney.Get(em, truck) },
                { "servedTotal", line.ServedTotal },
                { "lostTotal", line.LostTotal },
                { "windowCustomer", group != Entity.Null },
                { "windowOrdered", group != Entity.Null && em.HasComponent<CGroupAwaitingOrder>(group) },
                { "eliminated", em.HasComponent<CRrEliminated>(e) },
            };
        }

        // Test hook (screenshots): opens KitchenLib's DevUI (Ctrl+Shift+T) on the Rolling Rivals tab, through its private
        // fields (isEnabled, currentMenu, menus); false: closes it. Returns what it did.
        public static string ShowDevMenu(bool open)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            DevUIController ui = Object.FindObjectOfType<DevUIController>();
            if (ui == null)
            {
                return "no DevUIController";
            }
            FieldInfo enabled = typeof(DevUIController).GetField("isEnabled", flags);
            enabled?.SetValue(ui, open);
            if (!open)
            {
                return "closed";
            }
            // KitchenLib 0.9: the controller keeps its tabs in _uiList; the selected tab is a BaseUI-typed member of the
            // controller or of BaseUI (looked up by type, since it isn't named currentMenu any more).
            const BindingFlags every = flags | BindingFlags.Static;
            RrDevMenu rrMenu = null;
            if (typeof(DevUIController).GetField("_uiList", flags)?.GetValue(ui) is System.Collections.IEnumerable list)
            {
                foreach (object m in list)
                {
                    rrMenu ??= m as RrDevMenu;
                }
            }
            if (rrMenu != null)
            {
                foreach (System.Type t in new[] { typeof(DevUIController), typeof(BaseUI) })
                {
                    foreach (FieldInfo f in t.GetFields(every))
                    {
                        if (typeof(BaseUI).IsAssignableFrom(f.FieldType))
                        {
                            f.SetValue(f.IsStatic ? null : (t == typeof(DevUIController) ? ui : (object)rrMenu), rrMenu);
                            return $"open on Rolling Rivals ({t.Name}.{f.Name})";
                        }
                    }
                    foreach (PropertyInfo p in t.GetProperties(every))
                    {
                        if (typeof(BaseUI).IsAssignableFrom(p.PropertyType) && p.CanWrite)
                        {
                            p.SetValue(p.GetSetMethod(true).IsStatic ? null : (t == typeof(DevUIController) ? ui : (object)rrMenu), rrMenu);
                            return $"open on Rolling Rivals ({t.Name}.{p.Name})";
                        }
                    }
                }
                string members = string.Join(", ", typeof(BaseUI).GetFields(every).Select(f => $"{f.FieldType.Name} {f.Name}")
                    .Concat(typeof(DevUIController).GetProperties(every).Select(p => $"prop {p.PropertyType.Name} {p.Name}")));
                return $"open (RR tab found, no selection member; BaseUI fields / controller props: {members})";
            }
            FieldInfo current = typeof(DevUIController).GetField("currentMenu", flags);
            FieldInfo menus = typeof(DevUIController).GetField("menus", flags);
            if (current == null || menus == null || !(menus.GetValue(ui) is System.Collections.IEnumerable all))
            {
                string fields = string.Join(", ", typeof(DevUIController).GetFields(flags | BindingFlags.Static).Select(f => $"{f.FieldType.Name} {f.Name}"));
                return $"open (tab not selected; DevUIController fields: {fields})";
            }
            int index = 0;
            foreach (object m in all)
            {
                object menu = m;
                if (menu != null && !(menu is RrDevMenu) && menu.GetType().GetProperty("Value") is PropertyInfo value)
                {
                    menu = value.GetValue(menu);
                }
                if (menu is RrDevMenu rr)
                {
                    if (current.FieldType.IsInstanceOfType(rr))
                    {
                        current.SetValue(ui, rr);
                    }
                    else if (current.FieldType == typeof(int))
                    {
                        current.SetValue(ui, index);
                    }
                    else if (current.FieldType == typeof(string))
                    {
                        current.SetValue(ui, rr.ButtonName);
                    }
                    return $"open on Rolling Rivals (currentMenu {current.FieldType.Name})";
                }
                index++;
            }
            return $"open (no RR tab in menus {menus.FieldType.Name})";
        }

        // ---- End the day ----

        // Asks RrDevEndDay to end the day now. Refused outside service and in sudden death (no day end there: the match
        // goes on until one truck is left).
        public static string EndDay()
        {
            EntityManager em = Em;
            if (!InMatch(em) || !RrPhases.TryGet(em, out SRrPhase phase) || phase.Phase != RrPhase.Service)
            {
                return "only during service in a running RR match";
            }
            RrMatchRecord.TryGet(em, out SRrMatch match);
            if (match.SuddenDeath)
            {
                return "not in sudden death (it has no day end; it ends when one truck is left)";
            }
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SIsDayTime>()))
            {
                if (q.IsEmptyIgnoreFilter)
                {
                    return "the day is already over";
                }
            }
            Entity e = em.CreateEntity();
            em.AddComponent<CRrDevEndDayRequest>(e);
            Debug.Log("[RR] Dev: end the day now requested");
            return "ending the day";
        }
    }

    // Request (dev menu, RrDevActions.EndDay): end the current day now.
    public struct CRrDevEndDayRequest : IComponentData, IModComponent
    {
    }

    // Host: ends the day for CRrDevEndDayRequest. The clock is set to closing time (no more arrivals), every RR customer
    // group still on the lot is sent away without a reputation change (RrWindow.SendAway), and vanilla AdvanceTime is
    // told to end the day at once (SIsDebugSpeedrun, as MechChef's end_day does) until night starts; then RrMatchFlow's
    // usual day end runs (Catering Job, banner, final day result). Dropped if the day can't end (sudden death, no match).
    public class RrDevEndDay : RestaurantSystem, IModSystem
    {
        private EntityQuery _requests;
        private EntityQuery _customers;
        private bool _speedrunAdded;

        protected override void Initialise()
        {
            base.Initialise();
            _requests = GetEntityQuery(typeof(CRrDevEndDayRequest));
            _customers = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer) },
                None = new ComponentType[] { typeof(CRrLeaving), typeof(CGroupLeaving) },
            });
        }

        protected override void OnUpdate()
        {
            if (_requests.IsEmpty)
            {
                return;
            }
            bool can = RRFeatures.IsMatch(EntityManager) && Require(out SRrMatch match) && !match.Ended && !match.SuddenDeath;
            if (!can || Has<SIsNightTime>())
            {
                EntityManager.DestroyEntity(_requests);
                if (_speedrunAdded)
                {
                    Clear<SIsDebugSpeedrun>();
                    _speedrunAdded = false;
                }
                Debug.Log(can ? "[RR] Dev: the day is over (night)" : "[RR] Dev: end of day dropped (no running match, or sudden death)");
                return;
            }
            if (Require(out STime time) && time.TimeOfDayUnbounded < 1f)
            {
                time.TimeOfDayUnbounded = 1f;
                Set(time);
            }
            int sent = 0;
            using (NativeArray<Entity> groups = _customers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity g in groups)
                {
                    RrWindow.SendAway(EntityManager, g, "dev: the day ends now");
                    sent++;
                }
            }
            if (!Has<SIsDebugSpeedrun>())
            {
                Set(new SIsDebugSpeedrun());
                _speedrunAdded = true;
                Debug.Log($"[RR] Dev: ending the day now ({sent} customer groups sent away without a reputation change)");
            }
        }
    }
}
