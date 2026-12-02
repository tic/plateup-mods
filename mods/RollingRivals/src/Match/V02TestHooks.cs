using System.Collections.Generic;
using Kitchen;
using KitchenData;
using RollingRivals.Economy;
using RollingRivals.Lines;
using RollingRivals.Lobby;
using RollingRivals.Lot;
using RollingRivals.ToGo;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RollingRivals.Match
{
    // Test hooks for the v0.2 changes (docs/ROADMAP_v0.2.md), for MechChef's `call`. Host side; each does nothing unless
    // called.
    public static class V02TestHooks
    {
        private static EntityManager Em => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;

        public sealed class TruckShop
        {
            public int index;
            public int letters;
            public int lettersOwned;
            public int lettersOwnedByOther;
            public int upgraded;
            public int distinct;
            public int forRemoved;
            public int plateOnly;
            public int onShopTiles;
            public int onRing;
            public bool cabinet;
            public bool desk;
            public bool rerollOnCorner;
            public int poolBase;
            public int poolUpgraded;
            public List<string> names = new List<string>();
        }

        public sealed class ShopReport
        {
            public string plainSinkVerdict;
            public string dishRackVerdict;
            public string autoPlaterVerdict;
            public string plateStackVerdict;
            public float upgradeChance;
            public int rerollStep;
            public int paymentMultiplier;
            public List<TruckShop> trucks = new List<TruckShop>();
        }

        // Every truck's blueprint letters (closed and opened, not carried), their owners, how many are upgraded appliances,
        // what the pool offers, and the starting cabinet, desk and reroll corner.
        public static ShopReport Shop()
        {
            EntityManager em = Em;
            RrLot lot = RrLot.Host(em);
            var r = new ShopReport
            {
                plainSinkVerdict = ShopRules.Judge(ShopRules.PlainSink, out _).ToString(),
                dishRackVerdict = ShopRules.Judge(434150763, out _).ToString(),
                autoPlaterVerdict = ShopRules.Judge(739504637, out _).ToString(),
                plateStackVerdict = ShopRules.Judge(1313469794, out _).ToString(),
                upgradeChance = RrConfig.UpgradeChance,
                rerollStep = RrConfig.RerollCostStep,
                paymentMultiplier = RrConfig.PaymentMultiplier,
            };
            if (lot == null)
            {
                return r;
            }
            using EntityQuery letters = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new ComponentType[] { typeof(CPosition) },
                Any = new ComponentType[] { typeof(CLetterBlueprint), typeof(CApplianceBlueprint) },
                None = new ComponentType[] { typeof(CHeldBy) },
            });
            using NativeArray<Entity> found = letters.ToEntityArray(Allocator.Temp);
            using EntityQuery appliances = em.CreateEntityQuery(typeof(CAppliance), typeof(CPosition));
            using NativeArray<CAppliance> apps = appliances.ToComponentDataArray<CAppliance>(Allocator.Temp);
            using NativeArray<CPosition> appPos = appliances.ToComponentDataArray<CPosition>(Allocator.Temp);
            foreach (RrTruckSpace t in lot.Trucks)
            {
                Entity truck = RrTrucks.Find(em, t.Index);
                int dish = truck != Entity.Null ? em.GetComponentData<CRrTruck>(truck).Dish : 0;
                (List<Appliance> b, List<Appliance> u) = TruckShopPicker.Pool(dish);
                var ts = new TruckShop { index = t.Index, poolBase = b.Count, poolUpgraded = u.Count };
                var distinct = new HashSet<int>();
                foreach (Entity e in found)
                {
                    Vector3 p = em.GetComponentData<CPosition>(e).Position;
                    bool owned = em.HasComponent<CRrOwned>(e);
                    int owner = owned ? em.GetComponentData<CRrOwned>(e).Truck : lot.Locate(p, out _);
                    if (owner != t.Index)
                    {
                        if (lot.Locate(p, out _) == t.Index)
                        {
                            ts.lettersOwnedByOther++;
                        }
                        continue;
                    }
                    ts.letters++;
                    if (owned)
                    {
                        ts.lettersOwned++;
                    }
                    int id = ShopLetters.Appliance(em, e);
                    distinct.Add(id);
                    if (GameData.Main.TryGet(id, out Appliance a))
                    {
                        ts.names.Add(a.name);
                        if (a.IsPurchasableAsUpgrade)
                        {
                            ts.upgraded++;
                        }
                        ShopVerdict v = ShopRules.Judge(a, out _);
                        if (v == ShopVerdict.Remove)
                        {
                            ts.forRemoved++;
                        }
                        if (a.SellOnlyIfPlatesNeeded && v != ShopVerdict.Reskin)
                        {
                            ts.plateOnly++;
                        }
                    }
                    LayoutTile(p, out int x, out int z);
                    foreach (Kitchen.Layouts.LayoutPosition s in t.ShopTiles)
                    {
                        if (s.x == x && s.y == z)
                        {
                            ts.onShopTiles++;
                        }
                    }
                    if (t.AreaAt(new Kitchen.Layouts.LayoutPosition(x, z)) == RrArea.Ring)
                    {
                        ts.onRing++;
                    }
                }
                ts.distinct = distinct.Count;
                for (int i = 0; i < apps.Length; i++)
                {
                    LayoutTile(appPos[i].Position, out int x, out int z);
                    if (apps[i].ID == StartingKits.BlueprintCabinet && x == t.CabinetTile.x && z == t.CabinetTile.y)
                    {
                        ts.cabinet = true;
                    }
                    if (apps[i].ID == StartingKits.ResearchDesk && x == t.DeskTile.x && z == t.DeskTile.y)
                    {
                        ts.desk = true;
                    }
                }
                Vector2Int reroll = t.LocalOf(t.RerollTile);
                // v0.2.1: on the ring's back corner behind the truck, never a letter slot.
                ts.rerollOnCorner = reroll.x == t.MinU - 1 && reroll.y == t.LocalOf(t.BackStand).y + 1
                    && t.AreaAt(t.RerollTile) == RrArea.Ring && System.Array.IndexOf(t.ShopTiles, t.RerollTile) < 0;
                r.trucks.Add(ts);
            }
            return r;
        }

        private static void LayoutTile(Vector3 p, out int x, out int z)
        {
            x = Mathf.RoundToInt(p.x);
            z = Mathf.RoundToInt(p.z);
        }

        public sealed class Curve
        {
            public float elapsed;
            public float intervalPerTruck;
            public float patience;
        }

        // The sudden-death curves at fixed times (seconds), for the match's final day (or `finalDay` if > 0).
        public static List<Curve> SuddenDeathCurves(int finalDay)
        {
            if (finalDay <= 0)
            {
                finalDay = RrMatchRecord.TryGet(Em, out SRrMatch m) ? m.FinalDay : RrConfig.FinalDay;
            }
            var list = new List<Curve>();
            foreach (float t in new[] { 0f, 150f, 300f, 450f, 600f, 900f })
            {
                list.Add(new Curve
                {
                    elapsed = t,
                    intervalPerTruck = ArrivalRules.SuddenDeathInterval(t, finalDay),
                    patience = ReputationRules.SuddenDeathPatienceScale(t),
                });
            }
            return list;
        }

        // Customer rates: normal day `day` with `trucks` trucks, and the final day's per-truck rate.
        public static Dictionary<string, object> Rates(int day, int trucks) => new Dictionary<string, object>
        {
            { "perSecond", ArrivalRules.PerSecond(day, trucks) },
            { "volume", RrConfig.CustomerVolume },
            { "withoutVolume", ArrivalRules.PerSecond(day, trucks) / Mathf.Max(0.0001f, RrConfig.CustomerVolume) },
        };

        public sealed class ReadyReport
        {
            public bool exists;
            public bool ready;
            public int capturedUsers;
            public string warning;
            public int neededMask;
            public int readyMask;
            public string phase;
        }

        // Vanilla's ready view during setup (RrReadyUp).
        public static ReadyReport Ready()
        {
            EntityManager em = Em;
            var r = new ReadyReport();
            using EntityQuery q = em.CreateEntityQuery(typeof(SStartDayWarnings), typeof(CPlayersReadyToStart));
            if (q.CalculateEntityCount() == 1)
            {
                Entity e = q.GetSingletonEntity();
                r.exists = true;
                r.ready = em.GetComponentData<CPlayersReadyToStart>(e).Ready;
                r.capturedUsers = em.HasComponent<CCapturedUserInput>(e) ? em.GetBuffer<CCapturedUserInput>(e).Length : -1;
                r.warning = em.GetComponentData<SStartDayWarnings>(e).Primary.Item1.ToString();
            }
            if (RrPhases.TryGet(em, out SRrPhase phase))
            {
                r.neededMask = phase.NeededMask;
                r.readyMask = phase.ReadyMask;
                r.phase = phase.Phase.ToString();
            }
            return r;
        }

        // Each truck's line: everyone in it (Length), those standing at their place (Standing), what the HUD shows.
        public static List<Dictionary<string, object>> Lines()
        {
            EntityManager em = Em;
            var list = new List<Dictionary<string, object>>();
            for (int i = 0; i < RrLot.MaxTrucks; i++)
            {
                Entity truck = RrTrucks.Find(em, i);
                if (truck == Entity.Null || !em.HasComponent<CRrLine>(truck))
                {
                    continue;
                }
                CRrLine line = em.GetComponentData<CRrLine>(truck);
                list.Add(new Dictionary<string, object>
                {
                    { "truck", i }, { "length", line.Length }, { "standing", line.Standing }, { "hud", RrLines.Standing(em, i) },
                    { "withWindow", RrLines.Length(em, i) },
                });
            }
            return list;
        }

        // The shared dumpster and the world dressing.
        public static Dictionary<string, object> WorldReport()
        {
            EntityManager em = Em;
            using EntityQuery bins = em.CreateEntityQuery(typeof(CApplianceExternalBin), typeof(CPosition));
            var d = new Dictionary<string, object> { { "dumpsters", bins.CalculateEntityCount() }, { "confinePlayers", RrConfig.ConfinePlayers } };
            RrLot lot = RrLot.Host(em);
            if (bins.CalculateEntityCount() > 0)
            {
                using NativeArray<CPosition> pos = bins.ToComponentDataArray<CPosition>(Allocator.Temp);
                Vector3 p = pos[0].Position;
                d["x"] = p.x;
                d["z"] = p.z;
                d["inTeamArea"] = lot != null && lot.Locate(p, out _) >= 0;
                d["inCourt"] = lot != null && lot.CustomerArea.Contains(new Kitchen.Layouts.LayoutPosition(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.z)));
            }
            d["hqGateTiles"] = ParkingLotView.GateTilesBuilt;
            return d;
        }

        // Every servingware provider (to-go dispenser): what it holds, its maximum, whether it takes returns.
        public static List<Dictionary<string, object>> Dispensers()
        {
            EntityManager em = Em;
            var list = new List<Dictionary<string, object>>();
            HashSet<int> servingware = ApplyToGoServingware.Servingware;
            using EntityQuery q = em.CreateEntityQuery(typeof(CItemProvider), typeof(CPosition), typeof(CAppliance));
            using NativeArray<CItemProvider> providers = q.ToComponentDataArray<CItemProvider>(Allocator.Temp);
            using NativeArray<CPosition> pos = q.ToComponentDataArray<CPosition>(Allocator.Temp);
            for (int i = 0; i < providers.Length; i++)
            {
                if (servingware == null || !servingware.Contains(providers[i].ProvidedItem))
                {
                    continue;
                }
                list.Add(new Dictionary<string, object>
                {
                    { "x", pos[i].Position.x }, { "z", pos[i].Position.z }, { "available", providers[i].Available },
                    { "maximum", providers[i].Maximum }, { "preventReturns", providers[i].PreventReturns },
                });
            }
            return list;
        }
    }
}
