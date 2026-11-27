using System.Collections.Generic;
using System.Linq;
using System.Text;
using FoodTruckFrenzy.Economy;
using FoodTruckFrenzy.Recipes;
using KitchenData;
using KitchenLib.Utils;
using UnityEngine;

namespace FoodTruckFrenzy.Inventory
{
    // Test hook for the milestone A inventory (docs/VANILLA_INVENTORY.md): the harness's
    // "call FoodTruckFrenzy.Inventory.VanillaInventory.Report" (any scene; GameData is loaded at boot) returns every
    // appliance, base dish, customer type and decor with the FTF verdicts, plus the same as markdown, which the
    // inventory scenario saves and docs/VANILLA_INVENTORY.md is made from. Modded GDOs are included and marked, so a run
    // with Automation: Phase 2 loaded shows its verdicts too.
    public sealed class VanillaInventory
    {
        public sealed class ApplianceRow
        {
            public int id;
            public string name;
            public string displayName;
            public string mod;
            public bool purchasable;
            public bool upgrade;
            public string priceTier;
            public int cost;
            public string tags;
            public string rarity;
            public string theme;
            public string season;
            public string properties;
            public string processes;
            public string effect;
            public string verdict;
            public string reason;
        }

        public sealed class DishRow
        {
            public int id;
            public string name;
            public string displayName;
            public string mod;
            public string type;
            public int stars;
            public bool unlockable;
            public bool hasMain;
            public string menu;
            public bool seasonal;
            public int kitSize;
            public string kit;
            public bool fits;
            public bool inPool;
            public bool inPoolWithDessertBases;
        }

        public sealed class SimpleRow
        {
            public int id;
            public string name;
            public string detail;
        }

        public int appliances;
        public int purchasable;
        public int keep;
        public int remove;
        public int reskin;
        // Purchasable, kept appliances that could still change another truck's patience bars or the whole run: must be 0.
        public int keptCrossTruck;
        public int keptTables;
        public string ap2PlateReturn;
        public string ap2GarbageDisposal;
        public int kitCapacity;
        public int pool;
        public int poolWithDessertBases;
        public List<ApplianceRow> applianceRows = new List<ApplianceRow>();
        public List<DishRow> dishRows = new List<DishRow>();
        public List<SimpleRow> customerTypes = new List<SimpleRow>();
        public List<SimpleRow> decor = new List<SimpleRow>();
        public string markdown;

