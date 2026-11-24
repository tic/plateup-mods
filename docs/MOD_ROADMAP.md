# PlateUp! Mod Roadmap

The plan for a collection of PlateUp! mods built on KitchenLib. Each mod has a theme. Inside a mod, every feature can be switched on or off by itself, so players pick only the mechanics they want.

| Mod | Folder | Theme |
| --- | --- | --- |
| Automation: Phase 2 (AP2) | `mods/AutomationPhase2/` | Takes the vanilla automation ideas further |
| Advanced Restaurant Mechanics (ARM) | `mods/AdvancedRestaurantMechanics/` | New systems for running the restaurant |
| Restaurants of Texas (RoT) | `mods/RestaurantsOfTexas/` | Everything bigger: more players, bigger restaurants |
| Food Truck Frenzy (working name) | `mods/FoodTruckFrenzy/` | PvP food trucks. Needs RoT for more than 4 players |
| ModCommon | `mods/ModCommon/` | Shared source compiled into each mod. You don't install it on its own |
| DevTools | `mods/DevTools/` | Unchanged. Testing aid |

`mods/PlateReturn/` moves into AP2 and is then deleted. It was never released, so we don't need to keep old saves working.

Every mod stays outside the conductor, like the existing mods.

---

## Shared rules (ModCommon)

- **Feature toggles.** Each feature has a KitchenLib option. In multiplayer the host's settings apply. The settings are **locked when a run starts**, so changing them during a run does nothing until the next run.
- **What's on for this run.** The pause menu gets a **"Mod Features"** panel. It lists the features locked in for the current run, grouped by mod.
- **Disabled features.** A feature that's turned off stops appearing in the shop and stops running. Copies you already own stay put, but they do nothing.
- **Balance.** Features that only change the interface (grabber editing, Order Display) can be pure quality-of-life. Anything that makes a run easier needs a cost or downside on the same scale vanilla uses.
- **Shared helpers.** One piece of code works out what an appliance covers, whether that's the appliance it faces, the tile it sits on, or the sinks next to it. The fume hood, grease trap and disposal all use it.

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

Moved in from `mods/PlateReturn/` with its behavior unchanged. See that folder's README and `docs/GAME_INTERNALS.md`, which move into AP2's `docs/`.

### Fume Hood

- Its own entity, placed **on top of** an existing appliance, the same way the floor protector is placed.
- The appliance underneath **never catches fire**.
- You can pick it up and move it in build mode.
- Uncommon, medium price.

### Grease Trap

- Its own entity, placed next to the appliance it **faces**.
- The appliance it faces **makes no mess**.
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

### XL restaurants

- **XL versions** of every vanilla layout shape show up on the HQ map table next to the vanilla layouts, so you choose one per run.
- An XL layout is **twice as long and twice as wide** as the vanilla layout.
- A bigger restaurant doesn't bring extra customers. Only player count does that.

### More blueprints

- In XL restaurants you get **one extra blueprint** in each planning phase.

### Follow camera

The fixed vanilla camera can't fit an XL restaurant, so a follow camera replaces it.

- **Online:** each player's screen follows that player.
- **Several local players on one screen:** the camera follows the **midpoint** of the local players and **zooms in as far as it can** while keeping all of them on screen. It zooms out as they spread apart, and stops zooming out once the whole restaurant fits.
- **Bird's-eye toggle:** a button switches between the follow camera and a fixed view of the whole restaurant.

### Deferred "bigger" ideas

Bigger customer groups, bigger tables, longer days. Not part of v1.

---

## Food Truck Frenzy (PvP) — working name

Folder: `mods/FoodTruckFrenzy/`. This is a separate mod and a separate way to play. It runs **2–4 food trucks**, each crewed by a team of **1 or 2 players**. **Every team is the same size.** Running more than 4 players requires **RoT** to be installed.

### Lobby and starting a match

- The loading bay door in the HQ lobby opens onto a **parking lot** with **4 parked trucks**.
- A **recipe table** in the lot offers recipes of **3 stars or fewer**. Each team brings one recipe to its truck. **No two trucks can have the same recipe.**
- The match starts once players stand **evenly split** across the starting zones in front of the trucks.
- Each truck comes **set up for its recipe**, and the team can change that setup.
- Before the match the host chooses the **setup timer**: 1, 2, 3 or 5 minutes, with 2 minutes as the default. Every day uses the same length.

### The truck

- Each truck has a **3×5** area to cook in.
- Customers **always come alone**, and a truck seats only **1** customer at a time.
- Food is passed **straight out the window**. Everything is to-go: **to-go containers replace plates**, and there is **no dishwashing at all**.
- Some things are **removed** completely: tech that doesn't apply here, anything that gets "placed at a table", and some automation tools. *Research: list every vanilla appliance and card and mark which ones are kept.*
- **Decorations** become **truck paint jobs and exterior decorations**. Since the vanilla decoration cards are gone, decor now changes how **approachable** a truck is and how **patient its waiting customers** are.

### How a match runs

- A match lasts **several days**. Each day goes: timed setup → a **3-second countdown** (which starts when the timer ends or when every team is ready) → service.
- **Cards:**
  - **Dish cards are per truck.** At the end of each day, each team picks from 2 cards drawn from its own recipe's pool.
  - **Difficulty cards are shared.** On a fixed schedule (for example every 3 days), one difficulty card applies to **every** truck automatically.
  - Deferred idea: each truck picks its own difficulty card, and harder cards pay more.
- **Money and shop:** each truck has its own money and its own blueprint shop, drawn from the reduced PvP tech pool.
- **Customers:** they arrive in the parking lot and choose a truck **weighted by approachability (decor) and how long each line is**. The number of customers each day is a **base rate per truck × the number of trucks still running**.

### Reputation and elimination

- Reputation works as the team's **health bar**. It starts at **100** and **can't go above 100**.
- Every customer who gets served adds **+1**. If a customer waits too long they **walk away to an opponent's truck**, and your truck loses **−10**. You aren't knocked out immediately.
- A team whose reputation reaches **0 is eliminated**. Its players **spectate** with the bird's-eye camera and can move freely between trucks.
- The **last truck still running wins**.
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
