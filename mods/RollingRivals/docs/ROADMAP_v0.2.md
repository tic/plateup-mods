# Rolling Rivals: v0.2 roadmap

Written 2026-11-30, after the first playtest and the design session that followed. The questions and answers are in [ROADMAP_GRILLING.md](ROADMAP_GRILLING.md), under "v0.2 session".

This file changes the v0.1 design in [ROADMAP.md](ROADMAP.md). **Where they disagree, this file wins.** Anything not mentioned here stays as ROADMAP.md describes it.

Every number below is a config value in `RrConfig` unless noted.

## Milestones

Each milestone is tested in game before the next one starts. They run in this order.

| Milestone | Contents | Done when |
| --- | --- | --- |
| **v0.2-C** Serving fixes | To-go containers can be returned; every dish served in a to-go box | Toast and steak come out boxed; an empty box goes back into its dispenser |
| **v0.2-A** Economy and shop | Payment ×5, 5 letters locked to their truck, more upgrades, a wider pool, plate items removed, to-go stack in the pool, reroll +1, a starting cabinet and research desk | A truck can afford automation by mid-match; letters are varied and only the owners can take them |
| **v0.2-B** Match flow and pressure | Vanilla ready flow, ready pads removed, +15% volume, the sudden-death curves, sudden-death redistribution, line counter fix | A sudden death always ends; a full match runs with vanilla readying |
| **v0.2-D** World | Shared dumpster, map dressing, HQ gate, back door, reroll sign moved | The lot looks finished and garbage has somewhere to go |

## v0.2-C: Serving fixes

- **Returning to-go containers.** An empty to-go box or tray can be put back into its dispenser, the same way plates go back on a stack. Containers holding food can't.
- **Every dish in a to-go box.** Some dishes (toast, steak) are still served on plates. Fix this in general: every dish served in an RR match is drawn as a to-go box, whatever its vanilla plated item is. Don't patch dish by dish.

## v0.2-A: Economy and shop

### Money

- Customer payments are **×5** (`paymentMultiplier = 5`). The match is short, and teams need the money to automate.
- Starting money, blueprint prices and the reroll base cost stay at vanilla.

### Blueprint letters

- **5 letters per truck per night** (was 3), on its apron.
- **Locked to their truck.** Only that truck's crew can buy its letters, and only that crew can open or place the parcel once it's bought. Other teams can't buy or steal them.
- **Upgraded versions.** Each letter has a **50%** chance (`upgradeChance`) of being the upgraded version of its appliance, where one exists.
- **A wider pool.** The pool is every appliance not on the removal list, with vanilla's day and card gating ignored. In the playtest we kept getting the same low-level letters. Duplicates are allowed.

### Removal list changes

- **Removed:** everything to do with plates (plates, plate stacks, dish racks), the sink upgrades (Soaking Sink, Power Sink, Dish Washer) and anything else that only handles plates. There are no plates to wash.
- **Kept:** the plain Sink, for pans and pots.
- **Added:** the to-go container stack, as a buyable letter. It's an extra dispenser on top of the one each truck starts with.

### Reroll

- The cost starts at vanilla's base and rises by **+1 coin per reroll**.
- It's tracked per truck and **never resets** during a match. This replaces the steeper vanilla climb.

### Starting kit

- Every truck starts with a **Blueprint Cabinet** and a **Research Desk**, both placed on its apron.

## v0.2-B: Match flow and pressure

### Starting the day

The ready pads are removed. Setup ends with **vanilla's ready flow**:

- each player presses the ready button and gets a checkmark;
- once every player is ready, the ready meter fills above the checkmarks in the upper third of the screen;
- when the meter is full, the 3-2-1 countdown starts the day.

Only players on running trucks count. Eliminated players and spectators are skipped. If the setup timer runs out first, the countdown starts anyway.

The apron's ready-pad tiles become free space.

### Customer volume

- The base customers per truck **and** the daily increase are both **+15%**.
- Patience and the reputation numbers are unchanged.

### Sudden death

Sudden death is meant to force a loss: conditions get worse until serving is impossible. (User request 2026-12-03: the final day ends into an ordinary night, with summary, setup, letters and building; the next service day is sudden death. A truck that loses in sudden death ends on 0 reputation.)

**Spawn interval**

| Time in sudden death | Interval |
| --- | --- |
| Start | The final day's interval |
| 0 to 5 min | Falls linearly to **5 s** |
| 5 to 10 min | Falls linearly to **1 s** |
| After 10 min | Stays at **1 s** until one truck remains |

**Patience** (both bars, as a share of normal)

| Time in sudden death | Patience |
| --- | --- |
| 0 to 5 min | Falls linearly from **100%** to **50%** |
| 5 to 10 min | Falls linearly to **15%** |
| After 10 min | Stays at **15%** |

- The recipe patience bonus still applies on top.
- This replaces the v0.1 "patience step every 30 s".

**Redistribution when a truck is eliminated** (sudden death only)