        public static VanillaInventory Report()
        {
            var r = new VanillaInventory { kitCapacity = StartingKits.Capacity };
            foreach (Appliance a in GameData.Main.Get<Appliance>().OrderBy(x => x.ID))
            {
                ShopVerdict verdict = ShopRules.Judge(a, out string reason);
                var row = new ApplianceRow
                {
                    id = a.ID,
                    name = a.name,
                    displayName = Safe(() => a.Name),
                    mod = GDOUtils.GetCustomGameDataObject(a.ID)?.ModID ?? "",
                    purchasable = a.IsPurchasable,
                    upgrade = a.IsPurchasableAsUpgrade,
                    priceTier = a.PriceTier.ToString(),
                    cost = a.PurchaseCost,
                    tags = a.ShoppingTags.ToString(),
                    rarity = a.RarityTier.ToString(),
                    theme = a.ThemeRequired.ToString(),
                    season = a.RestrictedToSeason.ToString(),
                    properties = string.Join(" ", (a.Properties ?? new List<IApplianceProperty>()).Where(p => p != null).Select(p => p.GetType().Name)),
                    processes = string.Join(" ", (a.Processes ?? new List<Appliance.ApplianceProcesses>()).Where(p => p.Process != null).Select(p => p.Process.name)),
                    effect = ShopRules.DescribeEffect(a),
                    verdict = verdict.ToString(),
                    reason = reason,
                };
                r.applianceRows.Add(row);
                r.appliances++;
                bool shop = a.IsPurchasable || a.IsPurchasableAsUpgrade;
                if (shop)
                {
                    r.purchasable++;
                }
                switch (verdict)
                {
                    case ShopVerdict.Keep:
                        r.keep++;
                        break;
                    case ShopVerdict.Remove:
                        r.remove++;
                        break;
                    default:
                        r.reskin++;
                        break;
                }
                if (shop && verdict != ShopVerdict.Remove)
                {
                    if (ShopRules.ReachesOtherTrucks(a, out string _))
                    {
                        r.keptCrossTruck++;
                    }
                    if (a.GetProperty(out Kitchen.CApplianceTable _))
                    {
                        r.keptTables++;
                    }
                }
            }
            r.ap2PlateReturn = ModVerdict("PlateReturn");
            r.ap2GarbageDisposal = ModVerdict("GarbageDisposal");

            var pool = new HashSet<int>(RecipePool.Build(false).Select(d => d.ID));
            var poolDesserts = new HashSet<int>(RecipePool.Build(true).Select(d => d.ID));
            r.pool = pool.Count;
            r.poolWithDessertBases = poolDesserts.Count;
            foreach (Dish d in GameData.Main.Get<Dish>().Where(x => x.Type == DishType.Base).OrderBy(x => x.Difficulty).ThenBy(x => x.ID))
            {
                List<KitItem> kit = StartingKits.For(d);
                r.dishRows.Add(new DishRow
                {
                    id = d.ID,
                    name = d.name,
                    displayName = Safe(() => d.Name),
                    mod = GDOUtils.GetCustomGameDataObject(d.ID)?.ModID ?? "",
                    type = d.Type.ToString(),
                    stars = d.Difficulty,
                    unlockable = d.IsUnlockable,
                    hasMain = RecipePool.HasMain(d),
                    menu = string.Join(" ", (d.UnlocksMenuItems ?? new List<Dish.MenuItem>()).Where(m => m.Item != null).Select(m => $"{m.Item.name}({m.Phase})")),
                    seasonal = RecipePool.IsSeasonal(d),
                    kitSize = kit.Count,
                    kit = StartingKits.Describe(kit),
                    fits = StartingKits.Fits(d),
                    inPool = pool.Contains(d.ID),
                    inPoolWithDessertBases = poolDesserts.Contains(d.ID),
                });
            }
            foreach (CustomerType c in GameData.Main.Get<CustomerType>().OrderBy(x => x.ID))
            {
                r.customerTypes.Add(new SimpleRow { id = c.ID, name = c.name, detail = $"generic {c.IsGenericGroup}, group {c.MinGroupSize}..{c.MaxGroupSize}" });
            }
            foreach (Decor d in GameData.Main.Get<Decor>().OrderBy(x => x.ID))
            {
                r.decor.Add(new SimpleRow { id = d.ID, name = d.name, detail = $"{d.Type}, available {d.IsAvailable}, applicator {(d.ApplicatorAppliance != null ? d.ApplicatorAppliance.name : "-")}" });
            }
            r.markdown = Markdown(r);
            Debug.Log($"[FTF] Inventory: {r.appliances} appliances ({r.purchasable} in the shop: keep {r.keep}, remove {r.remove}, reskin {r.reskin});"
                + $" {r.dishRows.Count} base dishes, pool {r.pool} ({r.poolWithDessertBases} with dessert bases); kit capacity {r.kitCapacity}");
            return r;
        }

        private static string ModVerdict(string name)
        {
            KitchenLib.Customs.CustomGameDataObject gdo = Economy.ShopRules.FindModGdo("gmf.automationphase2", name);
            if (gdo == null)
            {
                return "absent";
            }
            return ShopRules.Judge(gdo.ID, out string _).ToString();
        }

        private static string Safe(System.Func<string> get)
        {
            try
            {
                return get() ?? "";
            }
            catch (System.Exception)
            {
                return "";
            }
        }

