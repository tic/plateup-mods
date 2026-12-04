# Writing MechChef scenarios

Practical notes for writing scenarios, gathered while writing the play-test scenarios (`playtest-*.json`). The command reference and format are in [DEVELOPMENT.md](DEVELOPMENT.md); this page is the "how to actually do it" companion.

## Launch as rarely as possible

1. Run `run.ps1 -Validate -Scenario x.json` after every edit. It needs no game and reports every mistake at once: unknown command or preference, missing argument, a `$name` reference before its `save`, a `call` hook that doesn't exist.
2. While a scenario is new, launch it with `-KeepGoing` (or `"keepGoing": true`): one launch then reports every failing check, not just the first.
3. Fix **all** reported failures in one batch, validate again, and only then relaunch. If a step only makes sense after an earlier one worked, say so with `"requires": ["that step"]` or by using its `$save`, so keep-going skips it instead of reporting noise.

Details: DEVELOPMENT.md, "Validation" and "Keep-going mode".

## Plan for few, full scenarios

Each game launch costs minutes. Put as many checks as you can into one scenario and run several scenarios in one process (`-Scenario a.json,b.json`; each starts with `new_game`). Group checks by the setup they need (map size, mod set, prefs), not by feature.

## Getting things into the restaurant

- **Place an appliance:** `spawn_appliance` `{appliance, pos [x, z], yaw?, replace?}`. `appliance` is a display name ("Plate Return"), a GDO name, or an ID. It does what vanilla does when a parcel opens (`CCreateAppliance` + `CPosition`, tile claimed in `TileManager`). `replace: true` destroys whatever occupies the tile first. Spawn during prep (before `start_day`), and check the tile is floor inside the restaurant: `dump appliances` lists what's already placed, and `XLRestaurants.Testing.XLRTest.Report` gives the layout bounds.
- **Facts about an appliance:** `appliance_info` `{appliances: [names or IDs]}`: price (`PurchaseCost`), price tier, `IsPurchasable`, `IsPurchasableAsUpgrade`, rarity, research `upgrades` (names) / `upgradeIds`, and the English blueprint text (`description`, `sections[].title/description`). Results are also keyed by the query: `byName.Plate Return.price`.
- **Items:** `create_item` (see DEVELOPMENT.md).
- **Restaurant statuses (cards):** RR's `RollingRivals.Economy.EconomyTestHooks.AddStatus` only exists with RR loaded; AP2's `AutomationPhase2.Testing.AP2Test.DisposalFilter` adds `LeaveExtendedDirt` itself. `SGlobalStatusList` has `Has`, `Add`, `Remove`.

## XL maps

`call XLRestaurants.Testing.XLRTest.ForceXL [true]` **before** `start_run` makes every map generated from then on XL (the seeded map included). Turn it off again after the run starts (`[false]`) so later scenarios in the same process get normal maps. `XLRTest.Report` says `IsXL`, the layout bounds (`MinX/MaxX/MinZ/MaxZ`), and the tables (`Tables`, `TablePositions`, `FurthestTable`). XLR also logs `[XLR] Tables: N (XL=..) at (...)` whenever the table count changes.

**Picking a seed.** XL map size depends on the layout the seed picks. Measured with Salad (bounds from `XLRTest.Report` before parcels):

| Seed | XL bounds (x, z) | Tables at start |
| --- | --- | --- |
| `xlplay1`, `xlbig1`, `xlbig2` | -10..9, -6..5 | 1 |
| `xlbig4` | -10..9, -6..7 | 2 |
| `xlbig3`, `xlbig5` | -12..13, -8..9 | 3 |
| `xlbig6` | -16..15, -12..11 | 4 (furthest at x = -15) |