- When a truck is eliminated, its **whole line moves to the remaining trucks**. That includes the window customer and the customer whose loss eliminated it. Nobody leaves the lot.
- **How the customers are dealt.** Round robin in line order, front first. The trucks are taken in slot order, starting with the one after the eliminated truck, so the customers spread evenly.
- **Where they go.** Each customer joins the back of their new truck's line with fresh patience and keeps their original tint.
- **Further eliminations.** If another truck is then eliminated, the same logic applies again. There's no transfer-once limit in sudden death.
- Reputation is frozen in sudden death, so the −5/−10 split doesn't apply.

**Outside sudden death nothing changes.** On a normal day:

- a lost customer still transfers at **35%**, and the transfer-once limit still applies;
- an eliminated truck's line still leaves the lot.

### Line counter

The HUD's line count for each truck counts only customers **actually in the line**: the ones in a queue place plus the one at the window. Customers still walking to the line aren't counted.

## v0.2-D: World

- **Shared dumpster.**
  - One dumpster takes garbage bags from any truck. It's centred on the far edge of the court, opposite the trucks' hatch side. Check the exact spot against the line layout.
  - Anyone can walk to it, and nothing stops players from going to other trucks. Balance and interference rules are left for later.
- **Map dressing.** The grey lot looks drab. The fix has two parts:
  - an asphalt texture with painted parking lines, and a curb around the lot;
  - non-interactive props (trees, lamp posts, benches, picnic tables) outside the play area.

  Nothing may block paths or affect gameplay.
- **HQ gate.** A closed, purely decorative gate goes into the far fence of the HQ parking lot, opposite the trucks' noses, so the trucks have a way out. This is for the story only; it changes nothing in play.
- **Back door.** Each truck currently has two back doors: a working door entity and a door model that's only for show. Remove the working door and keep the model. The opening must stay walkable so the crew can reach the apron.
- **Reroll sign.** Moves to the outer back corner of each truck's apron, the corner farthest from the court.

## Config changes at a glance

| Setting | v0.1 | v0.2 |
| --- | --- | --- |
| Payment multiplier | 1 | 5 |
| Letters per truck per night | 3 | 5 |
| Letter upgrade chance | vanilla | 50% |
| Day and card gating on the pool | vanilla | off |
| Reroll cost | vanilla climb, per truck | vanilla base, +1 per reroll, never resets |
| Base customers per truck, daily increase | to tune | +15% on both |
| Sudden-death spawn interval | unlimited | final day's → 5 s (5 min) → 1 s (10 min) |
| Sudden-death patience | −step every 30 s | 100% → 50% (5 min) → 15% (10 min) |
| Transfer chance, normal day | 35% | 35% (unchanged) |
| Elimination in sudden death | line leaves | line dealt round robin to the remaining trucks |

## Build status (2026-11-30)

All four milestones are built and compile. None has been tested in game yet. The MechChef scenarios are written but have not been run: `rr-v02-togo`, `rr-v02-economy`, `rr-v02-flow`, `rr-v02-suddendeath` and `rr-v02-world`.

### Decisions made while building

These go beyond the grilling. Each is cheap to change.

- **Letter tiles.** The apron (5×2) can't hold 5 letters, the cabinet, the desk, the reroll sign, the door and a free tile to stand on. Letters only exist at night, so three of them go on the ring behind the apron, with a free ring tile next to each. The apron's back row is now: reroll, cabinet, back stand, desk, and kit tile 10.
- **Players walk freely** (`confinePlayers` 0), so everyone can reach the dumpster. Both the invisible walls and the host's snap-back are behind this setting. The snap-back still places players in their own truck when they first appear.
- **The dumpster** is the vanilla Wheelie Bin. It goes on the court's top row, on the tile nearest the middle that is in no team area and on no line place.
- **The sudden-death interval is per running truck.** "1 customer every 5 s" means each truck gets one every 5 s. If the final day was already faster than 5 s, the first stage holds that rate instead of slowing down.
- **Customer volume** is one `customerVolumePercent` (115) applied to every rate. `baseCustomersPerTruck` is a whole number, so +15% can't go into it directly.
- **Kept in the shop:** the Auto Plater, as an upgrade, because it boxes food for the to-go service, and the to-go stack (vanilla's Plates).
- **Removed from the shop:** the dish rack and the sink upgrades.
- **Toast and steak.** The prefabs couldn't be inspected, so the tray art falls back to children named like a plate whenever no component group holds the plate. Only renderers on those plate-named parts are hidden. Any plated item still without a plate part is logged as `To-go box art: no plate found`.
- **The vanilla back door.** Its parts whose name contains "door" (but not "frame") have their renderers and colliders switched off. If no part matches, the lot view's log line lists the part names.

## Docs to update while building

- [ROADMAP.md](ROADMAP.md): its "Where things stand" table, and a pointer to this file.
- The player README:
  - ready pads become vanilla readying;
  - the dumpster;
  - the starting kit;
  - the sudden-death rules.
