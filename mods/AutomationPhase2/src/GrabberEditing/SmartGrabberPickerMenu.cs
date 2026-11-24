using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Controllers;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using UnityEngine;

namespace AutomationPhase2.GrabberEditing
{
    // What the open picker shows, shared between the view (which owns the network side) and the menu. Lives only on the
    // machine of the player who is picking.
    public class PickerSession
    {
        public static PickerSession Current;

        public readonly int Session;
        public readonly int Player;
        public readonly HashSet<int> Available;
        private readonly Action<int, bool> _answer;

        public int Grabbing;
        public PickerTab Tab = PickerTab.All;
        public bool ShowAll;
        public int Page;

        public PickerSession(int session, int player, int grabbing, int[] available, Action<int, bool> answer)
        {
            Session = session;
            Player = player;
            Grabbing = grabbing;
            Available = new HashSet<int>(available ?? Array.Empty<int>());
            _answer = answer;
        }

        public void Answer(int itemId, bool cancelled) => _answer(itemId, cancelled);
    }

    // Opens a menu inside the vanilla pause view (PlayerPauseView) for one local player, the same way the pause button
    // does (CreateForPlayer, SetPlayer), then switches straight to our menu, which KitchenLib added to the pause view's
    // menus (PauseMenuPreferencesesMenu.RegisterUsableMenu). The pause view brings the game's own menu navigation for
    // controller, keyboard and mouse, the player-coloured panel, and locks input while it's open.
    public static class PauseMenuBridge
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Type Base = typeof(LocalMenuView<MenuAction>);
        private static readonly MethodInfo CreateForPlayer = Base.GetMethod("CreateForPlayer", Flags);
        private static readonly MethodInfo SetPlayer = Base.GetMethod("SetPlayer", Flags);
        private static readonly MethodInfo SetMenu = Base.GetMethod("SetMenu", Flags);
        private static readonly FieldInfo ActivePlayer = Base.GetField("ActivePlayer", Flags);
        private static readonly FieldInfo IsDismissed = Base.GetField("IsDismissed", Flags);
        private static readonly FieldInfo ActiveMenuStack = Base.GetField("ActiveMenuStack", Flags);

        private static PlayerPauseView _view;

        private static PlayerPauseView View
        {
            get
            {
                if (_view == null)
                {
                    _view = UnityEngine.Object.FindObjectOfType<PlayerPauseView>();
                }
                return _view;
            }
        }

        private static bool Ready => CreateForPlayer != null && SetPlayer != null && SetMenu != null
            && ActivePlayer != null && IsDismissed != null && ActiveMenuStack != null;

        public static bool Open(int player, Type menu)
        {
            PlayerPauseView view = View;
            if (!Ready || view == null || InputSourceIdentifier.DefaultInputSource == null)
            {
                return false;
            }
            if ((int)ActivePlayer.GetValue(view) != 0 && !(bool)IsDismissed.GetValue(view))
            {
                return false;
            }
            CreateForPlayer.Invoke(view, new object[] { player });
            SetPlayer.Invoke(view, new object[] { player });
            // Replace the pause main menu at the bottom of the stack, so Back closes the pause view (a cancel).
            SetMenu.Invoke(view, new object[] { menu, false, true });
            if (!IsShowing(player, menu))
            {
                view.Hide();
                return false;
            }
            return true;
        }

        public static bool IsShowing(int player, Type menu)
        {
            PlayerPauseView view = View;
            if (!Ready || view == null || (bool)IsDismissed.GetValue(view) || (int)ActivePlayer.GetValue(view) != player)
            {
                return false;
            }
            return ActiveMenuStack.GetValue(view) is Stack<Type> stack && stack.Count > 0 && stack.Peek() == menu;
        }

