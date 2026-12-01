# Advanced Restaurant Mechanics (ARM)

A PlateUp! mod (KitchenLib) that adds new systems for running the restaurant. It's part of the mod collection planned in [../../docs/MOD_ROADMAP.md](../../../docs/MOD_ROADMAP.md). Each feature can be turned on or off under **Options Ã¢â€ â€™ Mod Preferences Ã¢â€ â€™ ARM Features**. Declared in [settings.json](../settings.json). Toggles are locked when a run starts, as in [../AutomationPhase2/](../../AutomationPhase2/docs/DEVELOPMENT.md#feature-toggles).

| Feature | Status |
| --- | --- |
| Time Machine | Built, not yet tested in game |
| AI Booking Desk | Built, not yet tested in game |
| Order Display | Built, not yet tested in game |

Game internals behind these features (schedule, patience, customer colour, views) are in [docs/GAME_INTERNALS.md](GAME_INTERNALS.md).

## Time Machine

- A blueprint that costs **1000**. Not sold in the shop (`IsPurchasable` false), like the Teleporter. It forms a research cycle with the vanilla Teleporter (ID 459840623): `AttachDependentProperties` adds each to the other's `Upgrades`.
- Looks like a desk with a small microwave on it and a flux capacitor on top. The microwave starts open.
- Press **Act** on it **during service** to close the microwave and start a **10 second** countdown (progress bar). Press Act again before it ends to cancel: the microwave opens and nothing happens. When the countdown ends, the day restarts from the start-of-day autosave. In practice mode it can be run as a dry run: the countdown plays but at the end the microwave just opens again, with no rewind and no fee. A countdown still going when the day ends is cancelled.
- A large tilted placard (bold black text on white) hanging from the desk's front edge shows the next fee. While the countdown runs the bar uses vanilla's burn style (yellow-to-red flashing with the warning icon, but a clock icon instead of the flame; hidden when idle) and the microwave interior pulses purple and green.
- The fee starts at **250** and rises by **250** with each use, for the whole run. You can't start it if you can't pay the next fee: it still highlights, but Act does nothing and `Player.log` shows `[ARM] Time Machine Act ignored: the next use costs X, the restaurant has Y`. Other rejected presses (feature off for the run, not service or practice) log the reason the same way.
- The fee is charged **after** the reload. The reload brings back the start-of-day money, which can be less than you had when you used it. If so, the charge is capped at what you have, so money never goes below 0.
- The use count and any unpaid fee live outside the save, in `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\ModData\tic.advancedrestaurantmechanics\timemachine.txt`. Each line holds a run ID, the use count and the unpaid fee. The run ID comes from ARM's run lock (`SARMFeatures.RunId`), which is in the save, so it survives the reload.

## AI Booking Desk

