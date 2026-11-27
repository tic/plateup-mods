# PlateUp! Mod Roadmap

The plan for a collection of PlateUp! mods built on KitchenLib. Each mod has a theme. Inside a mod, every feature can be switched on or off by itself, so players pick only the mechanics they want.

| Mod | Folder | Theme |
| --- | --- | --- |
| Automation: Phase 2 (AP2) | `mods/AutomationPhase2/` | Takes the vanilla automation ideas further |
| Advanced Restaurant Mechanics (ARM) | `mods/AdvancedRestaurantMechanics/` | New systems for running the restaurant |
| Restaurants of Texas (RoT) | `mods/RestaurantsOfTexas/` | Everything bigger: more players, bigger restaurants |
| Food Truck Frenzy (working name) | `mods/FoodTruckFrenzy/` | PvP food trucks. Needs RoT for more than 4 players |
| Chef's Eye View (CEV, working name) | `mods/ChefsEyeView/` | Client-only first-person camera during service, with a ticket-rail HUD. Standalone, works with any of the others (see [FIRST_PERSON_PROPOSAL.md](FIRST_PERSON_PROPOSAL.md)) |
| ModCommon | `mods/ModCommon/` | Shared source compiled into each mod. You don't install it on its own |
| DevTools | `mods/DevTools/` | Unchanged. Testing aid |
| TestHarness | `mods/TestHarness/` | Test-only: lets a script launch the game, drive it and check results (see [TEST_HARNESS_PROPOSAL.md](TEST_HARNESS_PROPOSAL.md)). Never released |

`mods/PlateReturn/` has moved into AP2 and been deleted. It was never released, so we don't need to keep old saves working.

Every mod stays outside the conductor, like the existing mods.

## Status (2026-11-24)

"Tested" means the user played it in game. Items marked "fix untested" were changed after the last play session.

| Item | Status |
| --- | --- |
| ModCommon: feature toggles, run lock, shop filter, "<Mod> Features" menu (main and pause menu), coverage helper | Built, works in game |
| AP2: Plate Return (moved in from `mods/PlateReturn/`) | Built |
| AP2: grabbers take trash bags out of bins | Built, not checked in game |
| AP2: grabber editing in prep: **tap Act = vanilla rotate, hold Act (0.4 s) = edit** (rotating grabber output cycle; smart grabber picker) | Tested; hold-Act and Clear filter fix untested |
| AP2: smart grabber picker (native pause-menu menu, controller support, client picks sent to host via vanilla message types) | Tested by user, works |
| AP2: Fume Hood (ceiling layer) | Built, not checked in game |
| AP2: Grease Trap (adjacent appliances make no mess; metal vat model at counter height, counter collider) | Tested; height fix untested |
| AP2: Garbage Disposal, pre-wash, Food Scraps (blob model with flies) | Tested; latest fix (plain dirty plates wash again: `Plate - Dirty` was wrongly mapped as a leftover) untested |
| ARM: Time Machine (desk + microwave + flux capacitor; Act starts a 10 s countdown, Act again cancels; practice mode = dry run; clock-icon burn-style bar; purple/green interior glow; price placard on desk front) | Tested; 10 s / clock icon / bigger placard untested |
| ARM: AI Booking Desk (vanilla desk model + fax + robot head; vanilla ring and call-in bonus; hold Act to switch on/off in prep and service, saved, dark eyes when off) | Tested; on/off in service untested |
| ARM: Order Display (wall-mounted screen; HUD tally for players in its room; screen shows the most pressing order) | Tested, still buggy: icons and grouping now right, count was stale; latest fix (match vanilla bubble rules, detailed tally log) untested |
| RoT: 8 players, bunk beds (5th–8th player converts bedrooms), customer curve, run-locked limit | Built; bunk bed posts fix untested |
| RoT: Follow camera (system-driven), bird's-eye on F6 / gamepad Select (rebindable), "RoT Camera → Follow zoom" preference | Follow tested working; zoom setting, Select binding, distance-based bird's-eye untested |
| RoT: XL restaurants (Act on an HQ map pedestal toggles XL; seeded runs: enter seed then toggle), More blueprints, extended ground | Tested; ground extension worked |
| DevTools: give money, dummy players (add/remove in HQ and runs, unique colours) | Built; dummies not yet checked in game |
| Food Truck Frenzy | Foundations (match record, rep, no cards, recipe pool, dev match toggle). Lobby (M1) in progress: HQ loading-bay roll-up shutter opens into a fenced parking lot along the HQ's full west wall, with bays, arrows and a foliage strip; rolled-up shutter look. Tested: lot works; resized lot, rolled shutter and the ready-area fix untested. Milestones in `mods/FoodTruckFrenzy/docs/RESEARCH.md` |

