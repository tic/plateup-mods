using System.Reflection;
using FoodTruckFrenzy.Lot;
using HarmonyLib;
using Kitchen;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Hud
{
    // Reputation popups (roadmap "HUD and results"): each reputation change shows as a small floating number at the truck,
    // like the booking desk's "+X" coins popup, green for a gain and red for a loss, and only that truck's team sees it.
    //
    // They ride vanilla's money popup, a vanilla view every client already draws: the host creates the entity exactly
    // like RM BringNextCustomerAfterDuration / KM GroupHandleAwaitingOrder do (CMoneyPopup + CPosition + CLifetime +
    // CRequiresView MoneyPopup), and RM MoneyPopupView.UpdateMoneyPopupView sends ViewData { Amount = Change, TwitchBits }
    // to every client. TwitchBits carries a marker with the truck index (negative, so vanilla shows no Twitch-bits icon:
    // Bits.SetActive(TwitchBits > 0)). Each client recognises the marker in a postfix on MoneyPopupView.UpdateData
    // (PopupVisibility) and shows the popup as a coloured number without coins when the truck is one of its local
    // players' trucks, or switches all its renderers off otherwise; vanilla's Animator still plays it to its "Destroy"
    // state, where MoneyPopupView.Update destroys it.
    public static class RepPopups
    {
        private const int MarkerBase = 0x46545200;
        public const int RepBase = MarkerBase;
        private const float Lift = 1.2f;

        public static int Marker(int truck) => Encode(MarkerBase, truck);

        public static bool TryDecodeTruck(int twitchBits, out int truck) => Decode(MarkerBase, twitchBits, out truck, out _);

        // The marker in a popup's TwitchBits (shared with SettleCustomerPayments' own base): -(base + truck + 8 * tenths),
        // tenths being the host's popup time (FtfConfig.RepPopupSeconds, 0.3 to 3 s here), so every machine plays the
        // animation in the time the host's CLifetime gives the entity. Below 256, so the two bases never overlap; tenths 0
        // (a marker without a time) reads as 1 s.
        public static int Encode(int baseValue, int truck)
        {
            int tenths = Mathf.Clamp(Mathf.RoundToInt(FtfConfig.RepPopupSeconds * 10f), 3, 30);
            return -(baseValue + (truck & 7) + (tenths << 3));
        }

        public static bool Decode(int baseValue, int twitchBits, out int truck, out float seconds)
        {
            int v = -twitchBits - baseValue;
            truck = v & 7;
            int tenths = v >> 3;
            seconds = tenths > 0 ? tenths / 10f : 1f;
            return twitchBits < 0 && v >= 0 && v < 256 && truck < FtfLot.MaxTrucks;
        }

        // The popup time the host gave the entity (CLifetime): the config, within what the marker can carry.
        public static float PopupSeconds => Mathf.Clamp(Mathf.RoundToInt(FtfConfig.RepPopupSeconds * 10f), 3, 30) / 10f;

        // Where a truck's popups appear (user decisions 2026-11-26): over its serving shelf (the window tile outside), Lift up so they clear the
        // crew. A serve shows its payment (coins) and its reputation side by side, coins left, reputation right (CoinOffset, RepOffset),
        // appearing and rising together; any other change shows alone over the shelf.
        // The pair is always laid out along the screen's horizontal (world x), coins left. A truck facing the camera (or
        // away) has its hatch along x, so the pair is centred on the hatch. A truck facing the court sideways (+x or -x)
        // has its kitchen on one side of the hatch along x: the pair is shifted out over its window so the inner popup
        // sits at the window's outer edge and neither floats over the kitchen. A lone popup sits over the window tile then.
        public static Vector3 At(FtfTruckSpace space, float side)
        {
            // Anchored on the serving shelf (the window tile outside the truck), never over the kitchen.
            Vector3 hatch = FtfTruckSpace.World(space.WindowTile);
            float f = space.ForwardWorld.x;
            float x;
            if (Mathf.Abs(f) < 0.5f)
            {
                x = side < 0f ? -CoinOffset : side > 0f ? RepOffset : 0f;
            }
            else if (f > 0f)
            {
                // Kitchen on the left: coins (the left one) at the window's outer edge, reputation further right.
                x = side < 0f ? WindowEdge : side > 0f ? WindowEdge + CoinOffset + RepOffset : 0f;
            }
            else
            {
                x = side > 0f ? -WindowEdge : side < 0f ? -WindowEdge - CoinOffset - RepOffset : 0f;
            }
            return hatch + new Vector3(x, Lift, 0f);
        }

        // From the shelf tile's middle to its outer edge, for side-facing trucks.
        private const float WindowEdge = 0.5f;

        // At 2.5x the coin popup's number and coin reach well to the right of its anchor (and further left with two
        // digits), the reputation number sits round its own: coins 1.8 left, reputation 1.6 right of the hatch's middle.
        private const float CoinOffset = 1.8f;
        private const float RepOffset = 1.6f;
        // Popups of one truck within this many seconds of each other stack upwards by Stack, so they don't sit on top of
        // each other.
        private const float StackWindow = 0.5f;
        private const float Stack = 0.45f;
        // A held payment whose reputation popup doesn't come (a serve at the reputation cap changes nothing) shows alone
        // after this long.
        public const float HoldSeconds = 0.3f;
        private static readonly float[] LastAt = new float[FtfLot.MaxTrucks];
        private static readonly int[] Stacked = new int[FtfLot.MaxTrucks];

        // Host: one popup over the truck's hatch, whatever caused the change. Its entity lives PopupSeconds (FtfConfig.RepPopupSeconds)
        // (vanilla UpdateLifetimes destroys it on CLifetime); each client also plays the view's animation in that time
        // (PopupVisibility.Reputation). A serve's payment popup is created a frame earlier (KM GroupHandleAwaitingOrder pays
        // and pops when the order completes; FTF's ServeWindowCustomers raises the serve the next frame) and held without a
        // view (HoldPayment); a gain finds it and both get their views in this same frame.
        public static void Create(EntityManager em, int truck, int delta)
        {
            FtfTruckSpace space = FtfLot.Host(em)?.Truck(truck);
            if (space == null || delta == 0 || truck < 0 || truck >= FtfLot.MaxTrucks)
            {
                return;
            }
            Entity payment = delta > 0 ? HeldPayment(em, truck) : Entity.Null;
            float side = 0f;
            float lift = 0f;
            if (payment != Entity.Null)
            {
                Release(em, payment, At(space, -1f));
                side = 1f;
            }
            else
            {
                float now = Time.realtimeSinceStartup;
                Stacked[truck] = now - LastAt[truck] < StackWindow ? Stacked[truck] + 1 : 0;
                LastAt[truck] = now;
                lift = Stacked[truck] * Stack;
            }
            Entity e = em.CreateEntity();
            em.AddComponentData(e, new CMoneyPopup { Change = delta, TwitchBits = Marker(truck) });
            em.AddComponentData(e, new CPosition(At(space, side) + new Vector3(0f, lift, 0f)));
            em.AddComponentData(e, new CLifetime(PopupSeconds));
            em.AddComponentData(e, new CRequiresView { Type = ViewType.MoneyPopup });
        }

        // Host (SettleCustomerPayments, the frame a customer pays): the payment popup waits without a view for the serve's
        // reputation popup. Vanilla's view systems run last in the frame, so the coins were never shown.
        public static void HoldPayment(EntityManager em, Entity popup, int truck)
        {
            em.RemoveComponent<CRequiresView>(popup);
            // Vanilla gave it CLifetime(1) in game time while the hold is timed in real seconds: a hitch would end it
            // before it is shown. Release gives it its lifetime.
            em.RemoveComponent<CLifetime>(popup);
            em.AddComponentData(popup, new CFtfHeldPayment { Truck = truck, Since = Time.realtimeSinceStartup });
        }

        // The payment popup shows (alone, or paired with its reputation popup): its view, the pair's left place, and the
        // reputation popup's lifetime (vanilla's own is 1 s, the default here too), so the two read as one unit.
        public static void Release(EntityManager em, Entity popup, Vector3 at)
        {
            try
            {
                em.RemoveComponent<CFtfHeldPayment>(popup);
                SetOrAdd(em, popup, new CPosition(at));
                SetOrAdd(em, popup, new CLifetime(PopupSeconds));
                SetOrAdd(em, popup, new CRequiresView { Type = ViewType.MoneyPopup });
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[FTF] Payment popup could not be shown ({e.Message}); removed");
                if (em.Exists(popup))
                {
                    em.DestroyEntity(popup);
                }
            }
        }

        private static void SetOrAdd<T>(EntityManager em, Entity e, T value) where T : struct, IComponentData
        {
            if (em.HasComponent<T>(e))
            {
                em.SetComponentData(e, value);
            }
            else
            {
                em.AddComponentData(e, value);
            }
        }

        private static Entity HeldPayment(EntityManager em, int truck)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CFtfHeldPayment>());
            using Unity.Collections.NativeArray<Entity> held = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in held)
            {
                if (em.GetComponentData<CFtfHeldPayment>(e).Truck == truck)
                {
                    return e;
                }
            }
            return Entity.Null;
        }

        public sealed class PopupReport
        {
            public string kind;
            public int truck;
            public int amount;
            // Relative to the truck's serving shelf (its window tile).
            public float dx;
            public float dy;
            public float dz;
            public bool hasView;
            public float lifetime;
            // Over the truck's own kitchen tiles (it should never be).
            public bool overKitchen;
        }

        public sealed class PopupsReport
        {
            public int count;
            // With a pair: how far right of the payment the reputation popup is (world x).
            public float pairGap;
            public System.Collections.Generic.List<PopupReport> popups;
        }

        // Test hook (host): every money popup entity now, payments and reputation, sorted left to right. Wrapped in an
        // object: the harness runner unrolls a top-level one-element array, so "[0].kind" would not resolve.
        public static PopupsReport Report()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var list = new System.Collections.Generic.List<PopupReport>();
            FtfLot lot = FtfLot.Host(em);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CMoneyPopup>(), ComponentType.ReadOnly<CPosition>());
            using Unity.Collections.NativeArray<Entity> popups = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in popups)
            {
                CMoneyPopup p = em.GetComponentData<CMoneyPopup>(e);
                bool rep = TryDecodeTruck(p.TwitchBits, out int truck);
                bool pay = !rep && Economy.SettleCustomerPayments.TryDecodeTruck(p.TwitchBits, out truck);
                Vector3 at = em.GetComponentData<CPosition>(e).Position;
                Vector3 hatch = (rep || pay) && lot?.Truck(truck) != null ? FtfTruckSpace.World(lot.Truck(truck).WindowTile) : Vector3.zero;
                list.Add(new PopupReport
                {
                    kind = rep ? "reputation" : pay ? "payment" : "other",
                    truck = rep || pay ? truck : -1,
                    amount = p.Change,
                    dx = at.x - hatch.x,
                    dy = at.y - hatch.y,
                    dz = at.z - hatch.z,
                    hasView = em.HasComponent<CRequiresView>(e),
                    lifetime = em.HasComponent<CLifetime>(e) ? em.GetComponentData<CLifetime>(e).RemainingLife : -1f,
                    overKitchen = (rep || pay) && lot?.Truck(truck) != null && lot.Truck(truck).Truck.Contains(new Kitchen.Layouts.LayoutPosition(Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.z))),
                });
            }
            list.Sort((a, b) => a.dx.CompareTo(b.dx));
            float gap = list.Count == 2 ? list[1].dx - list[0].dx : 0f;
            return new PopupsReport { count = list.Count, pairGap = gap, popups = list };
        }

        // Test hook (the harness's "call"): shows a popup for the truck now, as a reputation change would; nothing else
        // changes. For screenshots: a popup only lives about a second.
        public static string TestPopup(int truck, int delta)
        {
            Create(World.DefaultGameObjectInjectionWorld.EntityManager, truck, delta);
            Debug.Log($"[FTF] Test hook: reputation popup {delta} for truck {truck}");
            return $"popup {delta} for truck {truck}";
        }
    }

    // Client side of the money popup view during a match: which popups a player sees and how. One rule per kind of
    // popup: reputation (RepPopups' marker) and, since milestone F, customer payments (SettleCustomerPayments' marker).
    public static class PopupVisibility
    {
        private static readonly FieldInfo ValueField = AccessTools.Field(typeof(MoneyPopupView), "Value");
        private static readonly FieldInfo AnimatorField = AccessTools.Field(typeof(MoneyPopupView), "Animator");
        private const float Scale = 2.5f;
        private static bool _warned;

        public static void Apply(MoneyPopupView view, MoneyPopupView.ViewData data)
        {
            if (!FtfHudClient.InMatch || data.Amount == 0)
            {
                return;
            }
            if (RepPopups.Decode(RepPopups.RepBase, data.TwitchBits, out int truck, out float seconds))
            {
                Reputation(view, truck, data.Amount, seconds);
            }
            else if (RepPopups.Decode(Economy.SettleCustomerPayments.PayBase, data.TwitchBits, out int paid, out float paySeconds))
            {
                Payment(view, paid, data.Amount, paySeconds);
            }
        }

        // Milestone F: a customer's payment (vanilla coins popup at the truck's window, marked by SettleCustomerPayments) is
        // seen only by that truck's team, like its reputation popups (coordinator decision 2).
        private static void Payment(MoneyPopupView view, int truck, int amount, float seconds)
        {
            bool shown = FtfHudClient.LocalTrucks.Contains(truck);
            if (!shown)
            {
                Hide(view);
            }
            else
            {
                // Same size and timing as the reputation popup beside it (user decision 2026-11-26: side by side, same
                // height, about a second), so the pair rises and fades together.
                view.transform.localScale = Vector3.one * Scale;
                Quick(AnimatorField?.GetValue(view), seconds);
            }
            FtfHudClient.RecordPayment(truck, amount, shown);
        }

        private static void Reputation(MoneyPopupView view, int truck, int delta, float seconds)
        {
            bool shown = FtfHudClient.LocalTrucks.Contains(truck);
            if (shown)
            {
                // Only the number stays: every other renderer (the coin) is switched off. Objects are left active, because
                // the number's text may sit under the coins object.
                Component text = ValueField?.GetValue(view) as Component;
                foreach (Renderer r in view.GetComponentsInChildren<Renderer>(true))
                {
                    if (text == null || !r.transform.IsChildOf(text.transform))
                    {
                        r.enabled = false;
                    }
                }
                // Bigger than a coin popup, bold, so it reads at 720p over a 4-truck lot.
                view.transform.localScale = Vector3.one * Scale;
                Quick(AnimatorField?.GetValue(view), seconds);
                string colour = delta > 0 ? "#5BE05B" : "#FF4A4A";
                if (!HudText.Set(ValueField?.GetValue(view), $"<b><color={colour}>{(delta > 0 ? "+" : "-")}{Mathf.Abs(delta)}</color></b>") && !_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[FTF] Reputation popup: MoneyPopupView.Value text not found; the popup shows vanilla's text");
                }
            }
            else
            {
                Hide(view);
            }
            FtfHudClient.RecordPopup(truck, delta, shown);
            if (shown && !_described)
            {
                _described = true;
                var parts = new System.Collections.Generic.List<string>();
                foreach (Renderer r in view.GetComponentsInChildren<Renderer>(true))
                {
                    parts.Add($"{r.name}({(r.gameObject.activeInHierarchy ? "active" : "inactive")}, {(r.enabled ? "on" : "off")})");
                }
                object value = ValueField?.GetValue(view);
                string text = value?.GetType().GetProperty("text")?.GetValue(value) as string;
                Debug.Log($"[FTF] Reputation popup view: at {view.transform.position}, text '{text}', renderers {string.Join(", ", parts)}");
            }
        }

        private static bool _described;
        private static bool _loggedTiming;

        // The view's own animation (rise and fade, then its "Destroy" state, where MoneyPopupView.Update destroys it) is
        // played in the host's popup time (carried in the marker, RepPopups.Decode): the Animator's speed is the current state's length over that. The Animator
        // is reached by reflection (FTF doesn't reference UnityEngine.AnimationModule). FTF's reputation and payment
        // popups in a match only; vanilla's coins elsewhere keep vanilla's timing.
        private static void Quick(object animator, float seconds)
        {
            if (animator == null)
            {
                return;
            }
            float length = 0f;
            object state = animator.GetType().GetMethod("GetCurrentAnimatorStateInfo", new[] { typeof(int) })?.Invoke(animator, new object[] { 0 });
            if (state != null && state.GetType().GetProperty("length")?.GetValue(state) is float l)
            {
                length = l;
            }
            float speed = length > 0.05f ? length / seconds : 1f;
            animator.GetType().GetProperty("speed")?.SetValue(animator, speed);
            if (!_loggedTiming)
            {
                _loggedTiming = true;
                Debug.Log($"[FTF] Reputation popup animation: {length:0.00}s at speed {speed:0.00} -> {seconds:0.0}s on screen");
            }
        }

        // The first popup shown in each match is described in the log, and its timing (FtfHudClient calls this when a
        // match starts).
        public static void NewMatch()
        {
            _described = false;
            _loggedTiming = false;
        }

        public static void Hide(MoneyPopupView view)
        {
            foreach (Renderer r in view.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }
        }
    }

    [HarmonyPatch(typeof(MoneyPopupView), "UpdateData")]
    public static class MoneyPopupViewPatch
    {
        public static void Postfix(MoneyPopupView __instance, MoneyPopupView.ViewData view_data)
        {
            PopupVisibility.Apply(__instance, view_data);
        }
    }

    // Sets the text of a TextMeshPro found by reflection (FTF doesn't reference Unity.TextMeshPro.dll, like ARM).
    public static class HudText
    {
        public static bool Set(object tmp, string text)
        {
            PropertyInfo property = tmp?.GetType().GetProperty("text");
            if (property == null)
            {
                return false;
            }
            property.SetValue(tmp, text);
            return true;
        }
    }
}

