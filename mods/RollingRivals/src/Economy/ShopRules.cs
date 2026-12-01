using System.Collections.Generic;
using RollingRivals.Lot;
using RollingRivals.ToGo;
using Kitchen;
using KitchenData;
using KitchenLib.Customs;
using KitchenLib.Utils;

namespace RollingRivals.Economy
{
    public enum ShopVerdict
    {
        Keep,
        Remove,
        // Kept, but its look changes in milestone H (the to-go box dispenser).
        Reskin,
    }

    // Which appliances stay in an RR match's shop (roadmap "The truck and its space", "Other mods"; coordinator decisions
    // 2026-11-26). One pure function used by the shop filter (RrShopFilter), the inventory dump (VanillaInventory) and the
    // in-game audit (EconomyTestHooks.ShopAudit), so the three always agree. Rules are read from each appliance's GameData
    // at runtime; the first that matches wins:
    //  0. explicit keeps by ID (ForceKeep, v0.2: the plain sink);
    //  1. explicit overrides by ID (ForceRemove, filled from docs/VANILLA_INVENTORY.md);
    //  2. Automation: Phase 2's dish appliances, looked up by mod ID and name through KitchenLib (null without AP2);
    //  3. tables, chairs, and providers of items placed at a table (an item effect with CEffectCreator.AffectTables);
    //  4. washing up: a Clean process (AssetReference.MustHaveOneOfProcesses), or a provider of dirty items (items that
    //     wash back into something);
    //  5. decor: the Decoration or SpecialEvent (seasonal decorations) tag, a theme requirement, CGivesDecoration;
    //  6. research and blueprint desks (BlueprintUpgrader / BlueprintStore tags, desk properties, the researchable
    //     upgrade), which act on letters;
    //  7. anything that can reach another truck or the whole run (ReachesOtherTrucks): run statuses, global effect
    //     ranges, tile ranges as long as the distance between two teams' kitchens, AppliesEffects;
    //  8. money and shop side channels (money grants, the booking desk, shop discounts, extra or fewer blueprints, card
    //     rerolls and skips, run heat);
    //  9. front-of-house appliances that need customers inside (host stand, buffet, order encouragers, ordering terminals,
    //     flower pots, and anything tagged only front of house), since RR customers never come in.
    // Everything else is Keep, or Reskin for a servingware provider (the plate stack becomes the to-go box dispenser).
    public static class ShopRules
    {
        // Overrides from the inventory review (docs/VANILLA_INVENTORY.md). Reason shown in the dump.
        private static readonly Dictionary<int, string> ForceRemove = new Dictionary<int, string>
        {
            { -262439022, "plate rack (washing up)" },
        };

        // v0.2 (user decision 2026-11-30): the plain sink stays in the shop (pans and pots); its upgrades (Soaking Sink,
        // Power Sink, Wash Basin, Dish Washer) and every plate item stay out by rule 4.
        public const int PlainSink = 1083874952;

        private static readonly Dictionary<int, string> ForceKeep = new Dictionary<int, string>
        {
            { PlainSink, "plain sink (kept for pans and pots)" },
        };


        // Mod appliances removed without referencing the mod: (mod ID, UniqueNameID) through KitchenLib's registry.
        private static readonly (string Mod, string Name, string Reason)[] ModRemove =
        {
            ("tic.automationphase2", "PlateReturn", "AP2 Plate Return (dishes)"),
            ("tic.automationphase2", "GarbageDisposal", "AP2 Garbage Disposal (washing up)"),
        };

        // Distance in tiles between two teams' kitchens or aprons on the lot (ring, buffer, ring), below which a tile-range
        // effect could reach another truck. Rings and the buffer hold no appliance by day (vanilla's sidewalk rule).
        public static int RivalDistance => (2 * LotDimensions.RingWidth) + LotDimensions.RingGap + 1;

        private static readonly HashSet<string> TableTypes = new HashSet<string>
        {
            nameof(CApplianceTable), nameof(CApplianceChair), nameof(CApplianceGhostChair), nameof(CPreserveTableConsumables),
        };

        private static readonly HashSet<string> DeskTypes = new HashSet<string>
        {
            nameof(CDeskTarget), nameof(CDurationRequiresDeskTarget), nameof(CApplianceDeskIterate), nameof(CEnchantBlueprintAfterDuration),
            nameof(CModifyBlueprintStoreAfterDuration), nameof(CDeskRequiresEnchantment), nameof(CAcceptsResearchValue), nameof(CBlueprintStore),
            nameof(CCountsAsBlueprintImprover),
        };

