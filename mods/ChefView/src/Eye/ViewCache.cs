using System.Collections.Generic;
using Kitchen;
using Unity.Entities;
using UnityEngine;

namespace ChefView.Eye
{
    // One shared list of the views CV reads, refreshed every Interval seconds while first person is shown.
    //
    // The lists come from the game's own registry of entity views (EntityViewManager.EntityViews, filled by
    // LocalViewRouter.CreateNewView), one pass over its values, a fraction of a millisecond. Every type listed here is
    // the root view of its own entity (checked in game: CVTest.ViewSourceCheck matches FindObjectsOfType). The
    // first version called Object.FindObjectsOfType per list: 3-5 ms each in a restaurant, 24 of them a second, in
    // bursts of six consecutive frames (measured in fp-smooth), a visible micro-stutter on a slower machine.
    // FindObjectsOfType stays only as the fallback when there is no view manager.
    public static class ViewCache
    {
        private const float Interval = 0.25f;

        public static readonly List<CustomerIndicatorView> Customers = new List<CustomerIndicatorView>();
        public static readonly List<ProgressView> Progress = new List<ProgressView>();
        public static readonly List<PlayerPingView> Pings = new List<PlayerPingView>();
        public static readonly List<EventIndicatorView> Events = new List<EventIndicatorView>();
        // Coin and heart popups over a table when a group pays (vanilla MoneyPopupView, ViewType.MoneyPopup / LovePopup).
        public static readonly List<MoneyPopupView> Popups = new List<MoneyPopupView>();
        public static readonly List<ItemCollectionView> Collections = new List<ItemCollectionView>();
        public static readonly List<ApplianceView> Appliances = new List<ApplianceView>();

        private static float _refreshed = -100f;
        private static World _world;
        private static EntityViewManager _manager;

        public static void Tick(bool force = false)
        {
            if (!force && Time.unscaledTime - _refreshed < Interval)
            {
                return;
            }
            _refreshed = Time.unscaledTime;
            Testing.CVPerf.Mark(Testing.CVPerf.ViewCacheRefresh);
            Customers.Clear();
            Progress.Clear();
            Pings.Clear();
            Events.Clear();
            Popups.Clear();
            Collections.Clear();
            Appliances.Clear();
            Dictionary<ViewIdentifier, IObjectView> views = EntityViews();
            if (views == null)
            {
                Customers.AddRange(Object.FindObjectsOfType<CustomerIndicatorView>());
                Progress.AddRange(Object.FindObjectsOfType<ProgressView>());
                Pings.AddRange(Object.FindObjectsOfType<PlayerPingView>());
                Events.AddRange(Object.FindObjectsOfType<EventIndicatorView>());
                Popups.AddRange(Object.FindObjectsOfType<MoneyPopupView>());
                Collections.AddRange(Object.FindObjectsOfType<ItemCollectionView>());
                Appliances.AddRange(Object.FindObjectsOfType<ApplianceView>());
                return;
            }
            foreach (IObjectView view in views.Values)
            {
                switch (view)
                {
                    case CustomerIndicatorView v:
                        Customers.Add(v);
                        break;
                    case ProgressView v:
                        Progress.Add(v);
                        break;
                    case PlayerPingView v:
                        Pings.Add(v);
                        break;
                    case MoneyPopupView v:
                        Popups.Add(v);
                        break;
                    case EventIndicatorView v:
                        Events.Add(v);
                        break;
                    case ItemCollectionView v:
                        Collections.Add(v);
                        break;
                    case ApplianceView v:
                        Appliances.Add(v);
                        break;
                }
            }
        }

        // Every live view of type T, from the view registry (or FindObjectsOfType without one).
        public static void FindViews<T>(List<T> into) where T : Object
        {
            into.Clear();
            Dictionary<ViewIdentifier, IObjectView> views = EntityViews();
            if (views == null)
            {
                into.AddRange(Object.FindObjectsOfType<T>());
                return;
            }
            foreach (IObjectView view in views.Values)
            {
                if (view is T t && t != null)
                {
                    into.Add(t);
                }
            }
        }

        // The game's registry of entity views in the default world, or null.
        public static Dictionary<ViewIdentifier, IObjectView> EntityViews()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return null;
            }
            if (_world != world || _manager == null)
            {
                _world = world;
                _manager = world.GetExistingSystem<EntityViewManager>();
            }
            return _manager?.EntityViews;
        }
    }
}