        public static void Hide()
        {
            View?.Hide();
        }
    }

    // The picker itself, a native menu shown in the pause view. Rows, top to bottom:
    //   Tab (left/right), Show (in this run / all items), Page (when there's more than one), up to PageSize item
    //   buttons, Clear filter, Cancel.
    // Search was dropped: the game's menus have no text field a controller can use.
    public class SmartGrabberPickerMenu : Menu<MenuAction>
    {
        public const int PageSize = 8;

        private enum Focus
        {
            Tab,
            Show,
            Page,
        }

        private Focus? _redrawFocus;

        public SmartGrabberPickerMenu(Transform container, ModuleList moduleList)
            : base(container, moduleList)
        {
            // Hides the pause view's controls panel next to the menu.
            HideOtherElements = true;
        }

        public override void Setup(int player_id)
        {
            PickerSession s = PickerSession.Current;
            GameData data = GameData.Main;
            if (s == null || data == null)
            {
                AddLabel("Smart grabber");
                AddButton("Close", _ => Close());
                return;
            }

            AddLabel("Smart grabber: pick an item");
            string grabbing = s.Grabbing != 0 && data.TryGet(s.Grabbing, out Item cur) ? cur.name : "nothing";
            AddInfo($"Currently grabs: {grabbing}");

            List<PickerCatalog.Entry> visible = PickerCatalog.Entries(data).Where(e => s.ShowAll || s.Available.Contains(e.ID)).ToList();
            List<string> tabNames = new List<string>();
            foreach (PickerTab tab in Enum.GetValues(typeof(PickerTab)))
            {
                tabNames.Add($"{tab} ({visible.Count(e => e.IsIn(tab))})");
            }
            SelectElement tabSelect = AddSelect(tabNames, i =>
            {
                s.Tab = (PickerTab)i;
                s.Page = 0;
                _redrawFocus = Focus.Tab;
            }, (int)s.Tab);

            SelectElement showSelect = AddSelect(new List<string> { "Items in this run", "All items" }, i =>
            {
                s.ShowAll = i == 1;
                s.Page = 0;
                _redrawFocus = Focus.Show;
            }, s.ShowAll ? 1 : 0);

            List<PickerCatalog.Entry> entries = visible.Where(e => e.IsIn(s.Tab)).ToList();
            int pages = Math.Max(1, (entries.Count + PageSize - 1) / PageSize);
            s.Page = Mathf.Clamp(s.Page, 0, pages - 1);
            SelectElement pageSelect = null;
            if (pages > 1)
            {
                List<string> pageNames = Enumerable.Range(1, pages).Select(p => $"Page {p} of {pages}").ToList();
                pageSelect = AddSelect(pageNames, i =>
                {
                    s.Page = i;
                    _redrawFocus = Focus.Page;
                }, s.Page);
            }

            New<SpacerElement>();
            if (entries.Count == 0)
            {
                AddInfo("Nothing here. Try another tab, or All items.");
            }
            foreach (PickerCatalog.Entry entry in entries.Skip(s.Page * PageSize).Take(PageSize))
            {
                int id = entry.ID;
                AddButton(id == s.Grabbing ? $"> {entry.Name}" : entry.Name, _ => Pick(id, cancelled: false));
            }

            New<SpacerElement>();
            AddButton("Clear filter", _ => Pick(0, cancelled: false));
            AddButton("Cancel", _ => Pick(0, cancelled: true));

            SelectElement focus = _lastFocus == Focus.Page && pageSelect != null ? pageSelect
                : _lastFocus == Focus.Show ? showSelect
                : tabSelect;
            ModuleList.Select(focus);
            _lastFocus = Focus.Tab;
        }

        private Focus _lastFocus = Focus.Tab;

        // Redraw a frame later rather than from inside the select's callback, which runs while the module list is
        // handling input. Asking for this same menu with skip_stack clears it and calls Setup again.
        public override void Update()
        {
            if (_redrawFocus is Focus focus)
            {
                _redrawFocus = null;
                _lastFocus = focus;
                RequestSubMenu(typeof(SmartGrabberPickerMenu), skip_stack: true);
            }
        }

        private void Pick(int itemId, bool cancelled)
        {
            PickerSession.Current?.Answer(itemId, cancelled);
            Close();
        }

        private void Close()
        {
            RequestAction(new MenuAction(PauseMenuAction.CloseMenu));
        }
    }
}
