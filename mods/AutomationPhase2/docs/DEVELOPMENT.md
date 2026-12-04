# Automation: Phase 2 (AP2)

A PlateUp! mod (KitchenLib) that takes the vanilla automation ideas further. It's part of the mod collection planned in [../../docs/MOD_ROADMAP.md](../../../docs/MOD_ROADMAP.md). Each feature can be turned on or off by itself (see [Feature toggles](#feature-toggles)).

| Feature | Status |
| --- | --- |
| Plate Return | Done (moved in from the old `mods/PlateReturn/`) |
| Grabbers empty full bins | Built, not yet tested in game |
| Edit rotating grabbers in prep | Built, not yet tested in game |
| Fume Hood | Built, not yet tested in game |
| Grease Trap | Built, not yet tested in game |
| Smart grabber picker | Built, not yet tested in game |
| Garbage Disposal, pre-wash, Food Scraps | Built, not yet tested in game |

## Features

### Plate Return

A red-matted workstation where customers drop off their dirty plates on their way out. Not sold in the shop (`IsPurchasable` and `IsPurchasableAsUpgrade` false). It is only obtained by researching the vanilla **Dish Rack** (`Dirty Plate Stack`, ID 434150763): `AttachDependentProperties` adds it to the Dish Rack's `Upgrades` and the Dish Rack to its own, so research can go both ways. Price: `VeryExpensive` (250). Because GameData is global, the research link exists even when the feature is off for a run.

- When a group gets up to leave and some member can reach a Plate Return with a free slot, the group **stays seated for 1.5 seconds** (`CollectWindow`) while the last course's plates appear on the table (they only appear after the group gets up). Otherwise it leaves at once.
- Then the table's plates are **shared out evenly, at most 2 per customer** (`MaxCarry`; earlier members get the extras, e.g. 3 plates for 2 customers is 2 + 1). Plates from earlier courses or a second meal that are still on the table count, so after a second meal each customer has two. Plates beyond 2 per customer stay on the table.
- Each customer with plates, in turn, takes the **closest Plate Return they can walk to** (navmesh path length, any room) that has **at least as many free slots as they have plates**, and reserves that many. Slots claimed by tablemates count. Tablemates can go to different returns. A customer with no such return (or no plate) walks straight out and their plates stay on the table, as with no Plate Return.
- A Plate Return holds **4 plates**. Plain dirty plates and leftover plates (`Plate - Dirty with food` / `with Bone`, from picky eaters) are both accepted and can be mixed.
- Slots reserved by customers still walking over count as taken, so players and other customers can't take them.
- Players use it like a counter. When it's empty they can set down one item of any kind. Once it holds a dirty or leftover plate, it takes only plates, up to 4. Customers skip a return that holds a non-plate item. Players take items off the top of the pile.
- Couriers visibly carry their plates. An item entity can't do it: vanilla `ItemView.SetPosition` is empty (an item view only moves when a holder's view parents it to its `HeldItemPosition`) and customer views have no hold point; a free plate entity was seen in game (MechChef) to stay where it was created. Instead the host's `SendCarriedPlates` sends "customer view -> plate item IDs" (`AP2C2;view:item` or `;view:item+item`) as a string in vanilla `AchievementDistributionView.ViewData` (mod view data doesn't cross the network) to `CarriedPlatesView`, a KitchenLib singleton view on every machine. It attaches the plate prefabs to each listed customer's GameObject (`PlateReturnRules.CarryForward/CarryHeight`, colliders off); a second plate sits `StackStep` (0.06, like the table pile) above the first and is parented to it, so the stack is one object ([src/PlateReturn/CarriedPlates.cs](../src/PlateReturn/CarriedPlates.cs)). A model is built once per courier and only rebuilt if the carried items change; the 0.25 s re-apply timer only adds missing models, and "no longer listed" removals happen only when a payload arrives. `CarriedPlatesView.Rebuilds` counts same-item rebuilds (should stay 0). Checked by MechChef's `playtest-fixes` scenario on the host; clients run the same decode, but no second machine has run it.
- **Flicker fix (not yet re-played):** players saw carried plates flicker while customers walked. Nothing in `CustomerView` re-creates or hides children, and the old code only rebuilt a model when its name changed, so the likely cause is that at `CarryForward` 0.35 the plate's back half sat inside the customer's body, which the walk animation moves through it. `CarryForward` is now 0.5. If it still flickers, check `Rebuilds` in the scenario's `Couriers` results first, then the customer prefab's mesh bounds with UnityPy.
- Customers who can't reach their return within 20 seconds of setting off drop their plates off anyway and leave.

### Grabbers empty full bins