        private static readonly HashSet<string> MoneyAndShopTypes = new HashSet<string>
        {
            nameof(CMoneyGrant), nameof(CMinimumMoney), nameof(CGrantMoneyAfterDuration), nameof(CAccelerateTimeAfterDuration),
            nameof(CGrantsShopDiscount), nameof(CGrantsExtraBlueprint), nameof(CRemovesShopBlueprint), nameof(CGrantsFirstDayShop),
            nameof(CGrantsCardReroll), nameof(CGrantsCardSkip), nameof(CAddRunHeat),
        };

        private static readonly HashSet<string> FrontOfHouseTypes = new HashSet<string>
        {
            nameof(CApplianceHostStand), nameof(CTablePrioritiseCorrectGroups), nameof(COrderEncourager), nameof(CProvidesBuffet),
            nameof(CApplianceOrderMachine), nameof(CFlowerProvider),
        };

        // Verdicts by appliance ID, and the item a kept provider provides. Whether that item is servingware (Reskin) is decided
        // at each call, not cached: ApplyToGoServingware only knows the full servingware set during a match.
        private static readonly Dictionary<int, (ShopVerdict, string, int)> Cache = new Dictionary<int, (ShopVerdict, string, int)>();
        private static Dictionary<int, string> _modRemoved;

        public static ShopVerdict Judge(Appliance a, out string reason)
        {
            if (a == null)
            {
                reason = "unknown";
                return ShopVerdict.Keep;
            }
            if (!Cache.TryGetValue(a.ID, out (ShopVerdict Verdict, string Reason, int Provided) found))
            {
                found.Verdict = Decide(a, out found.Reason, out found.Provided);
                Cache[a.ID] = found;
            }
            if (found.Verdict == ShopVerdict.Keep && found.Provided != 0 && IsServingware(found.Provided))
            {
                reason = "servingware provider (to-go box dispenser)";
                return ShopVerdict.Reskin;
            }
            reason = found.Reason;
            return found.Verdict;
        }

        public static ShopVerdict Judge(int applianceId, out string reason)
        {
            if (!GameData.Main.TryGet(applianceId, out Appliance a))
            {
                reason = "not an appliance";
                return ShopVerdict.Keep;
            }
            return Judge(a, out reason);
        }

        private static ShopVerdict Decide(Appliance a, out string reason, out int provides)
        {
            provides = 0;
            if (ForceKeep.TryGetValue(a.ID, out reason))
            {
                return ShopVerdict.Keep;
            }
            if (ForceRemove.TryGetValue(a.ID, out reason))
            {
                return ShopVerdict.Remove;
            }
            if (ModRemoved().TryGetValue(a.ID, out reason))
            {
                return ShopVerdict.Remove;
            }
            var types = new HashSet<string>();
            CItemProvider provider = default;
            bool isProvider = false;
            if (a.Properties != null)
            {
                foreach (IApplianceProperty p in a.Properties)
                {
                    if (p == null)
                    {
                        continue;
                    }
                    types.Add(p.GetType().Name);
                    if (p is CItemProvider ip)
                    {
                        provider = ip;
                        isProvider = true;
                    }
                }
            }
            Item provided = isProvider && GameData.Main.TryGet(provider.DefaultProvidedItem, out Item i) ? i : null;

            if (Mod.ServingHatch != null && a.ID == Mod.ServingHatch.ID)
            {
                reason = "RR serving hatch (not in the shop)";
                return ShopVerdict.Keep;
            }
            if (Overlaps(types, TableTypes))
            {
                reason = "table or chair";
                return ShopVerdict.Remove;
            }
            if (provided != null && PlacedAtTable(provided))
            {
                reason = $"provides {provided.name}, placed at a table";
                return ShopVerdict.Remove;
            }
            if (Washes(a))
            {
                reason = "washing up (clean process)";
                return ShopVerdict.Remove;
            }
            if (provided != null && IsDirty(provided))
            {
                reason = $"provides dirty {provided.name} (washing up)";
                return ShopVerdict.Remove;
            }
            if ((a.ShoppingTags & (ShoppingTags.Decoration | ShoppingTags.SpecialEvent)) != 0 || a.ThemeRequired != DecorationType.Null
                || types.Contains(nameof(CGivesDecoration)))
            {
                reason = "decor";
                return ShopVerdict.Remove;
            }
            if ((a.ShoppingTags & (ShoppingTags.BlueprintUpgrader | ShoppingTags.BlueprintStore)) != 0 || Overlaps(types, DeskTypes)
                || a.ID == AssetReference.ResearchAppliance)
            {
                reason = "research or blueprint desk";
                return ShopVerdict.Remove;
            }
            if (ReachesOtherTrucks(a, out reason))
            {
                return ShopVerdict.Remove;
            }
            if (Overlaps(types, MoneyAndShopTypes))
            {
                reason = "money or shop side channel";
                return ShopVerdict.Remove;
            }
            if (Overlaps(types, FrontOfHouseTypes) || ((a.ShoppingTags & ShoppingTags.FrontOfHouse) != 0
                && (a.ShoppingTags & ~(ShoppingTags.FrontOfHouse | ShoppingTags.Basic)) == 0))
            {
                reason = "front of house (customers never come inside)";
                return ShopVerdict.Remove;
            }
            provides = provided?.ID ?? 0;
            reason = "";
            return ShopVerdict.Keep;
        }

