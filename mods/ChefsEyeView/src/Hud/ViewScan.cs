using System.Collections.Generic;
using ChefsEyeView.Eye;
using HarmonyLib;
using Kitchen;
using KitchenData;
using UnityEngine;

namespace ChefsEyeView.Hud
{
    public sealed class OwedDish
    {
        public int ItemID;
        public ItemList Components;
        // Icon cache key (item + components), computed once when the dish is read.
        public string Key;
        // The table's bubbles are hidden (vanilla "orders only when close"): show a "?" instead of the dish.
        public bool Hidden;
    }

    public sealed class Ticket
    {
        public Vector3 Position;
        public bool HasPatience;
        public float Patience;
        public bool Obfuscated;
        public bool Decreasing;
        public PatienceReason Reason;
        public readonly List<OwedDish> Owed = new List<OwedDish>();

        public bool Urgent => (HasPatience && !Obfuscated && Patience < 0.33f && Decreasing) || Reason == PatienceReason.Service;
    }

    public sealed class Alert
    {
        public Vector3 Position;
        public string Label;
    }

    // Everything the HUD shows, read from the views this client already has. No host data: clients don't run the
    // simulation, but every client has each indicator view with the last view data the host sent it
    // (CustomerIndicatorView for patience/phase incl. queues, ItemCollectionView for order bubbles, ApplianceView for
    // fire, ProgressView for burning). Only what those views display is used, so the HUD never shows more than vanilla:
    // hidden indicators stay hidden, hidden bubbles become "?", obfuscated patience stays obfuscated, and a burn alert
    // appears exactly when vanilla's progress bar shows its warning sign.
    public static class ViewScan
    {
        private const float Interval = 0.25f;
        private const float TableMatchDistance = 3f;

        private static readonly AccessTools.FieldRef<CustomerIndicatorView, CustomerIndicatorView.ViewData> CustomerDataRef =
            AccessTools.FieldRefAccess<CustomerIndicatorView, CustomerIndicatorView.ViewData>("Data");
        private static readonly AccessTools.FieldRef<ItemCollectionView, ItemCollectionView.ViewData> CollectionDataRef =
            AccessTools.FieldRefAccess<ItemCollectionView, ItemCollectionView.ViewData>("Data");
        private static readonly AccessTools.FieldRef<ApplianceView, ApplianceView.ViewData> ApplianceDataRef =
            AccessTools.FieldRefAccess<ApplianceView, ApplianceView.ViewData>("Data");
        private static readonly AccessTools.FieldRef<ProgressView, ProgressView.ViewData> ProgressDataRef =
            AccessTools.FieldRefAccess<ProgressView, ProgressView.ViewData>("Data");

        private static float _next;

        public static readonly List<Ticket> Tickets = new List<Ticket>();
        // Every queue-type indicator: vanilla has one (the front door); Food Truck Frenzy has one per truck line.
        public static readonly List<Ticket> Queues = new List<Ticket>();
        public static readonly List<Alert> Alerts = new List<Alert>();

        // The queue nearest to the first-person chef (the one the rail shows).
        public static Ticket Queue { get; private set; }

        public static void Tick(bool force = false)
        {
            if (!force && Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + Interval;
            Testing.CEVPerf.Mark(Testing.CEVPerf.HudScan);
            if (force)
            {
                ViewCache.Tick(force: true);
            }
            Tickets.Clear();
            Queues.Clear();
            Alerts.Clear();
            Queue = null;

            foreach (CustomerIndicatorView view in ViewCache.Customers)
            {
                if (view == null || !view.gameObject.activeInHierarchy)
                {
                    continue;
                }
                CustomerIndicatorView.ViewData data = CustomerDataRef(view);
                if (data.IsHidden)
                {
                    continue;
                }
                Ticket ticket = new Ticket
                {
                    Position = view.transform.position,
                    HasPatience = data.HasPatience,
                    Patience = data.Patience,
                    Obfuscated = data.IsObfuscated,
                    Decreasing = data.IsActivelyDecreasing,
                    Reason = data.PatienceReason,
                };
                (IsQueue(data.PatienceReason) ? Queues : Tickets).Add(ticket);
            }

            foreach (ItemCollectionView view in ViewCache.Collections)
            {
                if (view == null)
                {
                    continue;
                }
                ItemCollectionView.ViewData data = CollectionDataRef(view);
                if (data.Items == null)
                {
                    continue;
                }
                // The collection view never moves its own transform (its UpdatePosition is empty); each item carries
                // its table's position instead.
                foreach (ItemCollectionView.ItemData item in data.Items)
                {
                    if (item.ItemID == 0 || item.IsComplete || item.IsSatisfiedBySharer)
                    {
                        continue;
                    }
                    Ticket ticket = Nearest(Tickets, item.TablePosition, TableMatchDistance);
                    ticket?.Owed.Add(new OwedDish
                    {
                        ItemID = item.ItemID,
                        Components = item.Components,
                        Key = data.IsHidden ? null : DishIcons.Key(item.ItemID, item.Components),
                        Hidden = data.IsHidden,
                    });
                }
            }

            foreach (ApplianceView view in ViewCache.Appliances)
            {
                if (view != null && ApplianceDataRef(view).IsOnFire)
                {
                    Alerts.Add(new Alert { Position = view.transform.position, Label = "FIRE" });
                }
            }
            foreach (ProgressView view in ViewCache.Progress)
            {
                if (view == null || !view.gameObject.activeInHierarchy)
                {
                    continue;
                }
                // Vanilla ProgressView.UpdateData: WarningIndicator.SetActive(Data.IsBad && !DrawBadProcessAsMinor).
                ProgressView.ViewData data = ProgressDataRef(view);
                if (data.IsBad && !(GameData.Main != null && GameData.Main.TryGet(data.Process, out Process process, false) && process.DrawBadProcessAsMinor))
                {
                    Alerts.Add(new Alert { Position = view.transform.position, Label = "BURNING" });
                }
            }

            // Lowest patience first; groups without a running patience bar go last.
            Tickets.Sort((a, b) => Key(a).CompareTo(Key(b)));
            Transform root = EyeCamera.Root;
            Queue = root != null ? Nearest(Queues, root.position, float.MaxValue) : (Queues.Count > 0 ? Queues[0] : null);
        }

        private static float Key(Ticket t) => t.HasPatience && !t.Obfuscated ? t.Patience : 2f;

        public static bool IsQueue(PatienceReason reason) => reason == PatienceReason.Queue || reason == PatienceReason.QueueInDarkness
            || reason == PatienceReason.QueueInRain || reason == PatienceReason.QueueInSnow;

        private static Ticket Nearest(List<Ticket> tickets, Vector3 position, float maxDistance)
        {
            Ticket best = null;
            float bestDistance = maxDistance;
            foreach (Ticket t in tickets)
            {
                Vector3 d = t.Position - position;
                d.y = 0f;
                if (d.magnitude < bestDistance)
                {
                    bestDistance = d.magnitude;
                    best = t;
                }
            }
            return best;
        }

        public static string PhaseLabel(PatienceReason reason)
        {
            switch (reason)
            {
                case PatienceReason.Seating:
                    return "Wants a table";
                case PatienceReason.Thinking:
                    return "Choosing";
                case PatienceReason.Service:
                    return "Ready to order!";
                case PatienceReason.WaitForFood:
                    return "Waiting for food";
                case PatienceReason.GetFoodDelivered:
                    return "Food on its way";
                case PatienceReason.Eating:
                    return "Eating";
                default:
                    return "Queue";
            }
        }
    }
}
