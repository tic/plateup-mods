using System.Collections.Generic;
using RollingRivals.Hatch;
using RollingRivals.Lot;
using RollingRivals.Match;
using Kitchen;
using Kitchen.Layouts;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Lines
{
    // Per-truck lines (roadmap "Customers, lines and patience"). Host only, main thread (EntityManager).
    //
    // A truck's line is every RR customer group with CRrInLine whose CRrCustomer.Truck is that truck, ordered by
    // CRrInLine.Seq (lowest at the front). The window customer (RrWindow.Customer) is not in it. ManageLines walks the
    // line to its places and seats the front at the window when it frees; TickLineBars runs the line bar. The vanilla
    // shared queue is never used: RR groups never get CGroupArrive or CQueuePosition, so GroupHandleArrive, ManageQueue,
    // UpdateQueuePatience and CustomersInQueue never see them.
    public static class RrLines
    {
        // A line customer counts as arrived (and makes the line bar run) within this distance of its place.
        public const float ArriveDistance = 1f;

        // A line runs from LineStart in LineStep, then snakes back in the next column, so moving up a place is always one
        // step to a neighbouring tile: its columns are the truck's LineColumnOffsets in LineSide (RrLot.Derive). LotDesign
        // keeps every line's tiles apart from the others', with a lane between them.

        private static readonly HashSet<int> MenuDishes = new HashSet<int>();
        private static readonly float[] Weights = new float[RrLot.MaxTrucks];

        // RR's own random source for truck choice and transfers. Not UnityEngine.Random: vanilla systems reseed and
        // restore its shared state (Seed, FixedSeedContext, AssignMenuRequests' GroupOrdersSame), and in game the first
        // arrivals of a day went to one truck seven times in a row while the other's line was empty.
        private static readonly System.Random Rng = new System.Random();

        // The weights and roll of the last ChooseTruck, for the arrival log.
        public static string LastChoice { get; private set; } = "";

        public static float Roll() => (float)Rng.NextDouble();
        private static World _world;
        private static EntityQuery _inLine;
        private static EntityQuery _mainMenu;
        private static int _menuVersion = -1;

        // ---- Geometry (same on every machine; only the host uses it) ----

        // Places per column: up to LotDimensions.LineDepth court tiles from LineStart outward in LineStep, stopping before the
        // lot's front row, the walkway with the front door, which stays free for customers coming and going. At least 1.
        public static int ColumnLength(RrLot lot, RrTruckSpace truck)
        {
            int n = 0;
            LayoutPosition p = truck.LineStart;
            while (n < LotDimensions.LineDepth && lot.CustomerArea.Contains(p) && p.y > lot.Bounds.MinY)
            {
                n++;
                p = Step(truck.LineStart, truck.LineStep, n);
            }
            return Mathf.Max(1, n);
        }

        // How many places a line has on the ground. Customers beyond that share the last place (they crowd there).
        public static int Capacity(RrLot lot, RrTruckSpace truck) => ColumnLength(lot, truck) * ColumnCount(truck);

        // World position of place k (0 = the front of the line, the first tile in front of the window).
        public static Vector3 Slot(RrLot lot, RrTruckSpace truck, int place)
        {
            int perColumn = ColumnLength(lot, truck);
            int k = Mathf.Clamp(place, 0, (perColumn * ColumnCount(truck)) - 1);
            int column = k / perColumn;
            int row = k % perColumn;
            if (column % 2 == 1)
            {
                row = perColumn - 1 - row;
            }
            int offset = truck.LineColumnOffsets[column];
            LayoutPosition p = Step(truck.LineStart, truck.LineStep, row);
            return RrTruckSpace.World(Step(p, truck.LineSide, offset));
        }

        private static int ColumnCount(RrTruckSpace truck) => Mathf.Max(1, truck.LineColumnOffsets.Length);

        private static LayoutPosition Step(LayoutPosition from, LayoutPosition step, int n) =>
            new LayoutPosition(from.x + (step.x * n), from.y + (step.y * n));

        // ---- Reads ----

        // The truck's line state, added with defaults if the truck entity doesn't have it yet.
        public static CRrLine LineOf(EntityManager em, Entity truck)
        {
            if (!em.HasComponent<CRrLine>(truck))
            {
                em.AddComponentData(truck, new CRrLine { BarRemaining = 1f, CountedDay = -1 });
            }
            return em.GetComponentData<CRrLine>(truck);
        }

        // Line length as the HUD shows it: customers waiting in line plus the one at the window. Cheap (two component
        // reads and the cached window lookup); the in-line count is as of ManageLines' last update.
        public static int Length(EntityManager em, int truck)
        {
            Entity e = RrTrucks.Find(em, truck);
            int inLine = e != Entity.Null && em.HasComponent<CRrLine>(e) ? em.GetComponentData<CRrLine>(e).Length : 0;
            return inLine + (RrWindow.Customer(em, truck) != Entity.Null ? 1 : 0);
        }

        // v0.2 (playtest 1: "the counter ... should only show the customers actually in line, not those walking to the
        // line"): what the HUD shows. Customers standing at their place in the line (CRrLine.Standing, as of ManageLines'
        // last update) plus the window customer once it stands at the window (within a tile of the window tile).
        public static int Standing(EntityManager em, int truck)
        {
            Entity e = RrTrucks.Find(em, truck);
            int standing = e != Entity.Null && em.HasComponent<CRrLine>(e) ? em.GetComponentData<CRrLine>(e).Standing : 0;
            Entity window = RrWindow.Customer(em, truck);
            RrTruckSpace space = RrLot.Host(em)?.Truck(truck);
            if (window != Entity.Null && space != null && em.HasComponent<CGroupMember>(window))
            {
                DynamicBuffer<CGroupMember> members = em.GetBuffer<CGroupMember>(window);
                if (members.Length > 0 && em.HasComponent<CPosition>(members[0].Customer))
                {
                    Vector3 d = em.GetComponentData<CPosition>(members[0].Customer).Position - RrTruckSpace.World(space.WindowTile);
                    d.y = 0f;
                    if (d.sqrMagnitude <= 1f)
                    {
                        standing++;
                    }
                }
            }
            return standing;
        }

        // Current line lengths (line + window) of every truck index, counted now, for choosing a truck.
        public static int[] Lengths(EntityManager em)
        {
            Queries(em);
            var lengths = new int[RrLot.MaxTrucks];
            using (NativeArray<CRrCustomer> customers = _inLine.ToComponentDataArray<CRrCustomer>(Allocator.Temp))
            {
                foreach (CRrCustomer c in customers)
                {
                    if (c.Truck >= 0 && c.Truck < lengths.Length)
                    {
                        lengths[c.Truck]++;
                    }
                }
            }
            for (int i = 0; i < lengths.Length; i++)
            {
                if (RrWindow.Customer(em, i) != Entity.Null)
                {
                    lengths[i]++;
                }
            }
            return lengths;
        }

        // How strongly the truck attracts customers before line length is taken into account (roadmap "Uneven teams"):
        // its crew size / the largest crew among running trucks, so a solo truck against duos gets about half. Decor
        // (after v1) multiplies into this. 0 for a truck that is not running.
        public static float CustomerWeight(EntityManager em, int truck) => CustomerWeight(em, truck, RrHandicap.LargestCrew(em));

        private static float CustomerWeight(EntityManager em, int truck, int largestCrew)
        {
            Entity e = RrTrucks.Find(em, truck);
            if (e == Entity.Null || !RrTrucks.IsRunning(em, e) || largestCrew <= 0)
            {
                return 0f;
            }
            float handicap = (float)em.GetComponentData<CRrCrewSize>(e).Count / largestCrew;
            const float decor = 1f;
            return handicap * decor;
        }

        // The truck's customers can order something: its dish has a main menu item in the run (CMenuItem +
        // CMenuItemMain, not CDisabledMenuItem, with SourceDish = the truck's dish; HandleNewDish creates them when the
        // dish is unlocked). A truck without a dish (0) takes any main item. dishes: MainMenuDishes().
        public static bool HasMenu(EntityManager em, int truck, HashSet<int> dishes)
        {
            Entity e = RrTrucks.Find(em, truck);
            int dish = e != Entity.Null ? em.GetComponentData<CRrTruck>(e).Dish : 0;
            return dish == 0 ? dishes.Count > 0 : dishes.Contains(dish);
        }

        // The SourceDish of every main menu item in the run. Cached; rebuilt only when the set of menu-item entities
        // changes (the query's order version: an item created, destroyed or disabled). Don't modify the result.
        public static HashSet<int> MainMenuDishes(EntityManager em)
        {
            Queries(em);
            int version = _mainMenu.GetCombinedComponentOrderVersion();
            if (version == _menuVersion)
            {
                return MenuDishes;
            }
            _menuVersion = version;
            MenuDishes.Clear();
            using NativeArray<CMenuItem> items = _mainMenu.ToComponentDataArray<CMenuItem>(Allocator.Temp);
            foreach (CMenuItem item in items)
            {
                MenuDishes.Add(item.SourceDish);
            }
            return MenuDishes;
        }

        // Picks a truck for an arriving or transferring customer: weighted random over running trucks whose dish is on
        // the menu, other than exclude, with weight CustomerWeight / (1 + line length) ^ LineLengthWeightExponent, so
        // shorter lines attract more. lengths: from Lengths(), updated by the caller as it sends customers. -1 if no
        // truck qualifies.
        public static int ChooseTruck(EntityManager em, int exclude, int[] lengths)
        {
            HashSet<int> dishes = MainMenuDishes(em);
            int largestCrew = RrHandicap.LargestCrew(em);
            float exponent = RrConfig.LineLengthWeightExponent;
            float[] weights = Weights;
            System.Array.Clear(weights, 0, weights.Length);
            float total = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                if (i == exclude || !HasMenu(em, i, dishes))
                {
                    continue;
                }
                weights[i] = CustomerWeight(em, i, largestCrew) / Mathf.Pow(1f + lengths[i], exponent);
                total += weights[i];
            }
            if (total <= 0f)
            {
                return -1;
            }
            float roll = Roll() * total;
            LastChoice = $"weights {string.Join("/", System.Array.ConvertAll(weights, w => w.ToString("0.00")))}, roll {roll:0.00} of {total:0.00}";
            int last = -1;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0f)
                {
                    continue;
                }
                last = i;
                roll -= weights[i];
                if (roll < 0f)
                {
                    return i;
                }
            }
            return last;
        }

        // ---- Actions ----

        // Puts a customer group at the back of the truck's line: CRrInLine with the truck's next place number, and
        // vanilla CGroupQueue, which GroupDeriveStatuses turns into CGroupPhaseQueue so MembersUpdateState plays the
        // standing queue pose (CustomerView ShouldQueue). CGroupQueue feeds no vanilla queue logic on its own:
        // CustomersInQueue needs CQueuePosition and CustomersAtWaitingTables needs CGroupGoingToTable or
        // CGroupAtWaitingTable. ManageLines gives it its place on its next update. lineRemaining: the line patience it
        // starts with (v0.2.1: full for a new or transferred customer; a sudden-death deal-out keeps what it had).
        public static void Join(EntityManager em, Entity group, int truck, float now, float lineRemaining = 1f)
        {
            Entity truckEntity = RrTrucks.Find(em, truck);
            int seq = 0;
            if (truckEntity != Entity.Null)
            {
                CRrLine line = LineOf(em, truckEntity);
                seq = line.NextSeq++;
                em.SetComponentData(truckEntity, line);
            }
            var inLine = new CRrInLine { Seq = seq, JoinedAt = now, Arrived = false, LineRemaining = Mathf.Clamp01(lineRemaining) };
            if (em.HasComponent<CRrInLine>(group))
            {
                em.SetComponentData(group, inLine);
            }
            else
            {
                em.AddComponentData(group, inLine);
            }
            em.AddComponent<CGroupQueue>(group);
            CRrCustomer customer = em.GetComponentData<CRrCustomer>(group);
            customer.Truck = truck;
            em.SetComponentData(group, customer);
        }

        // A customer of a running truck was lost: its window bar (atWindow) or its line's bar ran out. Decides where it
        // goes (roadmap "Where a lost customer goes"): a customer that never transferred tries another truck with chance
        // TransferChance and joins the back of a running truck's line chosen like an arrival (excluding this truck);
        // otherwise, or if there is no other truck, or if it had already transferred, it leaves the lot. Then raises
        // CRrCustomerLostEvent, which ApplyReputationEvents turns into -10 (-5 for a customer that had transferred in).
        //  - Window customer, leaving: it already has vanilla CGroupStartLeaving (UpdateCustomerImpatience), so it only
        //    gets CRrLeaving; vanilla GroupHandleStartLeaving frees the window and walks it off.
        //  - Window customer, transferring: unseated in place (RrWindow.Unseat), then joins the other line.
        //  - Line customer: leaves through RrWindow.SendAway, or moves to the other line.
        public static void Lose(EntityManager em, Entity group, bool atWindow, float now)
        {
            CRrCustomer customer = em.GetComponentData<CRrCustomer>(group);
            int from = customer.Truck;
            bool transferredIn = customer.Transfers > 0;
            // v0.2: in sudden death the loss eliminates the truck, and the customer is the first one dealt out to the
            // trucks still in (SuddenDeathDeal), with no transfer limit.
            bool suddenDeath = RrMatchRecord.TryGet(em, out SRrMatch match) && match.SuddenDeath && !match.Ended;
            int to = suddenDeath ? NextRunning(em, from, from)
                : ReputationRules.TriesTransfer(customer.Transfers, Roll()) ? ChooseTruck(em, from, Lengths(em)) : -1;
            if (suddenDeath)
            {
                DealNext[from] = to;
            }
            if (to >= 0)
            {
                if (atWindow)
                {
                    RrWindow.Unseat(em, group);
                }
                customer.Transfers++;
                em.SetComponentData(group, customer);
                Join(em, group, to, now);
            }
            else if (atWindow)
            {
                em.AddComponent<CRrLeaving>(group);
            }
            else
            {
                RrWindow.SendAway(em, group, $"lost from truck {from}'s line");
            }
            Entity e = em.CreateEntity();
            bool variant = em.HasComponent<Recipes.CRrVariantOrder>(group);
            em.AddComponentData(e, new CRrCustomerLostEvent { Truck = from, TransferredIn = transferredIn, MovedTo = to, Variant = variant });
            Debug.Log($"[RR] Customer lost at truck {from} ({(atWindow ? "window" : "line")} patience ran out,"
                + $" {(transferredIn ? "had transferred in" : "first loss")}) -> {(to >= 0 ? $"joins truck {to}'s line" : "leaves the lot")}; customer {group}");
        }

        // v0.2 sudden death (user decision 2026-11-30): when a truck is eliminated its customers don't leave the lot. The
        // customer whose loss eliminated it goes to the first truck still running after it (Lose), then ManageLines deals
        // the rest, window customer first and then the line front to back, round robin over the running trucks, starting
        // after the one the lost customer went to, so they are spread evenly. Each joins the back of its new line (fresh
        // window patience when seated) and keeps its tint. If one of those trucks is eliminated later the same happens again:
        // there is no transfer limit in sudden death. Outside sudden death nothing changes: lost customers transfer at
        // TransferChance and an eliminated truck's line leaves.
        public static readonly int[] DealNext = { -1, -1, -1, -1 };

        // The first running truck after `after` (cyclic by index), skipping `exclude`; -1 if none.
        public static int NextRunning(EntityManager em, int after, int exclude)
        {
            for (int k = 1; k <= Lot.RrLot.MaxTrucks; k++)
            {
                int t = ((after < 0 ? -1 : after) + k + Lot.RrLot.MaxTrucks) % Lot.RrLot.MaxTrucks;
                if (t != exclude && RrTrucks.IsRunning(em, t))
                {
                    return t;
                }
            }
            return -1;
        }

        // Moves one customer of an eliminated truck to another truck's line (sudden death). True if it was moved.
        public static bool MoveTo(EntityManager em, Entity group, int to, bool atWindow, float now)
        {
            if (to < 0)
            {
                return false;
            }
            if (atWindow)
            {
                RrWindow.Unseat(em, group);
            }
            float keep = !atWindow && em.HasComponent<CRrInLine>(group) ? em.GetComponentData<CRrInLine>(group).LineRemaining : 1f;
            CRrCustomer customer = em.GetComponentData<CRrCustomer>(group);
            customer.Transfers++;
            em.SetComponentData(group, customer);
            Join(em, group, to, now, keep > 0f ? keep : 1f);
            return true;
        }

        private static void Queries(EntityManager em)
        {
            if (_world == em.World)
            {
                return;
            }
            _world = em.World;
            _menuVersion = -1;
            _inLine = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CRrCustomer>(), ComponentType.ReadOnly<CRrInLine>() },
                None = new[] { ComponentType.ReadOnly<CGroupStartLeaving>(), ComponentType.ReadOnly<CGroupLeaving>(), ComponentType.ReadOnly<CRrLeaving>() },
            });
            _mainMenu = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<CMenuItem>(), ComponentType.ReadOnly<CMenuItemMain>() },
                None = new[] { ComponentType.ReadOnly<CDisabledMenuItem>() },
            });
        }
    }
}