namespace FoodTruckFrenzy.Hud
{
    // On a customer's payment popup FTF holds without a view until the serve's reputation popup comes (RepPopups).
    public struct CFtfHeldPayment : Unity.Entities.IComponentData, KitchenMods.IModComponent
    {
        public int Truck;
        public float Since;
    }

    // Host: a held payment popup whose reputation popup didn't come within RepPopups.HoldSeconds (a serve at the
    // reputation cap is +0, so no reputation popup) shows alone over the hatch.
    public class ShowLonelyPayments : Kitchen.GameSystemBase, KitchenMods.IModSystem
    {
        private Unity.Entities.EntityQuery _held;

        protected override void Initialise()
        {
            base.Initialise();
            _held = GetEntityQuery(typeof(CFtfHeldPayment));
        }

        protected override void OnUpdate()
        {
            if (_held.IsEmpty)
            {
                return;
            }
            float now = UnityEngine.Time.realtimeSinceStartup;
            FtfLot lot = FtfLot.Host(EntityManager);
            using Unity.Collections.NativeArray<Unity.Entities.Entity> held = _held.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Unity.Entities.Entity e in held)
            {
                CFtfHeldPayment h = EntityManager.GetComponentData<CFtfHeldPayment>(e);
                FtfTruckSpace space = lot?.Truck(h.Truck);
                if (now - h.Since < RepPopups.HoldSeconds)
                {
                    continue;
                }
                if (space == null)
                {
                    EntityManager.DestroyEntity(e);
                    continue;
                }
                RepPopups.Release(EntityManager, e, RepPopups.At(space, 0f));
            }
        }
    }
}
