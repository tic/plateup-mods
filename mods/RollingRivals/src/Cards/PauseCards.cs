using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using KitchenData;
using RollingRivals.Hud;
using UnityEngine;

namespace RollingRivals.Cards
{
    // v0.2.1-D (user direction 2026-12-01): RR cards look like vanilla cards. An RR card as vanilla's ICard, so vanilla's
    // card element (KC UnlockCardElement: title, icon, description, flavour line, coloured header) and the pause menu's
    // deck viewer (CardListMenu / DeckViewerElement) draw it as they draw any vanilla card. CardType Default and no
    // Unlock, so every filter of the deck viewer accepts it; GetInfoString adds nothing for a non-dish.
    public sealed class RrCardInfo : ICard
    {
        private const int IdBase = 0x52520000;

        public RrCardInfo(RrCardDef def)
        {
            Def = def;
        }

        public RrCardDef Def { get; }

        public string Name => Def.Name;

        public string FlavourText => Def.Difficulty == RrCardDifficulty.Fixed
            ? "Rolling Rivals: added when sudden death starts"
            : $"Rolling Rivals card, {Def.Difficulty.ToString().ToLowerInvariant()}{(Def.Difficulty == RrCardDifficulty.Easy ? ": can come up again and stack" : "")}";

        // Effects written as whole sentences (cards set 2, Food Snobs) already end in "." or ".)".
        public string Description => Def.Difficulty == RrCardDifficulty.Fixed ? Def.Effect
            : Capitalised(Def.Effect) + (Def.Effect.EndsWith(".") || Def.Effect.EndsWith(")") ? "" : ".");

        public Unlock.RewardLevel ExpReward => Unlock.RewardLevel.None;

        public int CardID => IdBase + (int)Def.Card;

        public CardType CardType => CardType.Default;

        // The header colour by difficulty: easy green, medium yellow, hard orange, extreme red, sudden death purple.
        public Color Colour
        {
            get
            {
                switch (Def.Difficulty)
                {
                    case RrCardDifficulty.Easy: return new Color(0.35f, 0.7f, 0.35f);
                    case RrCardDifficulty.Medium: return new Color(0.9f, 0.75f, 0.2f);
                    case RrCardDifficulty.Hard: return new Color(0.92f, 0.5f, 0.15f);
                    case RrCardDifficulty.Extreme: return new Color(0.85f, 0.2f, 0.2f);
                    default: return new Color(0.55f, 0.3f, 0.75f);
                }
            }
        }

        // Vanilla's card icon is a TextMeshPro text; a difficulty letter (S for sudden death).
        public string Icon => Def.Difficulty == RrCardDifficulty.Fixed ? "S" : Def.Difficulty.ToString().Substring(0, 1);

        private static readonly Dictionary<RrCard, RrCardInfo> Cache = new Dictionary<RrCard, RrCardInfo>();

        public static RrCardInfo For(RrCard card)
        {
            if (!Cache.TryGetValue(card, out RrCardInfo info))
            {
                RrCardDef def = RrCards.Def(card);
                info = def == null ? null : new RrCardInfo(def);
                Cache[card] = info;
            }
            return info;
        }

        private static string Capitalised(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }

    // The pause menu: RR's cards in play (from this machine's HUD payload, so clients have them) are kept in vanilla's
    // GameInfo.AllCurrentCards, the list vanilla MainMenu checks for its "Active cards" button and CardListMenu shows. It
    // is rebuilt by KR GameInfoTransferView.UpdateData (vanilla's own cards; none in a match), so RR's are put back after
    // every rebuild, every HUD payload, and just before the pause menu builds its buttons.
    public static class RrPauseCards
    {
        public static void Sync()
        {
            List<ICard> list = GameInfo.AllCurrentCards;
            list.RemoveAll(c => c is RrCardInfo);
            HudState s = RrHudClient.State;
            if (s == null || !s.InMatch)
            {
                return;
            }
            foreach (HudCard c in s.Cards)
            {
                RrCardInfo info = RrCardInfo.For((RrCard)c.Card);
                if (info != null)
                {
                    list.Add(info);
                }
            }
        }

        // Test hook data: the RR cards in vanilla's list, by name.
        public static List<string> Names()
        {
            var names = new List<string>();
            foreach (ICard c in GameInfo.AllCurrentCards)
            {
                if (c is RrCardInfo)
                {
                    names.Add(c.Name);
                }
            }
            return names;
        }
    }

    [HarmonyPatch(typeof(MainMenu), nameof(MainMenu.Setup))]
    public static class RrCardsInPauseMenu
    {
        public static void Prefix() => RrPauseCards.Sync();
    }

    [HarmonyPatch(typeof(GameInfoTransferView), "UpdateData")]
    public static class RrCardsAfterGameInfo
    {
        public static void Postfix() => RrPauseCards.Sync();
    }

    // Test hooks: opens vanilla's pause view straight on its card list (CardListMenu) for this machine's first local
    // player, the way the pause button does (LocalMenuView CreateForPlayer, SetPlayer, SetMenu), and closes it again.
    public static class PauseCardsView
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Type Base = typeof(LocalMenuView<MenuAction>);
        private static readonly MethodInfo CreateForPlayer = Base.GetMethod("CreateForPlayer", Flags);
        private static readonly MethodInfo SetPlayer = Base.GetMethod("SetPlayer", Flags);
        private static readonly MethodInfo SetMenu = Base.GetMethod("SetMenu", Flags);

        public static string Open(int player)
        {
            RrPauseCards.Sync();
            PlayerPauseView view = UnityEngine.Object.FindObjectOfType<PlayerPauseView>();
            if (view == null || CreateForPlayer == null || SetPlayer == null || SetMenu == null)
            {
                return "no pause view";
            }
            CreateForPlayer.Invoke(view, new object[] { player });
            SetPlayer.Invoke(view, new object[] { player });
            SetMenu.Invoke(view, new object[] { typeof(CardListMenu), false, false });
            return "open";
        }

        public static string Close()
        {
            UnityEngine.Object.FindObjectOfType<PlayerPauseView>()?.Hide();
            return "closed";
        }
    }
}