Use `xlbig6` when a test needs things beyond |x| or |z| = 10 (vanilla's despawn box). The number of starting tables comes from the layout: `xlplay1` has 1 table on its normal-size map too, so a solo run starting with one table is not an XLR bug.

To compare seeds cheaply, write a throwaway scenario that repeats `new_game` → `add_player` → `ForceXL [true]` → `start_run` → `Report` per seed: six seeds take about a minute in one launch.

## Test hooks in mods

`call` invokes any public static method; hooks live in a `Testing` namespace in each mod and do nothing unless called:

| Hook | Returns |
| --- | --- |
| `AutomationPhase2.Testing.AP2Test.DisposalFilter` | Runs the disposal shop filter on a throwaway shop option without, then with, picky eaters: `RemovedWithoutPicky` (expect true), `RemovedWithPicky` (expect false). Leaves picky eaters on. |
| `AutomationPhase2.Testing.AP2Test.Couriers` | Plate Return couriers right now: `Couriers`, `Carrying` (couriers with plates), `Plates` (plates carried), `Attached` (have a carried model), `Rendered`, `Stacked` (two-plate models), `StackMismatch` (model plate count != courier count; expect 0), `Rebuilds` (same-item model rebuilds since load, a visible flicker; expect 0), `WorstGap`, `AttachedTotal`, `Detail` |
| `AutomationPhase2.Testing.AP2Test.ServeAll` | Takes ready orders and serves waiting groups (see Gotchas): `Prompted`, `Groups`, `Requests` |
| `AutomationPhase2.Testing.AP2Test.ServeAllDouble` | `ServeAll`, but each served dish queues two dirty plates (a second meal), so each customer has two plates to return |
| `AutomationPhase2.Testing.AP2Test.Shares` | Plate shares per customer for a few table sizes, keys `p<plates>m<members>`, values like `"2,1"` |
| `AdvancedRestaurantMechanics.Testing.ARMTest.SetMoney` / `SetDesksOff` | Sets the restaurant's money; switches every AI Booking Desk off/on on the host |
| `AdvancedRestaurantMechanics.Testing.ARMTest.Report` | What the views show after decoding the sync strings: `Machines`, `MachineClosed`, `MachineFee`, `MachineLabel`, `DeskLights`, `DesksOn`/`DesksOff`, `ShadedCustomers`, `OrderHuds`, `OrderHudVisible`, `OrderHudEntries`, `OrderHudWire`, `ScreenCount`/`ScreenName`/`ScreenHasIcon`/`Screens` |
| `AutomationPhase2.Testing.PickerTest.Open` `[p, x, z]` / `Has` `[p, item]` / `Report` / `CloseAll` | Smart grabber picker on the host. `Open`: picker for player p (CPlayer.ID order) on the smart grabber nearest (x, z), through hold-Act's path: `opened` (false = refused: the player has one open or someone else edits that grabber), `session`, `grabber`. `Has`: whether p's open picker list (as the host sends it) contains the item GDO name: `open`, `known`, `sent`, `has`. `Report`: `open`, `grabbers`, `detail`, `pN.grabber/count/names`. `CloseAll`: closes every picker, returns how many. Lists are sent a frame after `Open`: wait a second. |
| `AutomationPhase2.Testing.AP2Test.Returns` | `Returns`, `Plates` held in all of them, `Detail` |
| `XLRestaurants.Testing.XLRTest.ForceXL` / `Report` | see above |
| `ModCommon.Hud.PatienceHud.Report` | The patience panel: `Owner` (assembly drawing it), `Priority` (1 follow camera, 2 first person), `ClaimAge` (frames since last claimed; 0-2 means it's showing), `Rows`, `ActiveRows`. Every mod that compiles it has a copy; `call` finds the first, and the claim data is shared, so any copy reports the truth. |

## Gotchas

- **Preferences in a settings group with its own `prefsId`** (in the mod's settings.json, e.g. XLR's `camera` group: `tic.xlrestaurants.camera`, holding `patienceHud`) are registered under that ID, not the mod ID. Use it as the `prefs` key, or `set_pref` fails with "no KitchenLib preference".
- **Run with fresh DLLs.** Without `-Build` the runner deploys each mod's `bin\` as it is, so rebuild every mod you changed (including mods that compile shared `ModCommon` files) before running.
- **Load every mod a fix touches together.** Some bugs only appear with two mods loaded, e.g. two copies of the same MonoBehaviour name from shared ModCommon source clashing in Unity's stable type hash.

- **Hook return values:** a `Dictionary<string, object>` (or any `IDictionary`) is returned as a JSON object, so checks can use `Key` paths; a class is returned by its public fields.
- **Regexes in JSON** need doubled backslashes (`"\\[XLR\\]"`); a single `\[` is invalid JSON. `run.ps1 -Validate` reports it, and invalid regexes, without launching.
- **Saved references** (`$name.path`) only exist after the step that saved them ran; an `always` step at the end that refers to a name saved late fails with "unknown reference" if an earlier step failed (keep-going reports it as skipped). Save marks near the start. `-Validate` catches references to names no earlier step saves.
- **Starting tables come from parcels.** Right after `start_run` a restaurant can have fewer tables than it will; count them after `open_parcels`.
- **Customers need a hand to finish a meal.** `AutomationPhase2.Testing.AP2Test.ServeAll` takes the order of every group ringing the bell (adds `CGroupPromptedForOrder`) and satisfies every waiting request, queuing the dish's dirty plate on the table (what `AcceptIntoOrderSatisfaction` + `AddDirtItems` do). Call it once to take orders and again once `CWaitingForItem` exists; the group then eats and leaves. Pair it with `singleton SCheatNoPatienceDecrease` and `time speed`.
- **Known log noise:** KitchenLib logs `[ERROR] [KL Internal] Assigning fallback side prefab` when AP2's Food Scraps item registers; allow it with `"allowLog": [ "KL Internal. Assigning fallback side prefab" ]`.
- **Chef View turns first person back on** at every day start (and in prep). Call `ChefView.Testing.CVTest.SetUserOn [false]` *after* `start_day`, then wait ~2 s before pressing buttons: a press right as the day starts (camera switching) can be lost.
- **`SCheatNoPatienceDecrease` hides patience.** Vanilla only shows patience bars that are dropping, so with the cheat on nothing reads as patience (the patience panel shows no rows). Turn it off briefly around patience checks.
- **`start_run` seeds** are at most 8 characters (a–z, 1–9). A longer seed is only rejected at launch, not by `-Validate`.
- **`==` against an integer fails on a float** (a check for `600` doesn't match `600.0`). Compare numbers that may be floats with a range (`>` and `<`).
- **RR freezes input during its screens** (the day's card reveal, the night summary, the results screen). After `end_day`, wait for `[RR] Player input released` before any `interact` or movement check, or the input is silently swallowed.
- **RR's card reveal has no timeout** (cardRevealSeconds 0 by default): it stays until every player on a running truck readies up. Dismiss it with `ready_up` and `"until": "consent"` (the plain form waits for the day, which the reveal's ready never starts), then wait for `[RR] Card reveal over for day N (every player ready)`. `"players": [i]` readies only some. `start_day` still skips a reveal. A scenario that doesn't care can set `cardRevealSeconds` > 0 as a fallback timeout.
- **Preferences carry over between scenarios in one launch.** A `prefs` value set by an earlier scenario stays set; a scenario that relies on a default (e.g. RR's `devFirstSetupLetters` = 0) should set it explicitly.
- `call` matches the method by name and **argument count**; arguments are converted from JSON to the parameter types.
- Structs from the game often have `readonly` fields (e.g. `CShopBuilderOption.Appliance`): use their constructors. The decompiled game is the quickest way to check.
- A single MechChef process is always the host. Code that only runs on clients after a network round trip (mod view data serialization) can't be exercised; the most you can check is that the host goes through the same decode path clients use.
