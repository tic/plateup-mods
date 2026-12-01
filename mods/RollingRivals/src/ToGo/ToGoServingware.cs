using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.ToGo
{
    // Q-H, research option A: food goes out in to-go containers that never come back, so there is no dishwashing.
    // During an RR match every item's DirtiesTo is cleared, so eaten food leaves no dirty plate, cup or bowl behind.
    // GameData is shared by every run in the session, so the originals are kept and put back as soon as no RR match
    // is loaded (HQ, a normal run). The vanilla menu code stores the dirt item when an order is taken, and AddDirtItems
    // reads DirtiesTo of the delivered item when it is delivered, so applying this when the match loads is early enough.
    //
    // It also works out which items are servingware (Servingware): the clean item each dirty item washes back into
    // (the results of the dirty item's DerivedProcesses, and of its ExtendedDirtItem's), plus the vanilla Plate. Those are
    // what TopUpServingware keeps in stock.
    //
    // Not done yet: the plate's look (a to-go box model, milestone H). Sinks and dishwashers are out of the shop since
    // milestone F (Economy/ShopRules.cs).
    public class ApplyToGoServingware : GameSystemBase, IModSystem
    {
        private static Dictionary<int, Item> _originals;

        // The item left dirty servingware before the match (its DirtiesTo was cleared): a dish served on servingware.
        public static bool WasDirtying(int itemId) => _originals != null && _originals.ContainsKey(itemId);

        // Clean servingware item IDs while a match is loaded, else null.
        public static HashSet<int> Servingware { get; private set; }

        protected override void OnUpdate()
        {
            bool want = Has<SKitchenMarker>() && RRFeatures.IsMatch(EntityManager);
            if (want && _originals == null)
            {
                Apply();
            }
            else if (!want && _originals != null)
            {
                Restore();
            }
        }

        private static void Apply()
        {
            _originals = new Dictionary<int, Item>();
            var dirty = new HashSet<Item>();
            foreach (Item item in GameData.Main.Get<Item>())
            {
                if (item.DirtiesTo != null)
                {
                    _originals[item.ID] = item.DirtiesTo;
                    dirty.Add(item.DirtiesTo);
                    item.DirtiesTo = null;
                }
            }
            Servingware = new HashSet<int> { AssetReference.Plate };
            var dirtyIds = new HashSet<int>();
            foreach (Item d in dirty)
            {
                dirtyIds.Add(d.ID);
                if (d.ExtendedDirtItem != null)
                {
                    dirtyIds.Add(d.ExtendedDirtItem.ID);
                }
            }
            foreach (Item d in dirty)
            {
                AddCleanResults(d, dirtyIds);
                AddCleanResults(d.ExtendedDirtItem, dirtyIds);
            }
            var names = new List<string>();
            foreach (int id in Servingware)
            {
                names.Add(GameData.Main.TryGet(id, out Item i) ? i.name : id.ToString());
            }
            Debug.Log($"[RR] To-go serving on: {_originals.Count} items no longer leave dirty servingware; servingware kept in stock: {string.Join(", ", names)}");
        }

        // The clean servingware a dirty item turns back into: the results of its good DerivedProcesses, skipping results
        // that are themselves dirty (another item's DirtiesTo or its ExtendedDirtItem, e.g. "Plate - Dirty Soaked", a
        // step of washing) or that are still processed further (they are intermediate steps, not servingware).
        private static void AddCleanResults(Item dirtyItem, HashSet<int> dirtyIds)
        {
            if (dirtyItem?.DerivedProcesses == null)
            {
                return;
            }
            foreach (Item.ItemProcess p in dirtyItem.DerivedProcesses)
            {
                if (p.Result == null || p.IsBad || _originals.ContainsKey(p.Result.ID) || dirtyIds.Contains(p.Result.ID) || HasGoodProcess(p.Result))
                {
                    continue;
                }
                Servingware.Add(p.Result.ID);
            }
        }

        private static bool HasGoodProcess(Item item)
        {
            if (item.DerivedProcesses == null)
            {
                return false;
            }
            foreach (Item.ItemProcess p in item.DerivedProcesses)
            {
                if (p.Result != null && !p.IsBad)
                {
                    return true;
                }
            }
            return false;
        }

        private static void Restore()
        {
            foreach (KeyValuePair<int, Item> pair in _originals)
            {
                if (GameData.Main.TryGet(pair.Key, out Item item))
                {
                    item.DirtiesTo = pair.Value;
                }
            }
            Debug.Log($"[RR] To-go serving off: restored {_originals.Count} items");
            _originals = null;
            Servingware = null;
        }
    }

    // To-go containers come from an endless supply. Vanilla servingware providers (the plate stack is the plate's
    // DedicatedProvider, the one GrantNecessaryAppliances posts) are limited: TakeFromProvider.SendTransfer decrements
    // CItemProvider.Available when Maximum > 0, a plate only comes back when a dirty one is washed, and
    // ReplaceLimitedProvidersAtNight only refills at night. With DirtiesTo cleared and the delivered dish (plate and all)
    // destroyed by AcceptIntoOrderSatisfaction, a truck could serve only one stack of plated dishes per day. So during a
    // match every provider of a servingware item is topped back up to its Maximum the frame after something is taken.
    // Maximum and the rest of the provider are left alone (unlike Maximum = 0, which makes a provider infinite but also
    // changes transfer flags), so the vanilla stack view (LimitedItemSourceView, Amount = Available) just shows a full
    // stack. Only chunks whose CItemProvider changed are read (change filter), which covers newly placed providers and
    // every take. Entity-only and per run, so nothing needs restoring outside a match.
    //
    // Milestone H's seam: the to-go box look goes on these same providers (and the plate item); nothing here changes.
    // v0.2-C: topped up to Maximum - 1, not Maximum, so an empty container can be put back (see OnUpdate).
    public class TopUpServingware : GameSystemBase, IModSystem
    {
        private EntityQuery _providers;

        protected override void Initialise()
        {
            base.Initialise();
            _providers = GetEntityQuery(typeof(CItemProvider));
            _providers.SetChangedVersionFilter(typeof(CItemProvider));
        }

        protected override void OnUpdate()
        {
            HashSet<int> servingware = ApplyToGoServingware.Servingware;
            if (servingware == null || _providers.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            using NativeArray<Entity> entities = _providers.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                CItemProvider provider = EntityManager.GetComponentData<CItemProvider>(e);
                if (provider.Maximum <= 0 || !servingware.Contains(provider.ProvidedItem))
                {
                    continue;
                }
                // v0.2-C: an empty container can go back into its dispenser. Vanilla AcceptIntoProvider refuses a return
                // into a full provider (Available >= Maximum) or one with PreventReturns, so a dispenser is kept one short
                // of full and returns are allowed. Only an item equal to the provided one (an empty container) matches.
                int target = provider.Maximum > 1 ? provider.Maximum - 1 : provider.Maximum;
                if (provider.Available < target || provider.PreventReturns)
                {
                    provider.Available = Mathf.Max(provider.Available, target);
                    provider.PreventReturns = false;
                    EntityManager.SetComponentData(e, provider);
                }
            }
        }
    }
}