        // Rule 7: an appliance whose effect can reach another truck's appliances or window customer, or the whole run. By day
        // appliances only stand in kitchens and aprons (rings and the buffer are cleared like vanilla's sidewalk), and two
        // teams' kitchens are RivalDistance tiles apart, so a tile range shorter than that, a room range (each kitchen is
        // its own room), a table-set, self or directional range stays inside its own truck. Hobs and bins carry such
        // short-range table modifiers (milestone F inventory): they stay, and only touch their own truck's hatch.
        public static bool ReachesOtherTrucks(Appliance a, out string reason)
        {
            if (a.EffectType?.GetType().Name == "CAppliesStatus")
            {
                reason = "applies a run status (reaches every truck)";
                return true;
            }
            if (a.EffectType != null && a.EffectRange is CEffectRangeGlobal)
            {
                reason = "global effect range (reaches every truck)";
                return true;
            }
            if (a.EffectType != null && a.EffectRange is CEffectRangeTiles tiles && tiles.Tiles >= RivalDistance)
            {
                reason = $"effect range {tiles.Tiles} tiles (another truck is {RivalDistance} away)";
                return true;
            }
            if (a.AppliesEffects != null && a.AppliesEffects.Count > 0)
            {
                reason = "run-wide effects (AppliesEffects)";
                return true;
            }
            reason = "";
            return false;
        }

        public static string DescribeEffect(Appliance a)
        {
            if (a.EffectType == null)
            {
                return a.AppliesEffects?.Count > 0 ? "applies effects" : "";
            }
            string range = a.EffectRange is CEffectRangeTiles t ? $"Tiles {t.Tiles}" : a.EffectRange?.GetType().Name.Replace("CEffectRange", "") ?? "-";
            return $"{a.EffectType.GetType().Name} ({range}){(a.AppliesEffects?.Count > 0 ? " +applies" : "")}";
        }

        // A mod's GDO by mod ID and UniqueNameID, or null when the mod isn't loaded. (GDOUtils.GetCustomGameDataObject(mod,
        // name) falls back to a lookup by mod name and logs a KitchenLib warning when the mod is absent.)
        public static CustomGameDataObject FindModGdo(string mod, string name) =>
            GDOUtils.GetCustomGameDataObjectsFromMod(mod).Find(g => g.UniqueNameID == name);

        private static Dictionary<int, string> ModRemoved()
        {
            if (_modRemoved == null)
            {
                _modRemoved = new Dictionary<int, string>();
                foreach ((string mod, string name, string why) in ModRemove)
                {
                    CustomGameDataObject gdo = FindModGdo(mod, name);
                    if (gdo != null)
                    {
                        _modRemoved[gdo.ID] = why;
                    }
                }
            }
            return _modRemoved;
        }

        // The item goes on a table: one of its item effects affects tables (KM CreateAttachedEffects attaches it to the
        // table set the item is placed on).
        private static bool PlacedAtTable(Item item)
        {
            if (item.Properties == null)
            {
                return false;
            }
            foreach (IItemProperty p in item.Properties)
            {
                if (p is CEffectCreator creator && creator.AffectTables)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool Washes(Appliance a)
        {
            if (a.Processes == null)
            {
                return false;
            }
            foreach (Appliance.ApplianceProcesses p in a.Processes)
            {
                if (p.Process != null && AssetReference.MustHaveOneOfProcesses.Contains(p.Process.ID))
                {
                    return true;
                }
            }
            return false;
        }

        // An item that is washed: it has a clean process (dirty plates, cups, pots). Read from the item's own processes, not
        // from DirtiesTo, which ApplyToGoServingware clears during a match.
        public static bool IsDirty(Item item)
        {
            if (item?.DerivedProcesses == null)
            {
                return false;
            }
            foreach (Item.ItemProcess p in item.DerivedProcesses)
            {
                if (p.Process != null && AssetReference.MustHaveOneOfProcesses.Contains(p.Process.ID))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsServingware(int item) =>
            item == AssetReference.Plate || (ApplyToGoServingware.Servingware?.Contains(item) ?? false);

        private static bool Overlaps(HashSet<string> types, HashSet<string> category)
        {
            foreach (string t in types)
            {
                if (category.Contains(t))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
