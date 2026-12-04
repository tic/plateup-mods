using System.Collections.Generic;
using RollingRivals.Identity;
using RollingRivals.Match;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Customers
{
    // On an RR customer group: the truck it was first assigned to, whose colour it wears for the rest of its visit (user
    // decision 2026-11-26). CRrCustomer.Truck follows the customer when it transfers; this never changes. -1: unknown
    // (first seen after a transfer, which RecordFirstTruck warns about), not tinted.
    public struct CRrFirstTruck : IComponentData, IModComponent
    {
        public int Truck;
    }

    // Host: gives every RR customer group its CRrFirstTruck as soon as it exists. RrWindow.SpawnCustomer adds
    // CRrCustomer { Truck = first truck, Transfers = 0 }; a customer can only transfer after losing patience, seconds later,
    // so the first frame it is seen it still has Transfers == 0.
    public class RecordFirstTruck : GenericSystemBase, IModSystem
    {
        private EntityQuery _new;

        protected override void Initialise()
        {
            base.Initialise();
            _new = GetEntityQuery(new QueryHelper().All(typeof(CRrCustomer)).None(typeof(CRrFirstTruck)));
        }

        protected override void OnUpdate()
        {
            if (_new.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> groups = _new.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                CRrCustomer customer = EntityManager.GetComponentData<CRrCustomer>(group);
                int first = customer.Transfers == 0 ? customer.Truck : -1;
                if (first < 0)
                {
                    Debug.LogWarning($"[RR] Customer group {group} was first seen after a transfer (now truck {customer.Truck}); it stays untinted");
                }
                EntityManager.AddComponentData(group, new CRrFirstTruck { Truck = first });
            }
        }
    }

    // How a customer's tint crosses the network. Modded view data does not (AOT MessagePack only knows vanilla types), so
    // it rides a vanilla per-customer field: CustomerNameSubview.ViewData.CustomOrder (RM CustomerNameSubview.UpdateView sends
    // CManualOrder.Index, which is 0 or more, or -1 for none, to every CCustomer view). CustomerNameSubview.UpdateData only
    // shows anything for a non-empty Twitch name, CustomOrder > 0, a Twitch tip or Halloween, and draws a negative
    // CustomOrder exactly like -1, so a code of -2 or less is invisible to vanilla. See docs/GAME_INTERNALS.md "Customer tint".
    public static class CustomerTintCode
    {
        // The "truck" a 5 Finger Discount thief's code carries (no real truck has this index); only its hue is drawn.
        public const int ThiefTruck = Lot.RrLot.MaxTrucks;

        public static int Encode(int truck, int hue) => -(2 + truck * TruckColours.Count + TruckColours.Clamp(hue));

        public static bool TryDecode(int customOrder, out int truck, out int hue)
        {
            int v = -customOrder - 2;
            truck = v >= 0 ? v / TruckColours.Count : -1;
            hue = v >= 0 ? v % TruckColours.Count : -1;
            return v >= 0;
        }
    }

    // Host: sends each tinted customer's code to its view, after vanilla's own CustomerNameSubview update of the same view,
    // with the vanilla fields (Twitch name, Halloween, tip) copied so the name tag looks as vanilla would have drawn it.
    // Both systems only send on change (IncrementalViewSystemBase). The client keeps the first code it gets and ignores
    // vanilla's -1, so for a customer without a manual order the order of the two senders doesn't matter.
    // Twitch custom orders: RM AssignTwitchMenuRequests gives any CCustomer with a Twitch name a CManualOrder (and can change
    // its Index later, TwitchNameList.SetData), and vanilla sends Index > 0 as CustomOrder, which shows the $service$ icon.
    // Such a customer keeps vanilla's value and is not tinted: no code is ever sent for it, and if it gains the order after
    // being tinted, RR stops sending (vanilla's update for the new value comes after RR's last one) and forgets its own
    // last update for that view, so AddNewViews' Rebroadcast to a joining client replays only vanilla's. A tint the view
    // already wears stays. A client that joins later gets the code through that Rebroadcast of every ViewSystemBase.
    [UpdateAfter(typeof(CustomerNameSubview.UpdateView))]
    public class SendCustomerTint : IncrementalViewSystemBase<CustomerNameSubview.ViewData>, IModSystem
    {
        private EntityQuery _groups;
        private TwitchNameList _twitch;
        private bool _wasMatch;
        private readonly int[] _hues = new int[Lot.RrLot.MaxTrucks];

        protected override void Initialise()
        {
            base.Initialise();
            // 5 Finger Discount: thieves (Cards.CRrThief) are tinted too, in their own hue, sent as "truck" ThiefTruck.
            _groups = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CGroupMember) },
                Any = new ComponentType[] { typeof(CRrFirstTruck), typeof(Cards.CRrThief) },
            });
        }

        protected override void OnUpdate()
        {
            bool match = RRFeatures.IsMatch(EntityManager);
            if (!match)
            {
                if (_wasMatch)
                {
                    // Forget the match's customers (their views are gone with the scene).
                    PreviousUpdates.Clear();
                    _wasMatch = false;
                }
                return;
            }
            _wasMatch = true;
            if (_groups.IsEmpty || !RrConfig.CustomerTint)
            {
                return;
            }
            _twitch ??= World.GetExistingSystem<TwitchNameList>();
            for (int i = 0; i < _hues.Length; i++)
            {
                Entity truck = RrTrucks.Find(EntityManager, i);
                _hues[i] = truck != Entity.Null ? RrTrucks.Hue(EntityManager, truck, i) : -1;
            }
            using NativeArray<Entity> groups = _groups.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                int code;
                if (EntityManager.HasComponent<Cards.CRrThief>(group))
                {
                    code = CustomerTintCode.Encode(CustomerTintCode.ThiefTruck, EntityManager.GetComponentData<Cards.CRrThief>(group).Hue);
                }
                else
                {
                    int truck = EntityManager.GetComponentData<CRrFirstTruck>(group).Truck;
                    if (truck < 0 || truck >= _hues.Length || _hues[truck] < 0)
                    {
                        continue;
                    }
                    code = CustomerTintCode.Encode(truck, _hues[truck]);
                }
                DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
                for (int m = 0; m < members.Length; m++)
                {
                    Entity member = members[m].Customer;
                    if (!EntityManager.HasComponent<CLinkedView>(member))
                    {
                        continue;
                    }
                    ViewIdentifier id = EntityManager.GetComponentData<CLinkedView>(member).Identifier;
                    if (EntityManager.HasComponent<CManualOrder>(member) && EntityManager.GetComponentData<CManualOrder>(member).Index > 0)
                    {
                        PreviousUpdates.Remove(new ViewUpdateIdentifier(id, MessageType.SpecificViewUpdate));
                        continue;
                    }
                    SendUpdate(id, new CustomerNameSubview.ViewData
                    {
                        Name = _twitch?.GetName(member) ?? "",
                        CustomOrder = code,
                        IsHalloween = EntityManager.HasComponent<CHalloweenOrder>(member),
                        HasTwitchTip = _twitch != null && _twitch.GetBits(member) > 0,
                    });
                }
            }
        }
    }

    // Every machine: a customer's name subview got a tint code, so its customer view wears that truck's colour. No match
    // gate (clients can't check one): vanilla only sends -1 or a manual order index (0 or more), so only SendCustomerTint,
    // which runs only in a match, produces a code.
    [HarmonyPatch(typeof(CustomerNameSubview), "UpdateData")]
    public static class CustomerNameSubviewTintPatch
    {
        public static void Postfix(CustomerNameSubview __instance, CustomerNameSubview.ViewData data)
        {
            if (data.CustomOrder > -2 || __instance == null || !CustomerTintCode.TryDecode(data.CustomOrder, out int truck, out int hue))
            {
                return;
            }
            CustomerView view = __instance.GetComponentInParent<CustomerView>();
            if (view == null)
            {
                CustomerTint.WarnOnce("a customer name subview with a tint code has no CustomerView parent; not tinted");
                return;
            }
            CustomerTint tint = view.GetComponent<CustomerTint>();
            if (tint == null)
            {
                tint = view.gameObject.AddComponent<CustomerTint>();
            }
            tint.Set(truck, hue);
        }
    }

    // On a customer view (every machine): wears the colour of the truck the customer was first assigned to. Set once from the
    // first tint code; a later, different code is ignored (with a warning), so a customer that moves to another truck keeps
    // its colour whatever arrives later.
    //
    // What is tinted (seen in game, see docs/GAME_INTERNALS.md "Customer tint"): the customer prefab's skin is one
    // SkinnedMeshRenderer, MorphmanPlus/Body, material "Customer" (shader "Simple Flat", colour _Color0), head and body in
    // one mesh with one material; the outfits (Apron, Chef, Handyman, Waiter, Cone, Hot Dog) are separate URP/Lit renderers
    // and are left alone, as are the takeaway bag and the name label. So the body is found by name: renderers named "Body"
    // whose material has _Color0 (more than one is logged once, in case an outfit part shares the name). RR puts the
    // truck colour on their _Color0 with a MaterialPropertyBlock: no material is created or changed and it dies with the
    // renderer. CustomerTintStrength blends from the customer's own colour (0) to the pure truck colour (1). There is no
    // separate head renderer and vanilla has no mood or anger colour on customers, so the user's "anger tint on the head"
    // rule has nothing to apply to.
    //
    // The body renderers are found once and cached; they are looked for again only if one was destroyed or the view's child
    // count changed. Every RefreshSeconds the block is read and set again only if its colour differs, so a block someone
    // else replaced is put right. Views are destroyed with their entity or the scene (GenericObjectView.Remove), never
    // pooled, so there is nothing to undo.
    public class CustomerTint : MonoBehaviour
    {
        private const float RefreshSeconds = 0.5f;

        public static readonly int Color0 = Shader.PropertyToID("_Color0");

        private static MaterialPropertyBlock _block;
        private static readonly HashSet<string> Warned = new HashSet<string>();
        private static bool _described;
        private static bool _reportedSeveral;

        public int Truck { get; private set; } = -1;
        public int Hue { get; private set; } = -1;
        public readonly List<Renderer> Body = new List<Renderer>();

        private float _next;
        private int _childCount = -1;

        public bool IsSet => Truck >= 0;

        public void Set(int truck, int hue)
        {
            if (IsSet)
            {
                if (truck != Truck || hue != Hue)
                {
                    WarnOnce($"customer view got tint truck {truck} hue {hue} after truck {Truck} hue {Hue}; keeps the first");
                }
                return;
            }
            Truck = truck;
            Hue = hue;
            _next = 0f;
        }

        private void LateUpdate()
        {
            if (!IsSet || Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + RefreshSeconds;
            Apply();
        }

        private void Apply()
        {
            if (NeedsClassify())
            {
                Classify();
            }
            Color truckColour = TruckColours.Of(Hue);
            float strength = RrConfig.CustomerTintStrength;
            _block ??= new MaterialPropertyBlock();
            foreach (Renderer r in Body)
            {
                Material m = r.sharedMaterial;
                Color own = m != null ? m.GetColor(Color0) : Color.white;
                Color tint = Color.Lerp(own, truckColour, strength);
                tint.a = own.a;
                r.GetPropertyBlock(_block);
                if (!_block.isEmpty && _block.GetColor(Color0) == tint)
                {
                    continue;
                }
                _block.SetColor(Color0, tint);
                r.SetPropertyBlock(_block);
            }
        }

        private bool NeedsClassify()
        {
            if (Body.Count == 0 || transform.childCount != _childCount)
            {
                return true;
            }
            foreach (Renderer r in Body)
            {
                if (r == null)
                {
                    return true;
                }
            }
            return false;
        }

        // The skin: every renderer under the view named "Body" whose material has _Color0. Logs the prefab's renderers once
        // per session for the next agent.
        private void Classify()
        {
            _childCount = transform.childCount;
            Body.Clear();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "Body" && r.sharedMaterial != null && r.sharedMaterial.HasProperty(Color0))
                {
                    Body.Add(r);
                }
            }
            if (Body.Count == 0)
            {
                WarnOnce("customer view has no body renderer (named Body, material with _Color0); not tinted");
            }
            else if (Body.Count > 1 && !_reportedSeveral)
            {
                _reportedSeveral = true;
                var paths = new List<string>();
                foreach (Renderer r in Body)
                {
                    paths.Add(Path(r.transform, transform));
                }
                Debug.Log($"[RR] Customer tint: {Body.Count} renderers named Body under one customer view, all tinted: {string.Join(", ", paths)}");
            }
            if (!_described)
            {
                _described = true;
                Debug.Log($"[RR] Customer tint: {Describe(this)}");
            }
        }

        // Every renderer under a customer view: path, whether it is tinted, materials and shaders, whether it has _Color0.
        public static string Describe(CustomerTint tint)
        {
            var parts = new List<string>();
            foreach (Renderer r in tint.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new List<string>();
                foreach (Material m in r.sharedMaterials)
                {
                    mats.Add(m == null ? "null" : $"{m.name}/{m.shader?.name}{(m.HasProperty(Color0) ? " _Color0" : "")}");
                }
                parts.Add($"{Path(r.transform, tint.transform)} ({r.GetType().Name}, {(tint.Body.Contains(r) ? "body" : "other")}, {(r.enabled ? "on" : "off")}: {string.Join(", ", mats)})");
            }
            return $"{parts.Count} renderers: {string.Join("; ", parts)}";
        }

        private static string Path(Transform t, Transform root)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null && p != root.parent; p = p.parent)
            {
                path = p.name + "/" + path;
            }
            return path;
        }

        public static void WarnOnce(string message)
        {
            if (Warned.Add(message))
            {
                Debug.LogWarning("[RR] Customer tint: " + message);
            }
        }
    }
}