A grabber whose input side faces a **full** bin pulls the trash bag out and empties the bin, just like a player taking the bag. Only bins that make bags count, so the compactor is skipped (checked through the bin's bag item, not by name, so modded bins work). A smart grabber set to some other item leaves the bag alone.

### Edit rotating grabbers in prep

During prep, **hold Act** (about 0.4 s) on a rotating grabber to cycle its output (left → up → right), the same as in practice mode. A **tap of Act** still rotates the grabber itself as an appliance, like vanilla (on release instead of on press), and Grab still picks it up. Any player can do it, on any device. Why hold-Act: [docs/GAME_INTERNALS.md](GAME_INTERNALS.md) ("Interaction modes"). **Limit:** a player with the accessibility "Act hold mode" on gets the edit on every tap, never the rotation.

### Smart grabber picker

During prep, **holding Act** (about 0.4 s) on a smart grabber opens a picker for the player who held it. A tap of Act still rotates the grabber, as in vanilla. It's a native PlateUp menu shown in that player's pause menu panel, so it works with a controller, keyboard or mouse, the same way as the pause menu. Rows, top to bottom:

- **Tab** (left/right): **All | Raw | Ingredients | Meals | Toppings | Other**, each with its item count.
- **Show** (left/right): **Items in this run** or **All items**.
- **Page** (left/right), when a tab has more than 8 items.
- Up to 8 item buttons. The current item is marked with `>`. Picking one sets the grabber's filter.
- **Clear filter** empties the filter (a plain smart grabber again, like a new one: it takes anything and shows no item). **Cancel**, Back, or the pause button closes the picker without a change.

There is no search box (the game's menus have no text field a controller can use). Any player can use it.

- The menu opens only on the machine of the player who held Act, and while it's open that machine's input is locked like in the pause menu.
- The host works out which items the run can produce and sends that list with the picker. Picks from other players reach the host: the mod can't send its own message types over the network, so both directions ride as strings on vanilla message types. How: [docs/GAME_INTERNALS.md](GAME_INTERNALS.md#mod-viewresponse-types-dont-cross-the-network).
- **Several players at once.** The host keeps one `CSmartGrabberPicker` entity per open picker, so each player can have a picker open on a different grabber at the same time. Rules (`PickerState.TryOpen`): one picker per player, and one player per grabber. A hold-Act on a grabber another player is editing does nothing (no last-write-wins race; the grabber frees up when that picker closes, or after 2 minutes if its machine went away). The host closes a picker whose grabber was destroyed. Each machine opens its own menu (in its own pause view) and only the host applies picks. Two **local** players on one machine share that machine's single pause view, so the second one's picker is cancelled at once while the first is open.
- **"Items in this run" is computed per picker.** The host builds the list when a picker opens (`PickerCatalog.AvailableFor`) and caches it under that picker's session only. Sessions are unique for the whole game process (`PickerState.NextSession`, never reset), so a new restaurant, a new run or a newly unlocked dish always gets a fresh list. (Before, the host state was a singleton whose session counter restarted at 1 in every new restaurant, while the system's cached list was keyed by that counter, so the first picker of the next restaurant showed the previous run's items: the playtest's "RR recipes in a normal restaurant".)
- **Scope extension point.** Another mod can narrow a picker's list per grabber and player with `PickerCatalog.RegisterScope(Func<EntityManager, Entity grabber, Entity player, (int[] dishes, int[] items, Func<Entity, bool> providers)>)`. Only BCL and Unity types appear in the signature, so a mod can register by reflection without referencing AP2. Rolling Rivals uses it to show only the grabber's truck's items in a match (see its docs/GAME_INTERNALS.md). "All items" still lists every item.
- How items are sorted into tabs: [docs/GAME_INTERNALS.md](GAME_INTERNALS.md#sorting-items-for-the-smart-grabber-picker-research-item-2).

### Garbage Disposal, pre-wash, Food Scraps

The **Garbage Disposal** (uncommon, medium price) goes next to a sink. `FilterDisposalWithoutLeftovers` takes it out of the shop unless `RestaurantStatus.LeaveExtendedDirt` (picky eaters) is active. Every sink except the dishwasher then gets a **pre-wash phase** for leftover plates (`Plate - Dirty with food` / `with Bone`):

- Each leftover plate in the sink pre-washes first, at half its normal wash time, worked exactly like washing: on manual sinks it only progresses (with sound and animation) while a player holds Act; the soaking sink does it by itself. Taking the plate out resets its pre-wash, as with vanilla washing. Vanilla washes each plate as its own process, so pre-wash is per plate too.
- At 100% each leftover plate puts one **Food Scraps** into the first disposal next to the sink with room, clockwise from up, and immediately turns into a plain dirty plate; the normal wash then starts on it. If no disposal has room, it waits at 100% until space opens.
- With no disposal next to the sink, a leftover plate can sit in it but won't wash. Take it back out by hand or with a grabber.
- The disposal holds **4** Food Scraps in a visible pile and takes nothing else, from sinks, players, conveyors or grabbers. Grab takes the top scrap, and grabbers pull scraps out like from a counter.
- **Food Scraps** can be held, set on counters and conveyors, and binned in any bin (one layer in the compactor). It can't be served, combined or plated.
- The dishwasher is unchanged.

### Fume Hood

Placed on the same tile as another appliance, on the ceiling layer, so it doesn't clash with floor protectors or mess. The appliance underneath **never catches fire**. Uncommon, costs 40 (`PurchaseCostOverride`). No vanilla appliance uses the ceiling layer, so check in game that it can be placed and picked up.

### Grease Trap

Every appliance next to it (up, right, down, left, not through walls) **makes no mess**. Common, medium price (60).

## Feature toggles

Settings are declared in [settings.json](../settings.json) and live in **Options → Mod Preferences → AP2 Features** in the main menu and the pause menu. The host's settings apply. They are **locked when a run starts** (stored in the save as `SAP2Features`), and the pause-menu page shows what is on for the current run. A feature that's off is removed from the shop and stops running. Copies you already placed stay put but do nothing. Shared code for this lives in [../ModCommon/](../../ModCommon/).

## Building

The mod's id and version live in `mod.json` and are stamped into the DLL at build time (product version `X.Y.Z+dev.<commit>`; see [../Directory.Build.targets](../../Directory.Build.targets)). Record user-visible changes in [CHANGELOG.md](../CHANGELOG.md) under `[Unreleased]`.

Everything builds in Docker; you don't need a .NET SDK on the host.

```bash
cp env/.env.template env/.env   # then edit paths if your Steam library differs
./build.sh                      # -> bin/AutomationPhase2.dll
./build.sh deploy               # build and copy to <PLATEUP_DIR>/Mods/AutomationPhase2/
```

`env/.env` needs:

| Variable | Meaning |
| --- | --- |
| `PLATEUP_DIR` | Folder containing `PlateUp.exe` (the build references `PlateUp_Data/Managed/*.dll`) |
| `KITCHENLIB_DIR` | KitchenLib Steam Workshop folder (contains `KitchenLib-Workshop.dll`) |

At runtime the mod needs **KitchenLib** and **Harmony** (Steam Workshop items 2898069883 and 2898033283) to be subscribed. If an old `Mods/PlateReturn/` folder is still in the game install, delete it, or the Plate Return gets registered twice.

## Testing in game

1. Run `./build.sh deploy`, then launch PlateUp.
2. Check `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\Player.log` for KitchenLib's load line, the `[AP2] Locked features for this run` line when a run starts, and any exceptions mentioning `AutomationPhase2`.
3. Also deploy [../DevTools](../../DevTools/) (`../DevTools/build.sh deploy`). Start a run as host, press **Ctrl+Shift+T** to open KitchenLib's DevUI, open the **Dev Tools** tab, and search for "Plate Return", "Fume Hood", "Grease Trap" or "Garbage Disposal". Clicking one drops a free blueprint letter at your feet.
4. The **Plate Return** tab adds dirty or leftover plates to every placed return. **Dev Tools → Restart day** reloads the start-of-day autosave, so you can retry without relaunching.

## Layout

- [build.sh](../build.sh): thin wrapper around the shared [../build-mod.sh](../../build-mod.sh).
- [src/Mod.cs](../src/Mod.cs): KitchenLib entry point. Registers the appliances and the feature menu.
- [src/AP2Features.cs](../src/AP2Features.cs): the feature list, the run-lock singleton, and the concrete ModCommon systems and menu.
- [src/PlateReturn/](../src/PlateReturn/): the Plate Return appliance and its ECS systems (customer trips, player placement, the top-of-pile pointer).
- [src/TrashGrabbing/](../src/TrashGrabbing/), [src/GrabberEditing/](../src/GrabberEditing/) (rotating grabber cycling and the smart grabber picker), [src/FumeHood/](../src/FumeHood/), [src/GreaseTrap/](../src/GreaseTrap/), [src/GarbageDisposal/](../src/GarbageDisposal/) (disposal, Food Scraps, pre-wash): one folder per feature.
- [docs/GAME_INTERNALS.md](GAME_INTERNALS.md): the vanilla systems this mod hooks into, found by decompiling the game.
