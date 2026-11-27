using System.Collections.Generic;
using FoodTruckFrenzy.Lot;
using FoodTruckFrenzy.Match;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace FoodTruckFrenzy.Economy
{
    // Each night each truck still in the match gets its own blueprint letters on its own apron (roadmap "Money and
    // blueprints": FtfConfig.BlueprintsPerTruck, 3), replacing RM CreateShopRequests (skipped in a match,
    // EconomyPatches). Same group as vanilla (EndOfDayProgressionGroup), once per night (SFtfEconomy.ShopNight): on the
    // night's first frame, and on night 0 as soon as the match exists (vanilla's night-0 first frame comes before it). Not on
    // a restarted day, and not once the match has ended (the results night). For each letter it makes vanilla's own
    // request, CNewShop with FixedLocation on one of the truck's shop tiles (another free tile of its area if that one is
    // taken), and vanilla HandleNewShop (not patched) picks the appliance from the shop options (FtfShopFilter has taken
    // out what FTF removes) and prices it as vanilla (PurchaseCost); HandleNewShop drops a request no option matches
    // without a word, so CountDeliveredLetters reports what really arrived. Requests are made round-robin across trucks;
    // HandleNewShop offers each appliance once per pass (TmpOffered), so no two trucks get the same appliance on the same
    // night (coordinator decision 6). Staples: vanilla's share of staple letters (StapleCount / TotalShopCount, 4 of 5
    // early), applied to each truck's letters (2 of 3 early, fewer later), no more than there are staple options.
    // Vanilla's every-fifth-night decoration shop is not made: decor is out of the mode.
    [UpdateInGroup(typeof(EndOfDayProgressionGroup))]
    [UpdateAfter(typeof(CreateShopRequests))]
    [UpdateBefore(typeof(HandleNewShop))]
    public class CreateTruckShopRequests : GameSystemBase, IModSystem
    {
        // Letters requested per truck for the night in Night (SDay + 1) of match MatchId, and the tile of each request,
        // for CountDeliveredLetters. Host only; a match is never saved, so this doesn't need to survive a reload.
        public static readonly int[] Requested = new int[FtfLot.MaxTrucks];
        public static readonly Dictionary<LayoutPosition, int> RequestedTiles = new Dictionary<LayoutPosition, int>();
        public static int Night;
        public static int MatchId;

        private EntityQuery _options;

        protected override void Initialise()
        {
            base.Initialise();
            _options = GetEntityQuery(typeof(CShopBuilderOption));
        }

        protected override void OnUpdate()
        {
            if (!Has<SIsNightTime>() || HasSingleton<SIsRestartedDay>() || !Require(out SFtfMatch match) || match.Ended || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            int day = GetOrDefault<SDay>().Day;
            SFtfEconomy economy = GetOrDefault<SFtfEconomy>();
            if (economy.ShopNight == day + 1)
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            if (lot == null)
            {
                return;
            }
            economy.ShopNight = day + 1;
            Set(economy);
            System.Array.Clear(Requested, 0, Requested.Length);
            RequestedTiles.Clear();
            Night = day + 1;
            MatchId = match.MatchId;
            int perTruck = FtfConfig.BlueprintsPerTruck;
            int stapleOptions = 0;
            using (NativeArray<CShopBuilderOption> options = _options.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp))
            {
                foreach (CShopBuilderOption o in options)
                {
                    if (o.TakesStapleSlot)
                    {
                        stapleOptions++;
                    }
                }
            }
            int staples = Mathf.Clamp(Mathf.RoundToInt((float)DifficultyHelpers.StapleCount(day) * perTruck / Mathf.Max(1, DifficultyHelpers.TotalShopCount(day))), 0, perTruck);
            Dictionary<LayoutPosition, int> occupied = TruckTiles.Occupancy(EntityManager);
            var trucks = new List<FtfTruckSpace>();
            foreach (FtfTruckSpace t in lot.Trucks)
            {
                Entity e = FtfTrucks.Find(EntityManager, t.Index);
                if (e != Entity.Null && !FtfTrucks.IsEliminated(EntityManager, e))
                {
                    trucks.Add(t);
                }
            }
            var placed = new Dictionary<int, List<string>>();
            int staplesLeft = stapleOptions;
            for (int k = 0; k < perTruck; k++)
            {
                foreach (FtfTruckSpace t in trucks)
                {
                    LayoutPosition? tile = k < t.ShopTiles.Length && !TruckTiles.IsOccupied(occupied, t.ShopTiles[k])
                        ? t.ShopTiles[k]
                        : TruckTiles.FreeTile(TileManager, t, occupied);
                    if (tile == null)
                    {
                        Debug.LogWarning($"[FTF] Truck {t.Index} has no free tile for blueprint letter {k + 1}");
                        continue;
                    }
                    TruckTiles.Occupy(occupied, tile.Value, 1);
                    bool staple = k < staples && staplesLeft > 0;
                    if (staple)
                    {
                        staplesLeft--;
                    }
                    Entity request = EntityManager.CreateEntity(typeof(CNewShop));
                    EntityManager.SetComponentData(request, new CNewShop
                    {
                        Tags = staple ? ShoppingTags.Basic : ShoppingTagsExtensions.DefaultShoppingTag,
                        FixedLocation = true,
                        Location = FtfTruckSpace.World(tile.Value),
                    });
                    Requested[t.Index]++;
                    RequestedTiles[tile.Value] = t.Index;
                    if (!placed.TryGetValue(t.Index, out List<string> at))
                    {
                        placed[t.Index] = at = new List<string>();
                    }
                    at.Add($"({tile.Value.x},{tile.Value.y}){(staple ? " staple" : "")}");
                }
            }
            foreach (KeyValuePair<int, List<string>> p in placed)
            {
                Debug.Log($"[FTF] Shop for night {day}: truck {p.Key}: {p.Value.Count} letter requests at {string.Join(", ", p.Value)}");
            }
        }
    }

    // Reports the letters each truck really got for the night, once vanilla HandleNewShop has handled every request (no
    // CNewShop left): HandleNewShop silently drops a request no shop option matches. Counts only blueprint letters on the
    // tiles FTF asked for (not, say, vanilla's free starting letter, which DropVanillaParcels removes a moment later).
    // Logs the count per truck, and a warning for a truck that got fewer than it asked for.
    [UpdateInGroup(typeof(EndOfDayProgressionGroup))]
    [UpdateAfter(typeof(HandleNewShop))]
    public class CountDeliveredLetters : GameSystemBase, IModSystem
    {
        private EntityQuery _requests;
        private EntityQuery _letters;
        private readonly int[] _delivered = new int[FtfLot.MaxTrucks];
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
            if (night == 0 || night == _countedNight || !_requests.IsEmpty || !FTFFeatures.IsMatch(EntityManager)
                || GetOrDefault<SDay>().Day + 1 != night || !Require(out SFtfMatch match) || match.MatchId != CreateTruckShopRequests.MatchId)
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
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
                    Debug.LogWarning($"[FTF] Truck {t} got {_delivered[t]} of the {CreateTruckShopRequests.Requested[t]} blueprint letters it asked for on night {night - 1} (no shop option left)");
                }
            }
            Debug.Log($"[FTF] Blueprint letters delivered for night {night - 1}: {string.Join(", ", parts)}");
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
            if (!Require(out SFtfMatch match) || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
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
            foreach (FtfTruckSpace t in lot.Trucks)
            {
                Entity truck = FtfTrucks.Find(EntityManager, t.Index);
                if (_has.Contains(t.Index) || truck == Entity.Null || FtfTrucks.IsEliminated(EntityManager, truck))
                {
                    continue;
                }
                occupied ??= TruckTiles.Occupancy(EntityManager);
                LayoutPosition? tile = TruckTiles.IsOccupied(occupied, t.RerollTile) ? TruckTiles.FreeTile(TileManager, t, occupied) : t.RerollTile;
                if (tile == null)
                {
                    continue;
                }
                Vector3 pos = FtfTruckSpace.World(tile.Value);
                Entity e = EntityManager.CreateEntity();
                EntityManager.AddComponentData(e, new CCreateAppliance { ID = AssetReference.ShopRerollTrigger });
                EntityManager.AddComponentData(e, new CPosition(pos));
                TileManager.SetOccupant(pos, e);
                TruckTiles.Occupy(occupied, tile.Value, 1);
                Debug.Log($"[FTF] Shop reroll trigger for truck {t.Index} at ({tile.Value.x},{tile.Value.y})");
            }
        }

        // Removes the triggers and letters of eliminated trucks, or of every truck once the match has ended.
        private void Retire(FtfLot lot, bool all)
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
                    int t = FtfOwnership.TruckOf(EntityManager, lot, e);
                    Entity truck = FtfTrucks.Find(EntityManager, t);
                    if (all || (truck != Entity.Null && FtfTrucks.IsEliminated(EntityManager, truck)))
                    {
                        ShopLetters.Destroy(EntityManager, TileManager, e);
                        removed++;
                    }
                }
            }
            if (removed > 0)
            {
                Debug.Log($"[FTF] Shop removed ({removed} reroll triggers and letters): {(all ? "the match is over" : "their truck is out")}");
            }
        }
    }

    // A truck rerolls its own shop with its own money and its own climbing cost (roadmap "Money and blueprints"),
    // replacing RM RerollShopAfterDuration (skipped in a match), which charged the shared SMoney, raised one run-wide
    // SRerollCost and asked RM HandleShopReroll to replace every letter of every truck. When a reroll trigger's hold
    // completes (CTakesDuration active, no time left: KM UpdateTakesDuration makes that last one frame) and its truck can
    // pay (ShopAffordability already stops the hold otherwise, and while the truck has no opened blueprint), each of the
    // truck's unbought blueprints standing in its area is replaced in place by an opened one, as HandleShopReroll does:
    // destroyed, and a CNewShop at its position (FixedLocation, StartOpen) for vanilla HandleNewShop. Only if at least one
    // is replaced, the truck pays its CFtfRerollCost and the cost goes up by DifficultyHelpers.IncreasedRerollCost (+10,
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
            if (_triggers.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            using NativeArray<Entity> triggers = _triggers.ToEntityArray(Allocator.Temp);
            foreach (Entity trigger in triggers)
            {
                CTakesDuration d = EntityManager.GetComponentData<CTakesDuration>(trigger);
                if (!d.Active || d.Remaining > 0f)
                {
                    continue;
                }
                int truck = FtfOwnership.TruckOf(EntityManager, lot, trigger);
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
                    Debug.Log($"[FTF] Truck {truck}'s reroll has no letter to replace; nothing charged");
                    continue;
                }
                TruckMoney.Set(EntityManager, truck, money - cost);
                TruckMoney.SetRerollCost(EntityManager, truck, DifficultyHelpers.IncreasedRerollCost(cost));
                foreach (Entity letter in _replace)
                {
                    Vector3 pos = EntityManager.GetComponentData<CPosition>(letter).Position;
                    ShopLetters.Destroy(EntityManager, TileManager, letter);
                    Entity request = EntityManager.CreateEntity(typeof(CNewShop));
                    EntityManager.SetComponentData(request, new CNewShop
                    {
                        Tags = ShoppingTagsExtensions.DefaultShoppingTag,
                        FixedLocation = true,
                        Location = pos,
                        StartOpen = true,
                    });
                }
                Debug.Log($"[FTF] Truck {truck} rerolled its shop for {cost} ({_replace.Count} letters replaced); next reroll {TruckMoney.RerollCost(EntityManager, truck)};"
                    + $" money {money - cost}");
            }
        }

        // The truck's letters a reroll replaces: in its area, not carried, and not being bought this frame.
        private void Replaceable(FtfLot lot, int truck)
        {
            _replace.Clear();
            using NativeArray<Entity> letters = _letters.ToEntityArray(Allocator.Temp);
            foreach (Entity letter in letters)
            {
                if (FtfOwnership.TruckOf(EntityManager, lot, letter) != truck)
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
    // are emptied), on the first frame of each day. Vanilla only clears the ones on the sidewalk, by its sidewalk rule.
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
            if (_letters.IsEmpty || !FTFFeatures.IsMatch(EntityManager))
            {
                return;
            }
            FtfLot lot = FtfLot.Host(EntityManager);
            var counts = new Dictionary<int, int>();
            var names = new List<string>();
            using NativeArray<Entity> letters = _letters.ToEntityArray(Allocator.Temp);
            foreach (Entity letter in letters)
            {
                int truck = FtfOwnership.TruckOf(EntityManager, lot, letter);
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
            Debug.Log($"[FTF] Unbought blueprint letters cleared at the start of day {GetOrDefault<SDay>().Day} ({string.Join(", ", parts)}: {string.Join(", ", names)})");
        }
    }

    // No vanilla parcel and no forbidden letter in a match. Each truck's kit is placed unpacked (TruckKits) and nothing
    // else is granted, but vanilla still makes parcels on night 0 (RM HandleNewDish's appliances and HandleNewIngredients'
    // ingredient parcels for every truck's dish against the whole run, so one truck's appliances would stop another's;
    // CreateStartingItems' bonus items, which FTF strips in HQ already, FtfMatchStart.StripHqStartingState) and RM
    // ProvideStartingEnvelopes posts a free booking-desk blueprint letter (or parcel) on a new run once the player level is
    // 1 or more. So, any time of day, every appliance or ingredient parcel without CFtfOwned, and every blueprint letter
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
                None = new ComponentType[] { typeof(CFtfOwned) },
            });
            _letters = GetEntityQuery(new EntityQueryDesc
            {
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
            });
        }

        protected override void OnUpdate()
        {
            if ((_parcels.IsEmpty && _letters.IsEmpty) || !FTFFeatures.IsMatch(EntityManager))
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
            Debug.Log($"[FTF] Vanilla parcels and letters dropped ({_names.Count}): {string.Join(", ", _names)}; each truck has its own kit and shop");
        }
    }
}
