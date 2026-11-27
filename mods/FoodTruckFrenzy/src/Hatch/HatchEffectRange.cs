using System.Collections.Generic;
using FoodTruckFrenzy.Lot;
using FoodTruckFrenzy.Match;
using Kitchen;
using Kitchen.Layouts;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Hatch
{
    // User decisions (2026-11-26): in a match, a table effect from an appliance near the serving hatch (the hob's
    // "Decreased patience", the bin's and sink's "Increased mess", ...) reaches the hatch only from a tile directly
    // touching it; since the serving shelf moved outside, "touching" is the inside tile at the window plus the two tiles
    // either side of it along the wall (Touches), edge only.
    //
    // How vanilla reaches a table: KM DetermineTiles (DetermineEffectsGroup, run while SRequireEffectUpdate exists: every
    // night frame and the first day frame, RM TriggerEffectResetAtStart) adds to every CAffectedBy buffer each appliance
    // with CAppliesEffect + CEffectRangeTiles whose Chebyshev distance is at most Tiles + 0.25 and, unless PassThroughWalls,
    // in the same room (KC TileManager.GetRoom); KM ResetEffects (EffectsGroup, OrderFirst) clears the buffers first. Then
    // KM ApplyTableModifiers (ApplyEffectsGroup, every frame) multiplies each active CTableModifier of the set's parts'
    // CAffectedBy into CTableSetModifier, and lists their EffectRepresentation as CTableAffectedBy (the icons
    // TableIndicatorView draws over the table). The shelf stands outside on the ring, another room than the kitchen, so
    // vanilla adds no kitchen appliance to it (and might add one standing on the ring).
    //
    // Right after DetermineTiles, in a match, this sets each hatch's tile-range effects itself: every tile-range effect
    // vanilla added is removed, and every tile-range effect appliance standing on one of the truck's touching tiles is
    // added. The modifier and its icon go together. Other ranges (room, global, table set) are left to vanilla and to the
    // shop rules (F removes them). The log counts the appliances vanilla's range would have reached from the inside tile.
    [UpdateInGroup(typeof(DetermineEffectsGroup))]
    [UpdateAfter(typeof(DetermineTiles))]
    public class HatchEffectRange : GameEffectSystemBase, IModSystem
    {
        private EntityQuery _hatches;
        private EntityQuery _effectors;
        private readonly Dictionary<int, int> _logged = new Dictionary<int, int>();
        private readonly List<Entity> _kept = new List<Entity>();

        protected override void Initialise()
        {
            base.Initialise();
            _hatches = GetEntityQuery(typeof(CFtfHatch), typeof(CAffectedBy), typeof(CPosition));
            _effectors = GetEntityQuery(typeof(CAppliesEffect), typeof(CEffectRangeTiles), typeof(CPosition));
        }

        // The one adjacency rule, in the truck's own frame: the inside tile at the window (Local(0, 0)) and the two tiles
        // beside it along the wall (Local(-1, 0), Local(1, 0)).
        public static bool Touches(FtfTruckSpace truck, Vector3 appliance)
        {
            Vector2Int local = truck.LocalOf(new LayoutPosition(Mathf.RoundToInt(appliance.x), Mathf.RoundToInt(appliance.z)));
            return local.y == 0 && Mathf.Abs(local.x) <= 1;
        }

        protected override void OnUpdate()
        {
            if (_hatches.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            using NativeArray<Entity> hatches = _hatches.ToEntityArray(Allocator.Temp);
            using NativeArray<Entity> effectors = _effectors.ToEntityArray(Allocator.Temp);
            foreach (Entity hatch in hatches)
            {
                int truck = EntityManager.GetComponentData<CFtfHatch>(hatch).Truck;
                FtfTruckSpace space = lot.Truck(truck);
                if (space == null)
                {
                    continue;
                }
                DynamicBuffer<CAffectedBy> affected = EntityManager.GetBuffer<CAffectedBy>(hatch);
                for (int i = affected.Length - 1; i >= 0; i--)
                {
                    if (Has<CEffectRangeTiles>(affected[i]))
                    {
                        affected.RemoveAt(i);
                    }
                }
                _kept.Clear();
                int dropped = 0;
                Vector3 inside = FtfTruckSpace.World(space.HatchInside);
                foreach (Entity source in effectors)
                {
                    Vector3 p = EntityManager.GetComponentData<CPosition>(source).Position;
                    if (Touches(space, p))
                    {
                        affected = EntityManager.GetBuffer<CAffectedBy>(hatch);
                        affected.Add(source);
                        _kept.Add(source);
                    }
                    else if (Mathf.Max(Mathf.Abs(p.x - inside.x), Mathf.Abs(p.z - inside.z)) <= EntityManager.GetComponentData<CEffectRangeTiles>(source).Tiles + 0.25f)
                    {
                        dropped++;
                    }
                }
                // A cheap key of what is kept and how many were dropped; the log line is built only when it changes.
                int key = dropped;
                foreach (Entity e in _kept)
                {
                    key = (key * 31) + e.Index;
                }
                if (!_logged.TryGetValue(truck, out int last) || last != key)
                {
                    _logged[truck] = key;
                    var kept = new List<string>();
                    foreach (Entity e in _kept)
                    {
                        Vector3 p = EntityManager.GetComponentData<CPosition>(e).Position;
                        kept.Add($"{Name(e)} at ({p.x:0},{p.z:0})");
                    }
                    string summary = $"{(kept.Count == 0 ? "none" : string.Join(", ", kept))}; {dropped} further away dropped";
                    Debug.Log($"[FTF] Hatch {truck} table effects from touching appliances: {summary}");
                }
            }
        }

        private string Name(Entity e) =>
            Require(e, out CAppliance a) && KitchenData.GameData.Main.TryGet(a.ID, out KitchenData.Appliance gdo) ? gdo.name : e.ToString();
    }
}
