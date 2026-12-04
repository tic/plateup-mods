using System.Collections.Generic;
using RollingRivals.Match;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lines
{
    // On an RR customer group: a player talked it into switching trucks once. It can never be persuaded again.
    public struct CRrPersuaded : IComponentData, IModComponent
    {
        public int From;
        public int To;
    }

    // v0.2.1 Persuasion. A player holding a finished main course in a to-go container (a CMenuItem + CMenuItemMain item
    // of the run that was served on servingware before RR cleared its DirtiesTo, ApplyToGoServingware.WasDirtying) who
    // stands within PersuasionRange tiles of a customer waiting in a line may send it to the truck that dish is for: the
    // running trucks whose CRrTruck.Dish is a SourceDish of that menu item (TargetTruck: the persuader's own truck if it
    // is one of them, else a random one). So player A can send truck B's customers to truck C by holding C's dish. Once
    // per second each customer in range of such a player rolls on its own, with a chance from its line patience L
    // (CRrInLine.LineRemaining): linear from PersuasionChanceFull at L = 1 to PersuasionChanceEmpty at L = 0
    // (DevPersuasionChance replaces it in tests). A persuaded customer joins the back of the target truck's line with
    // full line patience and CRrPersuaded; the meal is not used up. Never: the window customer (not CRrInLine), a
    // customer already persuaded, a customer whose own truck serves the held dish, a dish no running truck serves, a
    // spectator or a player whose own truck is not running (the persuader must be an active player of the match). Host
    // only (player positions and held items are host state), so it works the same for remote players. During service.
    [UpdateInGroup(typeof(CustomerCreationGroup))]
    [UpdateBefore(typeof(ManageLines))]
    public class PersuadeCustomers : RestaurantSystem, IModSystem
    {
        // For tests and logs.
        public static int Count { get; private set; }
        public static int Rolls { get; private set; }
        public static Entity LastCustomer { get; private set; } = Entity.Null;
        public static int LastFrom { get; private set; } = -1;
        public static int LastTo { get; private set; } = -1;
        public static float LastChance { get; private set; } = -1f;
        // Persuader-to-customer distance (tiles) of the last persuasion, and the largest of any (never above the range).
        public static float LastDistance { get; private set; } = -1f;
        public static float MaxDistance { get; private set; } = -1f;
        // Players that held a qualifying main near a rival customer at the last roll.
        public static int LastPersuaders { get; private set; }
        // Seconds rolled so far and players holding a to-go main at the last one (tests).
        public static int Ticks { get; private set; }
        public static int Candidates { get; private set; }

        // Main item -> the dishes it belongs to (CMenuItem.SourceDish).
        private readonly Dictionary<int, HashSet<int>> _mains = new Dictionary<int, HashSet<int>>();
        // Each persuader: position, own truck and the running trucks serving the held dish.
        private readonly List<(Vector3 Pos, int Truck, List<int> Targets)> _players = new List<(Vector3, int, List<int>)>();
        private EntityQuery _playerQuery;
        private EntityQuery _lineQuery;
        private EntityQuery _menuQuery;
        private float _clock;

        protected override void Initialise()
        {
            base.Initialise();
            _playerQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPlayer), typeof(CPosition), typeof(CItemHolder), typeof(CRrCrew) },
                None = new ComponentType[] { typeof(CRrSpectator) },
            });
            _lineQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CRrCustomer), typeof(CRrInLine), typeof(CGroupMember) },
                None = new ComponentType[] { typeof(CGroupStartLeaving), typeof(CGroupLeaving), typeof(CRrLeaving), typeof(CRrPersuaded) },
            });
            _menuQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CMenuItem), typeof(CMenuItemMain) },
                None = new ComponentType[] { typeof(CDisabledMenuItem) },
            });
        }

        // The chance per second for a customer with line patience lineRemaining (0..1).
        public static float Chance(float lineRemaining)
        {
            float dev = RrConfig.DevPersuasionChance;
            if (dev >= 0f)
            {
                return dev;
            }
            return Mathf.Lerp(RrConfig.PersuasionChanceEmpty, RrConfig.PersuasionChanceFull, Mathf.Clamp01(lineRemaining));
        }

        protected override void OnUpdate()
        {
            if (!RrConfig.Persuasion || !RRFeatures.IsMatch(EntityManager) || !Require(out SRrMatch match) || match.Ended
                || !Has<SIsDayTime>() || Has<SGameOver>())
            {
                _clock = 0f;
                return;
            }
            _clock += Time.DeltaTime;
            if (_clock < 1f)
            {
                return;
            }
            _clock -= 1f;
            if (_clock > 1f)
            {
                _clock = 0f;
            }
            CollectPersuaders(match.MatchId);
            Ticks++;
            Candidates = _players.Count;
            LastPersuaders = 0;
            if (_players.Count == 0 || _lineQuery.IsEmpty)
            {
                return;
            }
            float range = RrConfig.PersuasionRange;
            float rangeSq = range * range;
            float now = Time.TotalTime;
            var counted = new bool[_players.Count];
            using NativeArray<Entity> groups = _lineQuery.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                CRrCustomer customer = EntityManager.GetComponentData<CRrCustomer>(group);
                DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
                if (members.Length == 0 || !EntityManager.HasComponent<CPosition>(members[0].Customer))
                {
                    continue;
                }
                Vector3 at = EntityManager.GetComponentData<CPosition>(members[0].Customer).Position;
                // The nearest qualifying player of another truck in range persuades (one roll per customer).
                int best = -1;
                float bestSq = float.MaxValue;
                for (int p = 0; p < _players.Count; p++)
                {
                    if (_players[p].Targets.Contains(customer.Truck))
                    {
                        continue;
                    }
                    Vector3 d = _players[p].Pos - at;
                    d.y = 0f;
                    float sq = d.sqrMagnitude;
                    if (sq <= rangeSq && sq < bestSq)
                    {
                        best = p;
                        bestSq = sq;
                    }
                }
                if (best < 0)
                {
                    continue;
                }
                if (!counted[best])
                {
                    counted[best] = true;
                    LastPersuaders++;
                }
                CRrInLine place = EntityManager.GetComponentData<CRrInLine>(group);
                float chance = Chance(place.LineRemaining);
                Rolls++;
                if (RrLines.Roll() >= chance)
                {
                    continue;
                }
                int to = TargetTruck(_players[best].Truck, _players[best].Targets);
                Persuade(EntityManager, group, customer.Truck, to, now, place.LineRemaining, chance, Mathf.Sqrt(bestSq));
            }
        }

        private static void Persuade(EntityManager em, Entity group, int from, int to, float now, float lineLeft, float chance, float distance)
        {
            LastDistance = distance;
            MaxDistance = Mathf.Max(MaxDistance, distance);
            RrLines.Join(em, group, to, now, 1f);
            em.AddComponentData(group, new CRrPersuaded { From = from, To = to });
            Count++;
            LastCustomer = group;
            LastFrom = from;
            LastTo = to;
            LastChance = chance;
            Debug.Log($"[RR] Persuaded: customer {group} leaves truck {from}'s line (line patience {lineLeft:0.00}, chance"
                + $" {chance * 100f:0.0}%/s, persuader {distance:0.00} tiles away) for the back of truck {to}'s line (the held dish's truck)");
        }

        // Where a persuaded customer goes: the persuader's own truck if it serves the dish, else a random one of them.
        public static int TargetTruck(int ownTruck, List<int> targets)
        {
            if (targets.Contains(ownTruck))
            {
                return ownTruck;
            }
            return targets[Mathf.Min(targets.Count - 1, (int)(RrLines.Roll() * targets.Count))];
        }

        // The running trucks whose dish is one of sourceDishes (a truck without a dish, dev only, takes any main).
        public static List<int> TrucksServing(EntityManager em, HashSet<int> sourceDishes)
        {
            var list = new List<int>();
            for (int i = 0; i < Lot.RrLot.MaxTrucks; i++)
            {
                Entity e = RrTrucks.Find(em, i);
                if (e == Entity.Null || !RrTrucks.IsRunning(em, e))
                {
                    continue;
                }
                int dish = em.GetComponentData<CRrTruck>(e).Dish;
                if (dish == 0 || sourceDishes.Contains(dish))
                {
                    list.Add(i);
                }
            }
            return list;
        }

        // Every non-spectating player of this match whose truck is running and who holds a to-go main some running truck
        // serves.
        private void CollectPersuaders(int matchId)
        {
            _players.Clear();
            if (_playerQuery.IsEmpty)
            {
                return;
            }
            RefreshMains();
            using NativeArray<Entity> players = _playerQuery.ToEntityArray(Allocator.Temp);
            foreach (Entity player in players)
            {
                CRrCrew crew = EntityManager.GetComponentData<CRrCrew>(player);
                if (crew.MatchId != matchId || crew.Truck < 0 || !RrTrucks.IsRunning(EntityManager, crew.Truck))
                {
                    continue;
                }
                int held = HeldToGoMain(EntityManager, player, _mains.Keys);
                if (held == 0)
                {
                    continue;
                }
                List<int> targets = TrucksServing(EntityManager, _mains[held]);
                if (targets.Count == 0)
                {
                    continue;
                }
                _players.Add((EntityManager.GetComponentData<CPosition>(player).Position, crew.Truck, targets));
            }
        }

        private void RefreshMains()
        {
            _mains.Clear();
            using NativeArray<CMenuItem> items = _menuQuery.ToComponentDataArray<CMenuItem>(Allocator.Temp);
            foreach (CMenuItem item in items)
            {
                if (!_mains.TryGetValue(item.Item, out HashSet<int> dishes))
                {
                    dishes = new HashSet<int>();
                    _mains[item.Item] = dishes;
                }
                dishes.Add(item.SourceDish);
            }
        }

        // The finished main course of the run's menu, served in a to-go container, that the player holds (its id), or 0.
        public static int HeldToGoMain(EntityManager em, Entity player, ICollection<int> mains)
        {
            if (!em.HasComponent<CItemHolder>(player))
            {
                return 0;
            }
            Entity held = em.GetComponentData<CItemHolder>(player).HeldItem;
            if (held == Entity.Null || !em.Exists(held) || !em.HasComponent<CItem>(held))
            {
                return 0;
            }
            int id = em.GetComponentData<CItem>(held).ID;
            return mains.Contains(id) && ToGo.ApplyToGoServingware.WasDirtying(id) ? id : 0;
        }

        // Test hook support: the main items of the run now.
        public static HashSet<int> MainItems(EntityManager em)
        {
            var set = new HashSet<int>();
            using EntityQuery q = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CMenuItem>(), ComponentType.ReadOnly<CMenuItemMain>() },
                None = new[] { ComponentType.ReadOnly<CDisabledMenuItem>() },
            });
            using NativeArray<CMenuItem> items = q.ToComponentDataArray<CMenuItem>(Allocator.Temp);
            foreach (CMenuItem item in items)
            {
                set.Add(item.Item);
            }
            return set;
        }
    }
}
