using System.Collections.Generic;
using FoodTruckFrenzy.Identity;
using FoodTruckFrenzy.Lot;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using UnityEngine;

namespace FoodTruckFrenzy.Hatch
{
    // Two tile rules of a match, kept by WriteHatchSeats (Update every frame it runs) and dropped by
    // ForgetMatchTileRules as soon as no match lot is loaded (it runs in every scene, so the HQ never keeps them):
    //  - reaching the serving shelf through the window (user decision 2026-11-26). KC TileManager.CanReach (what KC
    //    AttemptInteraction asks before a player acts on a tile) allows a neighbour in another room only through the
    //    tile's CLayoutRoomTile.Reachability, and LayoutBuilder does not open it across a Hatch feature: in game a player
    //    could not act across the hatch. The pairs (inside window tile, shelf tile) of every truck are opened, both ways;
    //  - nothing may be put down on a truck's rename spot (its hidden nameplate stands there on the Floor layer, and KM
    //    PickUpAndDropAppliance.PerformDrop only checks the Default layer: a dropped appliance would take the rename
    //    interaction and be cleared at the start of the day).
    // Host only, like the systems that ask.
    public static class HatchReach
    {
        private static readonly HashSet<long> Pairs = new HashSet<long>();
        private static readonly HashSet<long> RenameSpots = new HashSet<long>();
        private static FtfLot _lot;

        private static long Key(int x1, int z1, int x2, int z2) =>
            ((long)(x1 & 0xFFFF) << 48) | ((long)(z1 & 0xFFFF) << 32) | ((long)(x2 & 0xFFFF) << 16) | (long)(z2 & 0xFFFF);

        private static long Tile(Vector3 p) => Key(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z), 0, 0);

        public static bool Active => _lot != null;

        public static void Update(FtfLot lot)
        {
            if (ReferenceEquals(lot, _lot))
            {
                return;
            }
            _lot = lot;
            Pairs.Clear();
            RenameSpots.Clear();
            foreach (FtfTruckSpace t in lot.Trucks)
            {
                Pairs.Add(Key(t.HatchInside.x, t.HatchInside.y, t.WindowTile.x, t.WindowTile.y));
                Pairs.Add(Key(t.WindowTile.x, t.WindowTile.y, t.HatchInside.x, t.HatchInside.y));
                RenameSpots.Add(Tile(CreateTruckNameplates.SignTile(t)));
            }
            Debug.Log($"[FTF] Hatch reach: {lot.Trucks.Count} inside window tiles reach their shelves through the window; {RenameSpots.Count} rename spots kept clear");
        }

        public static void Clear()
        {
            if (_lot == null && Pairs.Count == 0)
            {
                return;
            }
            _lot = null;
            Pairs.Clear();
            RenameSpots.Clear();
            Debug.Log("[FTF] Hatch reach and rename spots cleared (no match lot)");
        }

        public static bool Allowed(IntVector3 from, IntVector3 to) => Pairs.Count > 0 && Pairs.Contains(Key(from.x, from.z, to.x, to.z));

        public static bool IsRenameSpot(Vector3 p) => RenameSpots.Count > 0 && RenameSpots.Contains(Tile(p));

        public sealed class ReachReport
        {
            public int pairs;
            public int renameSpots;
        }

        // Test hook (host).
        public static ReachReport Report() => new ReachReport { pairs = Pairs.Count, renameSpots = RenameSpots.Count };
    }

    [HarmonyPatch(typeof(TileManager), nameof(TileManager.CanReach))]
    public static class HatchReachPatch
    {
        public static void Postfix(IntVector3 from, IntVector3 to, ref bool __result)
        {
            if (!__result && HatchReach.Allowed(from, to))
            {
                __result = true;
            }
        }
    }

    [HarmonyPatch(typeof(PickUpAndDropAppliance), "PerformDrop")]
    public static class NoDropOnRenameSpot
    {
        public static bool Prefix(ref CAttemptingInteraction interact, ref bool __result)
        {
            if (!HatchReach.IsRenameSpot(interact.Location))
            {
                return true;
            }
            {
                // Every time (a player action, rare): a log line once per process would be missed by a later test.
                Debug.Log($"[FTF] Drop on a truck's rename spot ({interact.Location.x:0},{interact.Location.z:0}) refused");
            }
            __result = false;
            return false;
        }
    }

    // Drops the match's tile rules whenever no match lot is loaded (every scene, the HQ included).
    public class ForgetMatchTileRules : GenericSystemBase, IModSystem
    {
        protected override void OnUpdate()
        {
            if (HatchReach.Active && !Has<FoodTruckFrenzy.Match.SFtfLot>())
            {
                HatchReach.Clear();
            }
        }
    }
}
