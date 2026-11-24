using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using UnityEngine;

namespace FoodTruckFrenzy.ToGo
{
    // Q-H, research option A: food goes out in to-go containers that never come back, so there is no dishwashing.
    // During an FTF match every item's DirtiesTo is cleared, so eaten food leaves no dirty plate, cup or bowl behind.
    // GameData is shared by every run in the session, so the originals are kept and put back as soon as no FTF match
    // is loaded (HQ, a normal run). The vanilla menu code stores the dirt item when an order is taken, so applying
    // this when the match loads is early enough.
    //
    // Not done yet: the plate's look (a to-go box model, M8) and the shop/starting-item removal of sinks and
    // dishwashers (M6, needs the inventory dump).
    public class ApplyToGoServingware : GameSystemBase, IModSystem
    {
        private static Dictionary<int, Item> _originals;

        protected override void OnUpdate()
        {
            bool want = Has<SKitchenMarker>() && FTFFeatures.IsMatch(EntityManager);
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
            foreach (Item item in GameData.Main.Get<Item>())
            {
                if (item.DirtiesTo != null)
                {
                    _originals[item.ID] = item.DirtiesTo;
                    item.DirtiesTo = null;
                }
            }
            Debug.Log($"[FTF] To-go serving on: {_originals.Count} items no longer leave dirty servingware");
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
            Debug.Log($"[FTF] To-go serving off: restored {_originals.Count} items");
            _originals = null;
        }
    }
}