- A desk variant. It's sold as an **Office** upgrade blueprint costing **60** (`PriceTier.Medium` with `PurchaseCostOverride = 60`: the middle of the vanilla desks' tiers and the same as the Blueprint Desk, the other upgrade-only desk). The Research Desk can turn any vanilla desk's blueprint into it (priced at the AI desk's cost, as vanilla research does), and turn it back into any of the vanilla desks listed in `AIBookingDesk.cs`, so research can cycle out of it.
- While it's placed, during service, it books the next scheduled group whenever no group is walking up or queueing outside. So about one group is always waiting. The group comes from the day's schedule, so the day's total doesn't change. Unlike the vanilla booking desk, it doesn't skip the clock forward.
- Each booking plays the vanilla booking-desk phone ring (`SoundEvent.BookingDeskRing`) and pays the vanilla call-in bonus of `3 + day / 2` coins straight away, with the delivery chime and a money popup over the desk. This copies vanilla `BringNextCustomerAfterDuration`, which pays the bonus when the desk is used rather than tagging the group, so there's no vanilla group component to reuse.
- **On/off switch:** **hold Act** (~0.4 s) on the desk to switch it off or on, in prep or during service. In prep, tap Act still rotates it like any appliance; during service a tap does nothing (the desk only clones the vanilla booking desk's model, not its `CBookingDesk` call-in interaction). Switching off mid-day stops booking at once; groups already booked keep their fee/patience logic. It starts on. The state is saved on the desk (`CAIBookingDeskOff` present = off), so it carries across days and save/reload. Off means no bookings, no fee, no bonus, no ring. The robot's eyes and antenna ball go dark grey when it's off (synced to every client through ARM's sync view, see [Multiplayer sync](#multiplayer-sync)). Switching plays `ProcessComplete` (on) or `PlayerItemDrop` (off). The hold detection copies AutomationPhase2's `GrabberHoldAct` (`AllowAnyMode` so it sees both the prep Appliances mode and the service Items mode; release is read from the player's `CInputData`, hence the `Controllers.dll` reference). Looking away mid-hold cancels the toggle; the release then counts as a tap.
- Booked customers have **15% less** seating, service and food patience, and they're shaded **grey**.
- **Fee:** `ceil(day / 5)` coins per customer, charged when the group arrives at the queue. If the money on hand can't cover the next group's fee, it doesn't book. The charge is capped at the money on hand.

## Order Display

- An uncommon, medium-price appliance. It hangs on a wall like the vanilla paintings (Wall occupancy layer plus `CMustHaveWall`), so it doesn't take up a floor tile, and covers the room it hangs in.
- Players standing in a covered room see a row of dish icons along the top of the screen, each with a count badge. It shows every dish still owed to groups that have placed their order. Groups still choosing don't count, and tables aren't shown.
- One icon per distinct order: item ID plus its sorted components (from the ordered item entity's `CItem.Items`), so two burgers with different toppings are two icons. Each unsatisfied `CWaitingForItem` entry (one per customer request, `MemberIndex` = who) adds 1; served ones drop out.
- Sides are their own `CWaitingForItem` entries (`IsSide`), so they show as their own icons. Requested extras (condiments asked for after the main is served: `Extra` / `ExtraRequested` / `!ExtraSatisfied`, group in `CGroupAwaitingExtra`) also show as their own icon, keyed by the extra's item ID.
- The host logs `[ARM] Order Display tally (...)` whenever the tally changes (at most once a second), listing each `itemID:components` key and count.
- Order, left to right: lowest patience among the groups waiting for that dish first. *This rule is the roadmap's proposal and isn't confirmed yet.*
- As many icons as fit across the screen. If they don't all fit, the last slot shows `+N` for the dishes left out.
- **Look and place (2026-11-30, not yet checked in game).** The row is built from vanilla's UI pieces under vanilla's UI container (shared [../../ModCommon/hud/NativeHud.cs](../../ModCommon/hud/NativeHud.cs), the same approach as Rolling Rivals' styled HUD):
  - each dish is a `PanelElement` with an orange stripe, its snapshot as a `SpriteRenderer`, and `xN` in the game's font (the dish name when there is no icon);
  - slots are 1.2 UI units square in the shared top band (`HudLayout`: y 3.95 to 2.75, below vanilla's day bar), so the row never overlaps the patience summary (left column, from y 2.6 down) or Chef View's edge arrows;
  - if vanilla's pieces can't be found, the IMGUI row is drawn at the same place, scaled to a 720-high reference screen (before, it was 72 px slots at the very top, unscaled).
- **Chef View.** The row stands down while this machine's Chef View ticket rail is on screen (first person live, HUD visible, rail on). Chef View raises the AppDomain slot `ModCommon.Hud.HudFlags.FirstPersonRail` with the frame number every frame the rail is up; the row reads it in `LateUpdate` / `OnGUI` (up for that frame and the next). Neither mod references the other. Peeking, the overhead view or the rail switched off bring the row back. The wall screens are not affected.
- Test hook: `AdvancedRestaurantMechanics.OrderDisplay.OrderDisplayHudReport.Report` (`Look` native/fallback/none, `RowShown`, `StoodDownForChefView`, `Slots`).
- The wall screen itself shows the most pressing order (the HUD's first entry): its dish icon with `xN` under it, or the dish name if the icon couldn't be rendered. Blank when nothing is owed. Every display shows the same entry, whoever is in the room.
- Icons are snapshots of the dish built like vanilla's order bubble, framed to the dish's own size. Each new variant logs `[ARM] Order Display: icon for ...` with its renderers, size and how much of the image was drawn.
- Piecemeal dishes (e.g. Sundae) lose parts from the order as each part is served, so their icon and variant change as they're served, like the bubble.
- Each client draws its own HUD. The host sends the tally and the IDs of players in covered rooms as a string (`OrderTallyWire`, see [Multiplayer sync](#multiplayer-sync)), and a client shows it if one of its local players is in the list.

## Multiplayer sync

Mod `IViewData` types don't reach remote clients: the game's MessagePack union formatter is pre-generated and writes nil for any type it doesn't know (see [GAME_INTERNALS.md](GAME_INTERNALS.md#views-getting-host-data-to-every-client)). Before this was found, the Time Machine placard and animations, the Order Display and the desk lights / customer shading worked only on the host. Everything ARM shows now travels as a string in vanilla `AchievementDistributionView.ViewData.Achievement`, the same carrier as RollingRivals' HUD and AutomationPhase2's picker:

- **Order Display**: `UpdateOrderDisplayHud` sends `OrderTallyWire` (`ARMOD1`: viewers, then one `I;item;count;components` record per entry) to the KitchenLib HUD view.
- **Everything per entity** (`src/Sync/ArmSync.cs`): `SendArmSync` sends `ArmSyncWire` (`ARMS1`: `T;view:closed:fee` per Time Machine, `D;view:off` per AI desk, `S;view,...` shaded customers) to a second KitchenLib singleton view (`CArmSync`). Keys are the entities' `CLinkedView` identifiers. On every machine `ArmSyncView` looks each one up in `EntityViewManager.EntityViews` (as ChefView does) and calls `TimeMachineView.Apply`, `AIBookingDeskLights.SetOff` or `CustomerShade.Shade` on that view's GameObject.
- Both are rebuilt on the host, sent on change and again once a second (late views catch up); `ArmSyncView` also re-applies its last state twice a second for views created after it arrived.

Test in co-op: as a non-host client, the placard should show the fee, the door should close with the purple/green glow and the bar on use, and the Order Display row and wall screen should match the host's.

## Building

The mod's id and version live in `mod.json` and are stamped into the DLL at build time (product version `X.Y.Z+dev.<commit>`; see [../Directory.Build.targets](../../Directory.Build.targets)). Record user-visible changes in [CHANGELOG.md](../CHANGELOG.md) under `[Unreleased]`.

Same as the other mods, in Docker through the shared [../build-mod.sh](../../build-mod.sh):

```bash
cp env/.env.template env/.env   # then edit paths if your Steam library differs
./build.sh                      # -> bin/AdvancedRestaurantMechanics.dll
./build.sh deploy               # build and copy to <PLATEUP_DIR>/Mods/AdvancedRestaurantMechanics/
```

Needs **KitchenLib** and **Harmony** subscribed at runtime.

## Testing in game

Deploy with [../DevTools](../../DevTools/), start a run, spawn "Time Machine" from **Dev Tools**, and place it. During service, press Act on it with at least 250 money (the desk placard should show 250). The door should close and a 10 second bar (clock icon) run; the day should then restart. Pressing Act again during the bar should reopen the door and cancel. Then `Player.log` should show `[ARM] Charged Time Machine fee 250`, and the money should be 250 below the start-of-day amount.

AI Booking Desk: spawn and place it, then start the day. A group should spawn at once and walk up grey, with a phone ring and a `+(3 + day/2)` money popup over the desk. When it reaches the queue, `Player.log` should show `[ARM] Charged AI Booking Desk fee`. Another group should be booked as soon as the queue empties. Toggle: in prep, tap Act rotates the desk; hold Act darkens the eyes (off) with a sound, hold again relights them. During service, tap does nothing; hold switches it off (no new grey groups after the current one) and back on (booking resumes once the queue is empty). With it off, a day should bring no grey groups and no ring or bonus. Save, reload and check it's still off; check a second client sees the same eyes.

Order Display: place it in the dining room and stand there during service. Once a table has ordered, its dishes should appear at the top of the screen. Walk into the kitchen (another room) and the HUD should hide. In co-op, check that each player only sees it while standing in the room.

## Layout

- [src/Mod.cs](../src/Mod.cs): KitchenLib entry point.
- [src/ARMFeatures.cs](../src/ARMFeatures.cs): feature list, run lock, and concrete ModCommon systems and menu.
- [src/TimeMachine/](../src/TimeMachine/): the appliance, the use interaction, the post-reload charge, and the ledger file.
- [src/BookingDesk/](../src/BookingDesk/): the AI Booking Desk, booking, fee charging, the on/off toggle, and the client-side light and grey-shading components.
- [src/OrderDisplay/](../src/OrderDisplay/): the Order Display, the host tally view system, its string wire format, and the client HUD view (vanilla UI pieces, IMGUI fallback); `OrderDisplayHudReport` (test hook).
- [src/Sync/](../src/Sync/): the host-to-client sync view for per-entity state (Time Machine, AI desk lights, customer shading).
