using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using RollingRivals.Hatch;
using RollingRivals.Identity;
using RollingRivals.Lot;
using RollingRivals.Match;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Cards
{
    // 5 Finger Discount (medium card, tag "thief"): a thief group. Not an RR customer (no CRrCustomer), so no line, window
    // seat, order, patience, payment, reputation or persuasion ever touches it; vanilla's customer systems leave it alone
    // too (no CGroupArrive, no table). Truck: the truck whose window it was sent to. Hue: its tint (a colour no truck
    // wears). Phase 0: walking to the window; 1: leaving. Since: game time the phase started. Stole: the item ID it took
    // (0: none).
    public struct CRrThief : IComponentData, IModComponent
    {
        public int Truck;
        public int Hue;
        public int Phase;
        public float Since;
        public int Stole;
    }

    // Host counters for the test hooks (ThiefTestHooks.Report); reset by ThiefTestHooks.Reset.
    public static class ThiefStats
    {
        public static int Rolls;
        public static int Spawned;
        public static int Stole;
        public static int EmptyHanded;
        public static int GaveUp;
        // Frames in which a thief carried a component of a real customer (line, window, order, served, persuaded).
        public static int Violations;
        public static string LastViolation = "";
        public static string LastSteal = "";

        public static void Reset()
        {
            Rolls = 0;
            Spawned = 0;
            Stole = 0;
            EmptyHanded = 0;
            GaveUp = 0;
            Violations = 0;
            LastViolation = "";
            LastSteal = "";
        }
    }

    public static class Thieves
    {
        // The hue furthest (round the 20-colour wheel) from every truck's hue, so the thief never wears a truck colour.
        public static int UnusedHue(EntityManager em)
        {
            var taken = new List<int>();
            for (int i = 0; i < RrLot.MaxTrucks; i++)
            {
                Entity truck = RrTrucks.Find(em, i);
                if (truck != Entity.Null)
                {
                    taken.Add(RrTrucks.Hue(em, truck, i));
                }
            }
            int best = 0;
            int bestDistance = -1;
            for (int hue = 0; hue < TruckColours.Count; hue++)
            {
                int nearest = TruckColours.Count;
                foreach (int t in taken)
                {
                    int d = Mathf.Abs(hue - t);
                    nearest = Mathf.Min(nearest, Mathf.Min(d, TruckColours.Count - d));
                }
                if (nearest > bestDistance)
                {
                    best = hue;
                    bestDistance = nearest;
                }
            }
            return best;
        }

        // Where a thief stands to rob the truck's window: the window tile (where the window customer stands).
        public static Vector3 Spot(RrLot lot, int truck)
        {
            RrTruckSpace t = lot.Truck(truck);
            return t != null ? RrTruckSpace.World(t.WindowTile) : lot.CustomerSpawn;
        }

        // What holds food at the truck's window: the hatch and the other grab points of its table set (the serving shelf).
        public static List<Entity> WindowHolders(EntityManager em, int truck)
        {
            var holders = new List<Entity>();
            Entity hatch = RrWindow.Hatch(em, truck);
            if (hatch != Entity.Null && em.HasComponent<CItemHolder>(hatch))
            {
                holders.Add(hatch);
            }
            Entity set = RrWindow.HatchSet(em, truck);
            if (set != Entity.Null && em.HasComponent<CTableSetGrabPoints>(set))
            {
                foreach (CTableSetGrabPoints p in em.GetBuffer<CTableSetGrabPoints>(set))
                {
                    if (p.Entity != Entity.Null && em.Exists(p.Entity) && em.HasComponent<CItemHolder>(p.Entity) && !holders.Contains(p.Entity))
                    {
                        holders.Add(p.Entity);
                    }
                }
            }
            return holders;
        }

        // Sends a thief group to the truck's window from the lot's customer spawn. Entity.Null if it can't.
        public static Entity Spawn(EntityManager em, int truck, float now)
        {
            RrLot lot = RrLot.Host(em);
            if (lot == null || lot.Truck(truck) == null || RrWindow.Hatch(em, truck) == Entity.Null)
            {
                return Entity.Null;
            }
            CreateCustomerGroup creator = em.World.GetExistingSystem<CreateCustomerGroup>();
            CustomerType type = null;
            foreach (CustomerType t in GameData.Main.Get<CustomerType>())
            {
                if (t.IsGenericGroup)
                {
                    type = t;
                    break;
                }
            }
            if (creator == null || type == null)
            {
                Debug.LogWarning("[RR] Can't spawn a thief: no customer spawner or generic customer type");
                return Entity.Null;
            }
            Entity group = creator.NewGroup(type, 1, false);
            em.RemoveComponent<CGroupArrive>(group);
            Vector3 spot = Spot(lot, truck);
            Vector3 hatch = RrTruckSpace.World(lot.Truck(truck).HatchInside);
            DynamicBuffer<CGroupMember> members = em.GetBuffer<CGroupMember>(group);
            var list = new List<Entity>();
            for (int i = 0; i < members.Length; i++)
            {
                list.Add(members[i].Customer);
            }
            foreach (Entity m in list)
            {
                CPosition pos = em.GetComponentData<CPosition>(m);
                em.SetComponentData(m, new CPosition(lot.CustomerSpawn, pos.Rotation));
                em.AddComponentData(m, new CMoveToLocation { Location = spot, DesiredFacing = hatch, StoppingDistance = 0.3f });
            }
            int hue = UnusedHue(em);
            em.AddComponentData(group, new CRrThief { Truck = truck, Hue = hue, Phase = 0, Since = now });
            ThiefStats.Spawned++;
            Debug.Log($"[RR] Thief {group} spawned for truck {truck}'s window (hue {hue} {TruckColours.Name(hue)}, speed x{RrConfig.ThiefSpeed:0.##})");
            return group;
        }

        // Takes the first item at the truck's window (the hatch first, then the shelf): the holder emptied, the item
        // destroyed. The item ID, or 0 if the window was empty.
        public static int Steal(EntityManager em, int truck)
        {
            foreach (Entity holder in WindowHolders(em, truck))
            {
                Entity item = em.GetComponentData<CItemHolder>(holder).HeldItem;
                if (item == Entity.Null || !em.Exists(item) || !em.HasComponent<CItem>(item))
                {
                    continue;
                }
                int id = em.GetComponentData<CItem>(item).ID;
                // An I'll Eat Anything offer of this dish is void now (it must not count as eaten).
                if (em.HasComponent<CRrAnyDish>(item))
                {
                    Entity offered = em.GetComponentData<CRrAnyDish>(item).Group;
                    if (em.Exists(offered) && em.HasComponent<CRrAnyDishOffer>(offered))
                    {
                        em.RemoveComponent<CRrAnyDishOffer>(offered);
                    }
                }
                em.SetComponentData(holder, default(CItemHolder));
                em.DestroyEntity(item);
                return id == 0 ? -1 : id;
            }
            return 0;
        }

        // Sends a thief away (vanilla leaving, as RrWindow.SendAway does for customers, without RR's customer bookkeeping).
        public static void Leave(EntityManager em, Entity group, CRrThief thief, float now)
        {
            thief.Phase = 1;
            thief.Since = now;
            em.SetComponentData(group, thief);
            RrWindow.PrepareToLeave(em, group);
            em.AddComponent<CRrLeaving>(group);
            em.AddComponent<CGroupStartLeaving>(group);
            em.AddComponent<CGroupStateChanged>(group);
        }
    }

    // Host: during service with 5 Finger Discount in play, rolls RrConfig.ThiefChance every RrConfig.ThiefRollSeconds and
    // sends a thief to a random running truck's window; walks each thief there, takes the food it finds and sends it off.
    public class ThiefSystem : RestaurantSystem, IModSystem
    {
        private const float ArriveDistance = 1.0f;

        // The game time of the last update, for the test hooks.
        public static float Now;

        private EntityQuery _thieves;
        private float _sinceRoll;
        private readonly System.Random _rng = new System.Random();

        protected override void Initialise()
        {
            base.Initialise();
            _thieves = GetEntityQuery(typeof(CRrThief), typeof(CGroupMember));
        }

        protected override void OnUpdate()
        {
            if (!RRFeatures.IsMatch(EntityManager) || !Require(out SRrMatch match))
            {
                _sinceRoll = 0f;
                return;
            }
            float now = Time.TotalTime;
            Now = now;
            bool open = !match.Ended && Has<SIsDayTime>() && !Has<SGameOver>() && GetOrDefault<STime>().TimeOfDayUnbounded < 1f;
            if (open && RrCardEffects.Thieves)
            {
                _sinceRoll += Time.DeltaTime;
                if (_sinceRoll >= RrConfig.ThiefRollSeconds)
                {
                    _sinceRoll = 0f;
                    ThiefStats.Rolls++;
                    Debug.Log($"[RR] Thief roll {ThiefStats.Rolls}: chance {RrConfig.ThiefChance:0.##}");
                    if (_rng.NextDouble() < RrConfig.ThiefChance)
                    {
                        int truck = RandomRunningTruck(match);
                        if (truck >= 0)
                        {
                            Thieves.Spawn(EntityManager, truck, now);
                        }
                    }
                }
            }
            else
            {
                _sinceRoll = 0f;
            }
            if (_thieves.IsEmpty)
            {
                return;
            }
            using NativeArray<Entity> groups = _thieves.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                Check(group);
                CRrThief thief = EntityManager.GetComponentData<CRrThief>(group);
                Entity member = EntityManager.GetBuffer<CGroupMember>(group).Length > 0 ? EntityManager.GetBuffer<CGroupMember>(group)[0].Customer : Entity.Null;
                if (thief.Phase == 0)
                {
                    Walk(group, member, thief, now);
                }
                else if (now - thief.Since > RrConfig.LeaveTimeoutSeconds && member != Entity.Null && Has<CGroupLeaving>(group))
                {
                    // Like WindowWatchdogs for customers: a leaver stuck on the lot goes to vanilla's leave point.
                    thief.Since = now;
                    EntityManager.SetComponentData(group, thief);
                    EntityManager.SetComponentData(member, new CPosition(new Vector3(-30f, 0f, GetFrontDoor(get_external_tile: true).z)));
                    Debug.LogWarning($"[RR] Thief {group} still leaving after {RrConfig.LeaveTimeoutSeconds}s; put at the leave point");
                }
            }
        }

        private void Walk(Entity group, Entity member, CRrThief thief, float now)
        {
            RrLot lot = RrLot.Host(EntityManager);
            if (member == Entity.Null || lot == null)
            {
                Thieves.Leave(EntityManager, group, thief, now);
                return;
            }
            Vector3 at = EntityManager.GetComponentData<CPosition>(member).Position;
            Vector3 d = Thieves.Spot(lot, thief.Truck) - at;
            d.y = 0f;
            if (d.magnitude <= ArriveDistance)
            {
                int stole = Thieves.Steal(EntityManager, thief.Truck);
                thief.Stole = stole;
                if (stole != 0)
                {
                    ThiefStats.Stole++;
                    string name = GameData.Main.TryGet(stole, out Item item) ? item.name : stole.ToString();
                    ThiefStats.LastSteal = $"truck {thief.Truck}: {name}";
                    Debug.Log($"[RR] Thief {group} stole {name} from truck {thief.Truck}'s window and runs off without paying");
                }
                else
                {
                    ThiefStats.EmptyHanded++;
                    Debug.Log($"[RR] Thief {group} found nothing at truck {thief.Truck}'s window and leaves");
                }
                Thieves.Leave(EntityManager, group, thief, now);
                return;
            }
            if (now - thief.Since > RrConfig.ThiefArriveTimeoutSeconds)
            {
                ThiefStats.GaveUp++;
                Debug.Log($"[RR] Thief {group} didn't reach truck {thief.Truck}'s window in {RrConfig.ThiefArriveTimeoutSeconds}s and leaves");
                Thieves.Leave(EntityManager, group, thief, now);
            }
        }

        // A thief must never look like a customer to RR or vanilla's ordering.
        private void Check(Entity group)
        {
            string bad = Has<CRrCustomer>(group) ? "CRrCustomer"
                : Has<CRrInLine>(group) ? "CRrInLine"
                : Has<CRrAtWindow>(group) ? "CRrAtWindow"
                : Has<CAssignedTable>(group) ? "CAssignedTable"
                : Has<CRrServed>(group) ? "CRrServed"
                : Has<Lines.CRrPersuaded>(group) ? "CRrPersuaded"
                : EntityManager.HasComponent<CWaitingForItem>(group) && EntityManager.GetBuffer<CWaitingForItem>(group).Length > 0 ? "CWaitingForItem"
                : null;
            if (bad != null)
            {
                ThiefStats.Violations++;
                ThiefStats.LastViolation = $"{group}: {bad}";
            }
        }

        private int RandomRunningTruck(SRrMatch match)
        {
            var running = new List<int>();
            for (int i = 0; i < match.TruckCount; i++)
            {
                if (RrTrucks.IsRunning(EntityManager, i) && RrWindow.Hatch(EntityManager, i) != Entity.Null)
                {
                    running.Add(i);
                }
            }
            return running.Count == 0 ? -1 : running[_rng.Next(running.Count)];
        }
    }

    // Host: a thief walks RrConfig.ThiefSpeed (x1.3) as fast as a customer. Vanilla DetermineCustomerSpeed writes every
    // customer's CCustomer.Speed (1, or slowed near a slowing player) each frame; right after it the thief's is set to the
    // factor (set, not multiplied, so a frame vanilla skips can't compound it; a thief ignores slowing players).
    // CustomerView sends Speed to the view, whose NavMeshAgent speed is its base speed x Speed.
    [UpdateAfter(typeof(DetermineCustomerSpeed))]
    public class ThiefSpeed : GameSystemBase, IModSystem
    {
        private EntityQuery _thieves;

        protected override void Initialise()
        {
            base.Initialise();
            _thieves = GetEntityQuery(typeof(CRrThief), typeof(CGroupMember));
        }

        protected override void OnUpdate()
        {
            if (_thieves.IsEmpty)
            {
                return;
            }
            float factor = RrConfig.ThiefSpeed;
            using NativeArray<Entity> groups = _thieves.ToEntityArray(Allocator.Temp);
            foreach (Entity group in groups)
            {
                DynamicBuffer<CGroupMember> members = EntityManager.GetBuffer<CGroupMember>(group);
                for (int i = 0; i < members.Length; i++)
                {
                    Entity m = members[i].Customer;
                    if (Require(m, out CCustomer c))
                    {
                        c.Speed = factor;
                        EntityManager.SetComponentData(m, c);
                    }
                }
            }
        }
    }
}
