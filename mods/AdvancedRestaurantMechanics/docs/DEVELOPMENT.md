# Advanced Restaurant Mechanics (ARM)

A PlateUp! mod (KitchenLib) that adds new systems for running the restaurant. It's part of the mod collection planned in [../../docs/MOD_ROADMAP.md](../../../docs/MOD_ROADMAP.md). Each feature can be turned on or off under **Options Ã¢â€ â€™ Mod Preferences Ã¢â€ â€™ ARM Features**. Declared in [settings.json](../settings.json). Toggles are locked when a run starts, as in [../AutomationPhase2/](../../AutomationPhase2/docs/DEVELOPMENT.md#feature-toggles).

| Feature | Status |
| --- | --- |
| Time Machine | Built, not yet tested in game |
| AI Booking Desk | Built, not yet tested in game |
| Order Display | Built, not yet tested in game |

Game internals behind these features (schedule, patience, customer colour, views) are in [docs/GAME_INTERNALS.md](GAME_INTERNALS.md).

## Time Machine

- A rare blueprint that costs **1000**.
- Looks like a desk with a small microwave on it and a flux capacitor on top. The microwave starts open.
- Press **Act** on it **during service** to close the microwave and start a **10 second** countdown (progress bar). Press Act again before it ends to cancel: the microwave opens and nothing happens. When the countdown ends, the day restarts from the start-of-day autosave. In practice mode it can be run as a dry run: the countdown plays but at the end the microwave just opens again, with no rewind and no fee. A countdown still going when the day ends is cancelled.
- A large tilted placard (bold black text on white) hanging from the desk's front edge shows the next fee. While the countdown runs the bar uses vanilla's burn style (yellow-to-red flashing with the warning icon, but a clock icon instead of the flame; hidden when idle) and the microwave interior pulses purple and green.
- The fee starts at **250** and rises by **250** with each use, for the whole run. You can't start it if you can't pay the next fee: it still highlights, but Act does nothing and `Player.log` shows `[ARM] Time Machine Act ignored: the next use costs X, the restaurant has Y`. Other rejected presses (feature off for the run, not service or practice) log the reason the same way.
- The fee is charged **after** the reload. The reload brings back the start-of-day money, which can be less than you had when you used it. If so, the charge is capped at what you have, so money never goes below 0.
- The use count and any unpaid fee live outside the save, in `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\ModData\tic.advancedrestaurantmechanics\timemachine.txt`. Each line holds a run ID, the use count and the unpaid fee. The run ID comes from ARM's run lock (`SARMFeatures.RunId`), which is in the save, so it survives the reload.

## AI Booking Desk

- A desk variant. It's sold as a free **Office** upgrade blueprint, and the Research Desk can turn any vanilla desk's blueprint into it.
- While it's placed, during service, it books the next scheduled group whenever no group is walking up or queueing outside. So about one group is always waiting. The group comes from the day's schedule, so the day's total doesn't change. Unlike the vanilla booking desk, it doesn't skip the clock forward.
- Each booking plays the vanilla booking-desk phone ring (`SoundEvent.BookingDeskRing`) and pays the vanilla call-in bonus of `3 + day / 2` coins straight away, with the delivery chime and a money popup over the desk. This copies vanilla `BringNextCustomerAfterDuration`, which pays the bonus when the desk is used rather than tagging the group, so there's no vanilla group component to reuse.
- **On/off switch:** **hold Act** (~0.4 s) on the desk to switch it off or on, in prep or during service. In prep, tap Act still rotates it like any appliance; during service a tap does nothing (the desk only clones the vanilla booking desk's model, not its `CBookingDesk` call-in interaction). Switching off mid-day stops booking at once; groups already booked keep their fee/patience logic. It starts on. The state is saved on the desk (`CAIBookingDeskOff` present = off), so it carries across days and save/reload. Off means no bookings, no fee, no bonus, no ring. The robot's eyes and antenna ball go dark grey when it's off (synced to every client through `AIBookingDeskStateViewData`). Switching plays `ProcessComplete` (on) or `PlayerItemDrop` (off). The hold detection copies AutomationPhase2's `GrabberHoldAct` (`AllowAnyMode` so it sees both the prep Appliances mode and the service Items mode; release is read from the player's `CInputData`, hence the `Controllers.dll` reference). Looking away mid-hold cancels the toggle; the release then counts as a tap.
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
- The wall screen itself shows the most pressing order (the HUD's first entry): its dish icon with `xN` under it, or the dish name if the icon couldn't be rendered. Blank when nothing is owed. Every display shows the same entry, whoever is in the room.
- Icons are snapshots of the dish built like vanilla's order bubble, framed to the dish's own size. Each new variant logs `[ARM] Order Display: icon for ...` with its renderers, size and how much of the image was drawn.
- Piecemeal dishes (e.g. Sundae) lose parts from the order as each part is served, so their icon and variant change as they're served, like the bubble.
- Each client draws its own HUD. The host sends the tally and the IDs of players in covered rooms, and a client shows it if one of its local players is in the list.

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
- [src/BookingDesk/](../src/BookingDesk/): the AI Booking Desk, booking, fee charging, and the grey-shading view data and client subview.
- [src/OrderDisplay/](../src/OrderDisplay/): the Order Display, the host tally view system, and the client IMGUI HUD view.
