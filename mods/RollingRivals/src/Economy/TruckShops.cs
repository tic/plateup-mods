using System.Collections.Generic;
using RollingRivals.Lot;
using RollingRivals.Match;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Economy
{
    // Each night each truck still in the match gets its own blueprint letters on its own apron and ring (roadmap "Money
    // and blueprints"; v0.2: RrConfig.BlueprintsPerTruck, 5), replacing RM CreateShopRequests (skipped in a match,
    // EconomyPatches). Same group as vanilla (EndOfDayProgressionGroup), once per night (SRrEconomy.ShopNight): on the
    // night's first frame, and on night 0 as soon as the match exists (vanilla's night-0 first frame comes before it). Not on
    // a restarted day, and not once the match has ended (the results night). Since v0.2 RR picks each letter itself
    // (TruckShopPicker: per-truck pool, upgraded letters at RrConfig.UpgradeChance, duplicates allowed) and makes it as
    // vanilla does (PostHelpers.CreateBlueprintLetter, vanilla price) on one of the truck's shop tiles (another free tile
    // of its area if that one is taken), tagged CRrOwned with its truck: only that truck's crew may open, carry or buy it
    // (LetterOwnerLock). Letters are made round-robin across trucks. Vanilla's every-fifth-night decoration shop is not
    // made: decor is out of the mode.
    // v0.2.1 (playtest): no letters on night 0, the first setup before day 1: nobody has any money yet, so they could only
    // be looked at. The night is still marked done (logged once). The reroll trigger was already only from night 1
    // (CreateRerollTriggers), which fits: there is nothing to reroll. Later nights are unchanged.
    [UpdateInGroup(typeof(EndOfDayProgressionGroup))]
    [UpdateAfter(typeof(CreateShopRequests))]
    [UpdateBefore(typeof(HandleNewShop))]
    public class CreateTruckShopRequests : GameSystemBase, IModSystem
    {
        // Letters requested per truck for the night in Night (SDay + 1) of match MatchId, and the tile of each request,
        // for CountDeliveredLetters. Host only; a match is never saved, so this doesn't need to survive a reload.
        public static readonly int[] Requested = new int[RrLot.MaxTrucks];
        public static readonly Dictionary<LayoutPosition, int> RequestedTiles = new Dictionary<LayoutPosition, int>();
        public static int Night;
        public static int MatchId;

        private int _poolMatch = -1;

        protected override void OnUpdate()
        {
            if (!Has<SIsNightTime>() || HasSingleton<SIsRestartedDay>() || !Require(out SRrMatch match) || match.Ended || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            int day = GetOrDefault<SDay>().Day;
            SRrEconomy economy = GetOrDefault<SRrEconomy>();
            if (economy.ShopNight == day + 1)
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            economy.ShopNight = day + 1;
            Set(economy);
            if (day <= 0 && !RrConfig.DevFirstSetupLetters)
            {
                Debug.Log("[RR] No blueprint letters for night 0 (the first setup: no truck has money yet)");
                return;
            }
            System.Array.Clear(Requested, 0, Requested.Length);
            RequestedTiles.Clear();
            Night = day + 1;
            MatchId = match.MatchId;
            int perTruck = RrConfig.BlueprintsPerTruck;
            if (_poolMatch != match.MatchId)
            {
                TruckShopPicker.Forget();
                _poolMatch = match.MatchId;
            }
            Dictionary<LayoutPosition, int> occupied = TruckTiles.Occupancy(EntityManager);
            var trucks = new List<(RrTruckSpace Space, int Dish)>();
            foreach (RrTruckSpace t in lot.Trucks)
            {
                Entity e = RrTrucks.Find(EntityManager, t.Index);
                if (e != Entity.Null && !RrTrucks.IsEliminated(EntityManager, e))
                {
                    trucks.Add((t, EntityManager.GetComponentData<CRrTruck>(e).Dish));
                }
            }
            var placed = new Dictionary<int, List<string>>();
            for (int k = 0; k < perTruck; k++)
            {
                foreach ((RrTruckSpace t, int dish) in trucks)
                {
                    LayoutPosition? tile = k < t.ShopTiles.Length && !TruckTiles.IsOccupied(occupied, t.ShopTiles[k])
                        ? t.ShopTiles[k]
                        : TruckTiles.FreeTile(TileManager, t, occupied);
                    if (tile == null)
                    {
                        Debug.LogWarning($"[RR] Truck {t.Index} has no free tile for blueprint letter {k + 1}");
                        continue;
                    }
                    int appliance = TruckShopPicker.Pick(dish, out bool upgraded);
                    if (appliance == 0)
                    {
                        Debug.LogWarning($"[RR] Truck {t.Index} has an empty blueprint pool; letter {k + 1} not made");
                        continue;
                    }
                    TruckTiles.Occupy(occupied, tile.Value, 1);
                    TruckShopPicker.CreateLetter(EntityManager, RrTruckSpace.World(tile.Value), t.Index, appliance);
                    Requested[t.Index]++;
                    RequestedTiles[tile.Value] = t.Index;
                    if (!placed.TryGetValue(t.Index, out List<string> at))
                    {
                        placed[t.Index] = at = new List<string>();
                    }
                    at.Add($"{StartingKits.Name(appliance)}{(upgraded ? " (upgraded)" : "")} at ({tile.Value.x},{tile.Value.y})");
                }
            }
            foreach (KeyValuePair<int, List<string>> p in placed)
            {
                Debug.Log($"[RR] Shop for night {day}: truck {p.Key}: {p.Value.Count} letters: {string.Join(", ", p.Value)}");
            }
        }
    }

    // Reports the letters each truck really got for the night, once no CNewShop request is left (since v0.2 RR makes its
    // letters directly; a truck with an empty pool gets fewer). Counts only blueprint letters on the
    // tiles RR asked for (not, say, vanilla's free starting letter, which DropVanillaParcels removes a moment later).
    // Logs the count per truck, and a warning for a truck that got fewer than it asked for.
    [UpdateInGroup(typeof(EndOfDayProgressionGroup))]
    [UpdateAfter(typeof(HandleNewShop))]
    public class CountDeliveredLetters : GameSystemBase, IModSystem
    {
        private EntityQuery _requests;
        private EntityQuery _letters;
        private readonly int[] _delivered = new int[RrLot.MaxTrucks];
        private int _countedNight;

        protected override void Initialise()
        {
            base.Initialise();
            _requests = GetEntityQuery(typeof(CNewShop));
            _letters = GetEntityQuery(typeof(CLetterBlueprint), typeof(CPosition));
        }

        protected override void OnUpdate()
        {
            int night = CreateTruckShopRequests.Night;
            if (night == 0 || night == _countedNight || !_requests.IsEmpty || !RRFeatures.IsMatch(EntityManager)
                || GetOrDefault<SDay>().Day + 1 != night || !Require(out SRrMatch match) || match.MatchId != CreateTruckShopRequests.MatchId)
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            _countedNight = night;
            System.Array.Clear(_delivered, 0, _delivered.Length);
            using (NativeArray<CPosition> letters = _letters.ToComponentDataArray<CPosition>(Allocator.Temp))
            {
                foreach (CPosition p in letters)
                {
                    LayoutPosition tile = new LayoutPosition(Mathf.RoundToInt(p.Position.x), Mathf.RoundToInt(p.Position.z));
                    if (CreateTruckShopRequests.RequestedTiles.TryGetValue(tile, out int t) && t >= 0 && t < _delivered.Length)
                    {
                        _delivered[t]++;
                    }
                }
            }
            var parts = new List<string>();
            for (int t = 0; t < lot.TruckCount; t++)
            {
                if (CreateTruckShopRequests.Requested[t] == 0)
                {
                    continue;
                }
                parts.Add($"truck {t}: {_delivered[t]}");
                if (_delivered[t] < CreateTruckShopRequests.Requested[t])
                {
                    Debug.LogWarning($"[RR] Truck {t} got {_delivered[t]} of the {CreateTruckShopRequests.Requested[t]} blueprint letters it asked for on night {night - 1} (no shop option left)");
                }
            }
            Debug.Log($"[RR] Blueprint letters delivered for night {night - 1}: {string.Join(", ", parts)}");
        }
    }

    // One shop reroll trigger per truck still in the match on its apron (replaces RM CreateRerollTrigger, skipped in a
    // match: it made one AssetReference.ShopRerollTrigger at GetRerollTile(), on the street). Like vanilla, only from the
    // first night after a day (SDay > 0). A trigger already in the truck's area (a reload) is kept. Created like
    // CreateServingHatches creates the hatch: CCreateAppliance + CPosition, the tile claimed in TileManager.
    // A truck that is eliminated loses its trigger and its letters at once, and once the match has ended every trigger and
    // letter goes (any time of day): no shop after the results.
    public class CreateRerollTriggers : RestaurantSystem, IModSystem
    {
        private EntityQuery _triggers;
        private EntityQuery _pending;
        private EntityQuery _letters;
        private readonly HashSet<int> _has = new HashSet<int>();
        private EntityQuery[] _retired;

        protected override void Initialise()
        {
            base.Initialise();
            _triggers = GetEntityQuery(typeof(CRerollShopAfterDuration), typeof(CPosition));
            _pending = GetEntityQuery(typeof(CCreateAppliance), typeof(CPosition));
            _letters = GetEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
            });
            _retired = new[] { _triggers, _letters };
        }

        protected override void OnUpdate()
        {
            if (!Require(out SRrMatch match) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            Retire(lot, match.Ended);
            if (match.Ended || !Has<SIsNightTime>() || GetOrDefault<SDay>().Day <= 0)
            {
                return;
            }
            _has.Clear();
            using (NativeArray<CPosition> triggers = _triggers.ToComponentDataArray<CPosition>(Allocator.Temp))
            {
                foreach (CPosition p in triggers)
                {
                    _has.Add(lot.Locate(p.Position, out _));
                }
            }
            using (NativeArray<Entity> pending = _pending.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in pending)
                {
                    if (EntityManager.GetComponentData<CCreateAppliance>(e).ID == AssetReference.ShopRerollTrigger)
                    {
                        _has.Add(lot.Locate(EntityManager.GetComponentData<CPosition>(e).Position, out _));
                    }
                }
            }
            Dictionary<LayoutPosition, int> occupied = null;
            foreach (RrTruckSpace t in lot.Trucks)
            {
                Entity truck = RrTrucks.Find(EntityManager, t.Index);
                if (_has.Contains(t.Index) || truck == Entity.Null || RrTrucks.IsEliminated(EntityManager, truck))
                {
                    continue;
                }
                occupied ??= TruckTiles.Occupancy(EntityManager);
                LayoutPosition? tile = TruckTiles.IsOccupied(occupied, t.RerollTile) ? TruckTiles.FreeTile(TileManager, t, occupied) : t.RerollTile;
                if (tile == null)
                {
                    continue;
                }
                Vector3 pos = RrTruckSpace.World(tile.Value);
                Entity e = EntityManager.CreateEntity();
                EntityManager.AddComponentData(e, new CCreateAppliance { ID = AssetReference.ShopRerollTrigger });
                EntityManager.AddComponentData(e, new CPosition(pos));
                TileManager.SetOccupant(pos, e);
                TruckTiles.Occupy(occupied, tile.Value, 1);
                Debug.Log($"[RR] Shop reroll trigger for truck {t.Index} at ({tile.Value.x},{tile.Value.y})");
            }
        }

        // Removes the triggers and letters of eliminated trucks, or of every truck once the match has ended.
        private void Retire(RrLot lot, bool all)
        {
            if (_triggers.IsEmpty && _letters.IsEmpty)
            {
                return;
            }
            int removed = 0;
            foreach (EntityQuery query in _retired)
            {
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                foreach (Entity e in entities)
                {
                    int t = RrOwnership.TruckOf(EntityManager, lot, e);
                    Entity truck = RrTrucks.Find(EntityManager, t);
                    if (all || (truck != Entity.Null && RrTrucks.IsEliminated(EntityManager, truck)))
                    {
                        ShopLetters.Destroy(EntityManager, TileManager, e);
                        removed++;
                    }
                }
            }
            if (removed > 0)
            {
                Debug.Log($"[RR] Shop removed ({removed} reroll triggers and letters): {(all ? "the match is over" : "their truck is out")}");
            }
        }
    }

    // A truck rerolls its own shop with its own money and its own climbing cost (roadmap "Money and blueprints"),
    // replacing RM RerollShopAfterDuration (skipped in a match), which charged the shared SMoney, raised one run-wide
    // SRerollCost and asked RM HandleShopReroll to replace every letter of every truck. When a reroll trigger's hold
    // completes (CTakesDuration active, no time left: KM UpdateTakesDuration makes that last one frame) and its truck can
    // pay (ShopAffordability already stops the hold otherwise, and while the truck has no opened blueprint), each of the
    // truck's unbought blueprints standing in its area is replaced in place by an opened one, as HandleShopReroll does:
    // destroyed, and an opened letter from TruckShopPicker at its position (v0.2). Only if at least one is replaced, the
    // truck pays its CRrRerollCost and the cost goes up by RrConfig.RerollCostStep (v0.2: +1, was vanilla's +10;
    // never reset). Not replaced: blueprints a player is carrying (vanilla HandleShopReroll replaces those too, at a post
    // tile: a deliberate deviation, there is no post tile for one truck), and a blueprint whose purchase hold completed this
    // frame: RM PurchaseAfterDuration only turns it into the bought appliance at the end of the frame (ECB.End), and this
    // runs before it, so destroying it would leave vanilla's queued commands on a dead entity. Other trucks' letters are
    // never touched.
    [UpdateBefore(typeof(PurchaseAfterDuration))]
    public class RerollTruckShops : GameSystemBase, IModSystem
    {
        private EntityQuery _triggers;
        private EntityQuery _letters;
        private readonly List<Entity> _replace = new List<Entity>();

        protected override void Initialise()
        {
            base.Initialise();
            _triggers = GetEntityQuery(typeof(CRerollShopAfterDuration), typeof(CTakesDuration), typeof(CPosition));
            _letters = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPosition) },
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
                None = new ComponentType[] { typeof(CHeldBy) },
            });
        }

        protected override void OnUpdate()
        {
            if (_triggers.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            using NativeArray<Entity> triggers = _triggers.ToEntityArray(Allocator.Temp);
            foreach (Entity trigger in triggers)
            {
                CTakesDuration d = EntityManager.GetComponentData<CTakesDuration>(trigger);
                if (!d.Active || d.Remaining > 0f)
                {
                    continue;
                }
                int truck = RrOwnership.TruckOf(EntityManager, lot, trigger);
                if (truck < 0)
                {
                    continue;
                }
                int cost = TruckMoney.RerollCost(EntityManager, truck);
                int money = TruckMoney.Get(EntityManager, truck);
                if (money < cost)
                {
                    continue;
                }
                Replaceable(lot, truck);
                if (_replace.Count == 0)
                {
                    Debug.Log($"[RR] Truck {truck}'s reroll has no letter to replace; nothing charged");
                    continue;
                }
                TruckMoney.Set(EntityManager, truck, money - cost);
                TruckMoney.SetRerollCost(EntityManager, truck, cost + RrConfig.RerollCostStep);
                Entity truckEntity = RrTrucks.Find(EntityManager, truck);
                int dish = truckEntity != Entity.Null ? EntityManager.GetComponentData<CRrTruck>(truckEntity).Dish : 0;
                foreach (Entity letter in _replace)
                {
                    Vector3 pos = EntityManager.GetComponentData<CPosition>(letter).Position;
                    ShopLetters.Destroy(EntityManager, TileManager, letter);
                    int appliance = TruckShopPicker.Pick(dish, out _);
                    if (appliance != 0)
                    {
                        TruckShopPicker.CreateOpenedLetter(EntityManager, pos, truck, appliance);
                    }
                }
                Debug.Log($"[RR] Truck {truck} rerolled its shop for {cost} ({_replace.Count} letters replaced); next reroll {TruckMoney.RerollCost(EntityManager, truck)};"
                    + $" money {money - cost}");
            }
        }

        // The truck's letters a reroll replaces: in its area, not carried, and not being bought this frame.
        private void Replaceable(RrLot lot, int truck)
        {
            _replace.Clear();
            using NativeArray<Entity> letters = _letters.ToEntityArray(Allocator.Temp);
            foreach (Entity letter in letters)
            {
                if (RrOwnership.TruckOf(EntityManager, lot, letter) != truck)
                {
                    continue;
                }
                if (Require(letter, out CTakesDuration hold) && hold.Active && hold.Remaining <= 0f && Has<CPurchaseAfterDuration>(letter))
                {
                    continue;
                }
                _replace.Add(letter);
            }
        }
    }

    // Removes a shop letter (or trigger) cleanly: the carrier's hands emptied, its tile freed in TileManager.
    public static class ShopLetters
    {
        public static void Destroy(EntityManager em, TileManager tiles, Entity e)
        {
            if (em.HasComponent<CHeldBy>(e))
            {
                Entity holder = em.GetComponentData<CHeldBy>(e).Holder;
                if (em.Exists(holder) && em.HasComponent<CItemHolder>(holder) && em.GetComponentData<CItemHolder>(holder).HeldItem == e)
                {
                    em.SetComponentData(holder, default(CItemHolder));
                }
            }
            if (em.HasComponent<CPosition>(e))
            {
                Vector3 pos = em.GetComponentData<CPosition>(e).Position;
                if (tiles.GetOccupant(pos) == e)
                {
                    tiles.SetOccupant(pos, Entity.Null);
                }
            }
            em.DestroyEntity(e);
        }

        public static int Appliance(EntityManager em, Entity letter) =>
            em.HasComponent<CLetterBlueprint>(letter) ? em.GetComponentData<CLetterBlueprint>(letter).ApplianceID
            : em.HasComponent<CApplianceBlueprint>(letter) ? em.GetComponentData<CApplianceBlueprint>(letter).Appliance : 0;
    }

    // Letters not bought are gone when the day starts (roadmap "Money and blueprints"): every blueprint letter, closed
    // (CLetterBlueprint) or opened and still for sale (CApplianceBlueprint), carried ones included (the carrier's hands
    // are emptied), on the first frame of each day. Not one standing on an appliance (v0.2: the Research Desk). Vanilla only clears the ones on the sidewalk, by its sidewalk rule.
    public class ClearUnboughtLetters : StartOfDaySystem, IModSystem
    {
        private EntityQuery _letters;

        protected override void Initialise()
        {
            base.Initialise();
            _letters = GetEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
            });
        }

        protected override void OnUpdate()
        {
            if (_letters.IsEmpty || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            RrLot lot = RrLot.Host(EntityManager);
            var counts = new Dictionary<int, int>();
            var names = new List<string>();
            using NativeArray<Entity> letters = _letters.ToEntityArray(Allocator.Temp);
            foreach (Entity letter in letters)
            {
                // v0.2: a blueprint on an appliance (the truck's Research Desk) is kept, as in vanilla.
                if (Has<CHeldBy>(letter) && !Has<CPlayer>(GetComponent<CHeldBy>(letter).Holder))
                {
                    continue;
                }
                int truck = RrOwnership.TruckOf(EntityManager, lot, letter);
                names.Add(StartingKits.Name(ShopLetters.Appliance(EntityManager, letter)));
                counts.TryGetValue(truck, out int n);
                counts[truck] = n + 1;
                ShopLetters.Destroy(EntityManager, TileManager, letter);
            }
            var parts = new List<string>();
            foreach (KeyValuePair<int, int> c in counts)
            {
                parts.Add($"truck {c.Key}: {c.Value}");
            }
            Debug.Log($"[RR] Unbought blueprint letters cleared at the start of day {GetOrDefault<SDay>().Day} ({string.Join(", ", parts)}: {string.Join(", ", names)})");
        }
    }

    // No vanilla parcel and no forbidden letter in a match. Each truck's kit is placed unpacked (TruckKits) and nothing
    // else is granted, but vanilla still makes parcels on night 0 (RM HandleNewDish's appliances and HandleNewIngredients'
    // ingredient parcels for every truck's dish against the whole run, so one truck's appliances would stop another's;
    // CreateStartingItems' bonus items, which RR strips in HQ already, RrMatchStart.StripHqStartingState) and RM
    // ProvideStartingEnvelopes posts a free booking-desk blueprint letter (or parcel) on a new run once the player level is
    // 1 or more. So, any time of day, every appliance or ingredient parcel without CRrOwned, and every blueprint letter
    // (closed or opened) for an appliance ShopRules removes, is destroyed as soon as it appears, with a log line.
    // (Replaces milestone D's RemoveTableParcels.)
    public class DropVanillaParcels : GameSystemBase, IModSystem
    {
        private EntityQuery _parcels;
        private EntityQuery _letters;
        private readonly List<string> _names = new List<string>();
        private readonly List<Entity> _drop = new List<Entity>();

        protected override void Initialise()
        {
            base.Initialise();
            _parcels = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CLetter) },
                Any = new ComponentType[] { typeof(CLetterAppliance), typeof(CLetterIngredient) },
                None = new ComponentType[] { typeof(CRrOwned) },
            });
            _letters = GetEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
            });
        }

        protected override void OnUpdate()
        {
            if ((_parcels.IsEmpty && _letters.IsEmpty) || !RRFeatures.IsMatch(EntityManager))
            {
                return;
            }
            _names.Clear();
            _drop.Clear();
            using (NativeArray<Entity> parcels = _parcels.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in parcels)
                {
                    _names.Add(Require(e, out CLetterAppliance appliance)
                        ? StartingKits.Name(appliance.ApplianceID)
                        : "ingredient " + StartingKits.Name(EntityManager.GetComponentData<CLetterIngredient>(e).IngredientID));
                    _drop.Add(e);
                }
            }
            using (NativeArray<Entity> letters = _letters.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in letters)
                {
                    int id = ShopLetters.Appliance(EntityManager, e);
                    if (ShopRules.Judge(id, out string why) == ShopVerdict.Remove)
                    {
                        _names.Add($"blueprint letter {StartingKits.Name(id)} ({why})");
                        _drop.Add(e);
                    }
                }
            }
            if (_drop.Count == 0)
            {
                return;
            }
            foreach (Entity e in _drop)
            {
                ShopLetters.Destroy(EntityManager, TileManager, e);
            }
            Debug.Log($"[RR] Vanilla parcels and letters dropped ({_names.Count}): {string.Join(", ", _names)}; each truck has its own kit and shop");
        }
    }
}