Where the code differs from this plan:

- The pause menu has one "<Mod> Features" page per mod (under Mod Preferences) rather than a single panel grouped by mod.
- The Time Machine caps its fee at the money on hand after the reload, because the start-of-day money can be lower than the money held when it was used.

### Handoff notes for the next agent (session ending 2026-11-24)

**Working practice**
- The user tests in game and reports with screenshots; each round goes: diagnose → fix (often via subagents, one per mod folder) → `build.sh deploy` → user tests.
- Build only through each mod's `build.sh` (Docker). `./build.sh deploy` copies to `<PLATEUP_DIR>/Mods/<Mod>/`. The committed `mods/*/bin/*.dll` are the latest builds and match what's deployed.
- Read `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\Player.log` first when the user reports a bug. Every mod logs with a `[AP2]`/`[ARM]`/`[RoT]`/`[FTF]` prefix, and recent fixes added diagnostic lines on purpose.
- Decompiled game sources were kept in a session scratchpad, which won't survive. Re-decompile `PlateUp_Data/Managed/*.dll` (plus KitchenLib) with ILSpy in Docker when needed.
- Nothing from this session is committed yet. Commit only when the user asks.

**Lessons that cost time (also in each mod's `docs/GAME_INTERNALS.md`)**
- Modded `IViewData`/`IResponseData` types don't cross the network (AOT MessagePack formatters only know vanilla types). Piggyback on vanilla types (AP2 picker uses `AchievementDistributionView.ViewData` and `NameplateView.ResponseData`).
- Component values such as `CAppliance.Layer` and `CDisplayDuration` are baked onto entities at creation and saved. After changing an appliance's properties, add a fixer system for existing entities (Order Display and Time Machine have one).
- `CTakesDuration` restarts every frame unless `IsLocked`. Lock it in the `DurationLocks` group.
- `IsPossible` controls both highlight and Act. Put soft conditions such as money in `Perform`.
- TextMeshPro fonts aren't ready when KitchenLib builds prefabs. Set fonts lazily (`TimeMachine.TextLabel`, shared with Order Display) or loading fails with a GDO error.
- MonoBehaviours created in `OnPostActivate` don't get updated. Drive per-frame logic from an ECS system (RoT follow camera).
- Piecemeal dishes (Sundae) draw only their first component in order: never sort component lists used for rendering. Group orders by `COriginalOrderBeforePiecemeal`.
- The HQ's "GarageDoor" layout feature is the small glass Garage→Workshop door. The roll-up shutter is part of `LoadingBayDecorations`.

**Open items / next steps**
1. Order Display count: confirm it now matches the bubbles. If not, use the per-entry details in the `[ARM] Order Display tally` log line.
2. RoT: check gamepad Select for bird's-eye (the user saw advanced build mode, probably from an accidental Ping hold), the bird's-eye framing on XL, and the Follow zoom preference. Possible follow-up: clamp the follow camera to the restaurant bounds (not done).
3. FTF: check the resized lot, foliage, rolled-up shutter, and that the loading-bay ready fill works again. Next milestones: ready pad and save list in the lot, then the serving hatch and per-truck queues (see RESEARCH.md).
4. Unanswered design questions: ARM (Order Display sort rule is "lowest patience first", which is the roadmap's proposal and not yet confirmed) and AP2 (cheese under Raw and Toppings was decided as both).
5. Check in game the things never seen: Fume Hood on the ceiling layer, grabbers emptying bins, DevTools dummy players.

---

## Shared rules (ModCommon)

- **Feature toggles.** Each feature has a KitchenLib option. In multiplayer the host's settings apply. The settings are **locked when a run starts**, so changing them during a run does nothing until the next run.
- **What's on for this run.** The pause menu gets a **"Mod Features"** panel. It lists the features locked in for the current run, grouped by mod.
- **Disabled features.** A feature that's turned off stops appearing in the shop and stops running. Copies you already own stay put, but they do nothing.
- **Balance.** Features that only change the interface (grabber editing, Order Display) can be pure quality-of-life. Anything that makes a run easier needs a cost or downside on the same scale vanilla uses.
- **Shared helpers.** One piece of code works out what an appliance covers, whether that's the appliances next to it, the tile it sits on, or the sinks next to it. The fume hood, grease trap and disposal all use it.

---

## Automation: Phase 2 (AP2)

### Garbage Disposal and pre-wash

**Appliance:** Garbage Disposal. Its own blueprint, uncommon, medium price. It goes on a tile next to a sink.

**Pre-wash phase.** Every sink except the dishwasher gets a pre-wash phase for plates that still have leftovers. That covers the wash basin, sink, soaking sink and power sink.

- Pre-wash runs **before** the normal wash, and only if the sink holds at least one leftover plate.
- It takes **half** as long as the normal wash phase would.
- It scales with the number of **leftover plates** in the same way the wash phase scales with plate count. If washing doesn't scale with plate count, pre-wash doesn't either. *Research: how the wash basin's time scales with plate count. Record the answer in `docs/GAME_INTERNALS.md`.*
- The soaking sink runs pre-wash by itself, the same way it soaks.
- **The dishwasher doesn't change.** It keeps dealing with leftover plates exactly as it does in vanilla.

**Output.** When pre-wash finishes, each leftover becomes one **Food Scraps** item in a disposal next to the sink.

- With several disposals next to the sink, each scrap goes into the **first one with room**, checked clockwise starting from up (up, right, down, left).
- **No disposal next to the sink:** you can still put the leftover plate in, but it can't be washed. Players and grabbers can take it back out, so a sink fed by conveyors doesn't jam for good.
- **Disposal full:** pre-wash still climbs to 100%, then waits there. Scraps move out **one at a time** as space opens. When the last scrap is out, the normal wash starts.
  - Example: a wash basin holds 4 plates and 2 have leftovers. The only disposal has 1 free slot. At 100% one scrap goes in and the basin waits. Once the disposal is emptied, the second scrap goes in and the wash continues.

**Disposal storage.**
- It holds **4** Food Scraps, shown as a visible stack.
- It **only accepts Food Scraps**, whether they come from a sink, a player or a grabber.
- Players take the top scrap with Grab. Grabbers pull scraps out as from any other holder.

### Food Scraps (item)

- A normal item you can hold. It can sit on counters and conveyors.
- It can go into **any bin**, including the compactor, where it adds one layer. That matches dumping leftovers into a bin by hand in vanilla.
- It can't be served, combined with anything, or put on a plate.
- The intended automation chain: sink → disposal → grabber → conveyor → grabber → bin.

### Grabbers take trash bags out of bins

- Grabbers can pull a trash bag out of a **full** bin.
- This works only on bins that make bags. The compactor bin doesn't make bags, so it isn't included. Check whether a bin makes bags rather than listing bins by name, so modded bins work automatically.
- This has its own toggle, separate from the disposal.

### Editing grabbers in build mode

During prep, before the day starts, and not only in practice mode:

- **Rotating grabber:** press Act to cycle which way it outputs.
- **Smart grabber:** press Act to open a picker with
  - tabs: **All | Raw | Ingredients | Meals | Toppings | Other**
  - a search box
  - a **"Show items not in scenario"** checkbox
  - items that come from every item available in the run. *Research: how to sort items into the tabs from GameData. Anything that doesn't fit goes under Other.*
- Picking a grabber up stays on Grab. Any player can edit grabbers, not only the host.

### Plate Return

Moved in from `mods/PlateReturn/` with its behavior unchanged. See `mods/AutomationPhase2/README.md` and `mods/AutomationPhase2/docs/GAME_INTERNALS.md`.

### Fume Hood

- Its own entity, placed **on top of** an existing appliance on the **ceiling layer**, so it shares the tile with that appliance (and with a floor protector).
- The appliance underneath **never catches fire**.
- You can pick it up and move it in build mode.
- Uncommon, medium price.

### Grease Trap

- Its own entity, placed next to other appliances.
- **Every adjacent appliance** (up, right, down, left, not through walls) **makes no mess**. This reverses Q29, which had narrowed it to the one appliance it faces.
- It has no downside apart from costing a tile. Low price.

### Cut

- **Scraping leftovers on the portioner:** cut. Vanilla already lets you dump leftovers into a bin by hand, and the disposal is the automated way to do it.

---

## Advanced Restaurant Mechanics (ARM)

### Time Machine

- A rare blueprint that costs **1000** to build.
- Use it **during service** to restart the day from the start-of-day autosave.
- The fee works like blueprint rerolls. It starts at **250** and goes up by **250** each time you use it. The increase **lasts for the whole run**.
- The reload restores the autosave, so the fee and the use count have to be **stored outside the autosave**. The fee is charged **after** the reload.
- You can't use it if you can't pay the fee.
- Implementation starting point: DevTools' restart day (`CRestartDayEvent`, see `mods/DevTools/README.md`).

### AI Booking Desk

- A **desk variant**. It can show up as a free blueprint in the shop like the other desk upgrades, or you can research it from any desk.
- It books customers automatically to keep about **one group waiting** outside.
- Customers it books have **15% less patience**, and they're **shaded gray** over their normal color.
- **Fee:** `ceil(day / 5)` coins for **each customer**, not each group, charged when the group **arrives**. Day 1 costs 1 coin per customer and day 6 costs 2.
- If you can't afford the fee, it stops booking.

### Order Display

- An appliance that covers the room it's placed in. Uncommon, medium price.
- Any player standing in that room sees a HUD along the top of the screen with a **global tally** of every order that has been placed: one meal icon per dish, with a count badge. Groups still deciding what to order don't appear.
- Orders are **not grouped by table**. Not knowing which table wants what is the downside of the display.
- Each meal's place in the tally comes from the lowest patience among the groups waiting for it, **lowest first, from left to right**. *(Proposed, to be confirmed.)*
- How many meals show depends on the width of the screen.
- The HUD only appears for players in that room. Leaving the room hides it. In co-op each player sees their own view.

---

## Restaurants of Texas (RoT)

Theme: **everything bigger.** Each of the following has its own toggle.

### 8 players

- Raises the player limit from 4 to **8**.
- Customer numbers keep rising past 4 players by **continuing the vanilla per-player curve**.
- Players **keep choosing their own color in the lobby**. The mod doesn't assign colors, because that would be confusing.
- *Research spike first:* find out what limits the lobby, HQ, spawning, join UI and networking. Report back before building it fully.
- **Decided: bunk beds.** The HQ has 4 bedrooms. The 5th player turns bedroom 1's bed into a **bunk bed** that holds 2 players, the 6th converts bedroom 2, and so on through the 8th. A bunk goes back to a normal bed when its second player leaves.
- **Decided: the 8-player limit is locked at run start**, like the other toggles (ModCommon run lock). In the HQ, before a run exists, the host's preference applies.

### XL restaurants

- **XL versions** of every vanilla layout shape show up on the HQ map table next to the vanilla layouts, so you choose one per run.
- An XL layout is **twice as long and twice as wide** as the vanilla layout.
- A bigger restaurant doesn't bring extra customers. Only player count does that.
- **Decided: XL layouts are offered whatever the player count**, as additional choices. As built, every map on the table can be switched between vanilla and XL by pressing Act at its pedestal.
- **Decided: seeded runs can be XL, deterministically.** A seed alone gives the vanilla map. Pressing Act on the seeded map switches it to XL, and seed + XL always gives the same restaurant. Seeds can't carry a flag, because every 8-character seed is already a valid vanilla seed. See `mods/RestaurantsOfTexas/docs/GAME_INTERNALS.md`.

### More blueprints

- In XL restaurants you get **one extra blueprint** in each planning phase.
- **Decided: appliances only, not decor days.** Built by postfixing `DifficultyHelpers.TotalShopCount`, which decoration days don't use, rather than a `CRemovesShopBlueprint` entity, which would add decor shops too.

### Follow camera

The fixed vanilla camera can't fit an XL restaurant, so a follow camera replaces it.

- **Online:** each player's screen follows that player.
- **Several local players on one screen:** the camera follows the **midpoint** of the local players and **zooms in as far as it can** while keeping all of them on screen. It zooms out as they spread apart, and stops zooming out once the whole restaurant fits.
- **Bird's-eye toggle:** a button switches between the follow camera and a fixed view of the whole restaurant.
- **Decided: the toggle is a rebindable game control.** The game's own rebinding works for a modded action, so it defaults to F6 on keyboard and right stick click on a controller, and each profile can rebind it under Controls.

### Deferred "bigger" ideas

Bigger customer groups, bigger tables, longer days. Not part of v1.

---

## Food Truck Frenzy (PvP) — working name

> **Superseded (2026-11-24).** The current FTF design and milestones are in [../mods/FoodTruckFrenzy/docs/ROADMAP.md](../mods/FoodTruckFrenzy/docs/ROADMAP.md). Where this section disagrees with that file, that file wins.

Folder: `mods/FoodTruckFrenzy/`. This is a separate mod and a separate way to play. It runs **2–4 food trucks**, each crewed by a team of **1 or 2 players**. **Every team is the same size.** Running more than 4 players requires **RoT** to be installed.

Status: research done and the design questions are **decided** (Q-A to Q-M, recorded under "Decisions" in `mods/FoodTruckFrenzy/docs/RESEARCH.md`). Foundations built, not tested in game: match and truck state, reputation rules, walk-away rules, match end, no cards, to-go serving (data side), recipe pool. The milestone plan (M0–M9) is in the same file.

### Lobby and starting a match

- FTF matches are launched from a **dedicated area outside the HQ**, which also holds the **FTF save browser**. FTF saves are kept apart from normal saves and can be reloaded. Readiness is signalled by **standing in a marked area**, like starting a run inside HQ. *Research: separate saves (R2).*
- That area is the **parking lot**: with FTF active, the HQ **garage door is rolled up**, and walking out through it takes players to the lot, the FTF lobby (launch, ready-up, save browser). Walking back in returns to HQ. The garage space itself is not reused. Approach (option A, approved): the lot is an extra room appended to the HQ floorplan at load time, just outside the garage door, so players walk out and back in with no scene change (`RESEARCH.md` section 1b). **Door rule:** if the host has FTF installed, the garage door is open for everyone; clients follow the host's floorplan, there is no per-player toggle. The lot is asphalt with painted parking bays, lane arrows and an edge line, bordered by a chain-link fence that blocks movement, and the camera widens to follow players into it. Built, not yet checked in game. The ready pad and the FTF save list in the lot come later (M5/M7, M8).
- The lot holds **4 parked trucks**.
- A **recipe table** in the lot offers **vanilla main-course** recipes of **3 stars or fewer** (no seasonal or modded dishes). Each team brings one recipe to its truck. **No two trucks can have the same recipe.**
- The match starts once players stand **evenly split** across the starting zones in front of the trucks.
- Each truck comes **set up for its recipe** (the dish's vanilla starting items plus a basic kit: counter, hob, bin), and the team can change that setup.
- Before the match the host chooses the **setup timer**: 1, 2, 3 or 5 minutes, with 2 minutes as the default. Every day uses the same length.

### The truck

- Each truck has a **3×5** area to cook in.
- Customers **always come alone** and are plain customers (no cats or event customers). The customer at the front of a truck's line is "seated" for game mechanics only: they stand at the side of the truck.
- Food is passed **straight out the window**. Everything is to-go: **to-go containers replace plates**, and there is **no dishwashing at all**. A customer who gets their food leaves at once and the next one steps up.
- Some things are **removed** completely: tech that doesn't apply here and anything that gets "placed at a table". **All automation and appliances stay**: they have to fit in the truck, which balances them. *Research: list every vanilla appliance and mark which ones are removed.*
- **Decorations** become **truck paint jobs and exterior decorations**. Since the vanilla decoration cards are gone, decor now changes how **approachable** a truck is and how **patient its waiting customers** are.

### How a match runs

- A match lasts **several days**. Each day goes: timed setup → a **3-second countdown** (which starts when the timer ends or when every team is ready) → service.
- **No cards for now.** Cards are removed from the mode. Ideas for bringing them back (per-truck cards, some issued globally, a heavily edited list) are notes under "Future: cards" in `mods/FoodTruckFrenzy/docs/RESEARCH.md`. Main courses only.
- **Money and shop:** each truck has its own money and its own blueprint shop, drawn from the reduced PvP tech pool.
- **Customers:** they arrive in the parking lot and choose a truck **weighted by approachability (decor) and how long each line is**. The number of customers each day is a **base rate per truck × the number of trucks still running**.

### Reputation and elimination

- Reputation works as the team's **health bar**. It starts at **100** and **can't go above 100**.
- Every customer who gets served adds **+1**. If a customer waits too long they **walk away to an opponent's truck**, and your truck loses **−10**. The second truck gives them a fresh patience bar; if they run out of patience there too, that truck loses **−5** and the customer leaves, even if more trucks remain. You aren't knocked out immediately.
- A team whose reputation reaches **0 is eliminated**. Its players **spectate** with the bird's-eye camera and can move freely between trucks.
- The **last truck still running wins**. The match ends **immediately** when one truck is left, even mid-day.
- Teams see each other's **reputation and queue lengths**, but not money.
- All of these numbers can be changed in a config file.

### Platform

- **Online first.** Couch co-op isn't supported because every player shares one screen, so everyone could see what the other trucks are doing.

### Deferred

- **Messing with other trucks:** walking over to an opponent's truck to interfere with it, so a team of two can have one chef and one saboteur. Not designed yet.

---

## Open research (record findings in the relevant mod's `docs/`)

1. How the wash basin's wash time scales with plate count, and how each sink and dishwasher deals with leftover plates.
2. How to sort GameData items into the grabber picker's tabs.
3. Storing data that survives an autosave reload (Time Machine fee and use count).
4. How to change customer colors and patience for each group (AI Booking Desk).
5. Player-count limits across lobby, HQ, networking and UI (RoT).
6. Making layouts larger and adding them to the HQ map table (RoT).
7. Replacing the vanilla camera (RoT).
8. Food Truck Frenzy: going from the lobby to the parking lot, the truck layout, to-go containers, serving through the window, dealing cards to each truck, and which vanilla tech is removed.