        private static string Cell(string s) => (s ?? "").Replace("|", "/").Replace("\n", " ");

        private static string Markdown(VanillaInventory r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("## Summary");
            sb.AppendLine();
            sb.AppendLine($"- Appliances: {r.appliances}, of which {r.purchasable} can be bought (or bought as an upgrade).");
            sb.AppendLine($"- Verdicts over all appliances: Keep {r.keep}, Remove {r.remove}, Reskin {r.reskin}. Purchasable ones kept that could reach another truck: {r.keptCrossTruck}. Tables kept: {r.keptTables}.");
            sb.AppendLine($"- Automation: Phase 2 Plate Return: {r.ap2PlateReturn}; Garbage Disposal: {r.ap2GarbageDisposal}.");
            sb.AppendLine($"- Starting kit capacity per truck: {r.kitCapacity} appliances.");
            sb.AppendLine($"- Recipe pool: {r.pool} dishes; {r.poolWithDessertBases} with dessert-only base dishes.");
            sb.AppendLine();
            sb.AppendLine("## Base dishes");
            sb.AppendLine();
            sb.AppendLine("| ID | Name | Stars | Unlockable | Main course | Seasonal | Kit size | Fits | In pool | In pool with dessert bases | Menu | Kit |");
            sb.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (DishRow d in r.dishRows)
            {
                sb.AppendLine($"| {d.id} | {Cell(d.displayName)} ({Cell(d.name)}){(d.mod != "" ? " [mod " + d.mod + "]" : "")} | {d.stars} | {Yes(d.unlockable)} | {Yes(d.hasMain)} | {Yes(d.seasonal)} | {d.kitSize} | {Yes(d.fits)} | {Yes(d.inPool)} | {Yes(d.inPoolWithDessertBases)} | {Cell(d.menu)} | {Cell(d.kit)} |");
            }
            sb.AppendLine();
            sb.AppendLine("## Appliances");
            sb.AppendLine();
            sb.AppendLine("Verdict: Keep, Remove (with the rule that removed it) or Reskin (kept, new look in milestone H). Shop: purchasable / as upgrade.");
            sb.AppendLine();
            sb.AppendLine("| ID | Name | Verdict | Reason | Shop | Price tier | Cost | Tags | Rarity | Theme | Season | Effect | Properties | Processes |");
            sb.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (ApplianceRow a in r.applianceRows)
            {
                string shop = a.purchasable ? "yes" : a.upgrade ? "upgrade" : "no";
                sb.AppendLine($"| {a.id} | {Cell(a.displayName)} ({Cell(a.name)}){(a.mod != "" ? " [mod " + a.mod + "]" : "")} | {a.verdict} | {Cell(a.reason)} | {shop} | {a.priceTier} | {a.cost} | {Cell(a.tags)} | {a.rarity} | {a.theme} | {a.season} | {Cell(a.effect)} | {Cell(a.properties)} | {Cell(a.processes)} |");
            }
            sb.AppendLine();
            sb.AppendLine("## Customer types");
            sb.AppendLine();
            sb.AppendLine("| ID | Name | Detail |");
            sb.AppendLine("| --- | --- | --- |");
            foreach (SimpleRow c in r.customerTypes)
            {
                sb.AppendLine($"| {c.id} | {Cell(c.name)} | {Cell(c.detail)} |");
            }
            sb.AppendLine();
            sb.AppendLine("## Decor");
            sb.AppendLine();
            sb.AppendLine("| ID | Name | Detail |");
            sb.AppendLine("| --- | --- | --- |");
            foreach (SimpleRow d in r.decor)
            {
                sb.AppendLine($"| {d.id} | {Cell(d.name)} | {Cell(d.detail)} |");
            }
            return sb.ToString();
        }

        private static string Yes(bool b) => b ? "yes" : "no";
    }
}
