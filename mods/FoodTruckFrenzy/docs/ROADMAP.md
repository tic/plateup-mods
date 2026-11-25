# Food Truck Frenzy: roadmap

Written 2026-11-24, after the second design session. "Food Truck Frenzy" (FTF) is still a working name.

This file is the current design and build plan for FTF. Where it disagrees with the FTF section of [../../../docs/MOD_ROADMAP.md](../../../docs/MOD_ROADMAP.md) or with the "Decisions" and "Milestones" sections of [RESEARCH.md](RESEARCH.md), **this file wins**. RESEARCH.md is still the reference for how the game works internally. The reasoning behind each decision, and the options that were turned down, are in [ROADMAP_GRILLING.md](ROADMAP_GRILLING.md).

## The mode in one paragraph

FTF is a PvP mode for PlateUp!. Two to four food trucks, each crewed by one or two players, compete for the same stream of customers. Each truck has a reputation bar that works as its health: serving a customer raises it a little, losing one lowers it a lot. A truck at zero is out. The last truck running wins, or the truck with the highest reputation after the final day.

## Where things stand

Built (in `src/`), with the test state from the last play session:

| Piece | State |
| --- | --- |
| Match record, one truck entity per truck, reputation rules, elimination, match end | Built. Only testable through the dev tab's buttons |
| Vanilla lives suppressed during a match | Built |
| No cards (every card option dropped before the popup) | Built |
| To-go serving, data side (nothing dirty comes back) | Built. No to-go box art |
| Recipe pool (vanilla base dishes, 1 to 3 stars, not seasonal, not modded) | Built. Seasonal list unconfirmed until the dump |
| HQ parking lot: loading-bay shutter rolled up, fenced lot along the HQ's west wall, bays, arrows, foliage, camera follow | Lot tested and working. Resized lot, rolled shutter look and the ready-area fix are untested |
| Dev entry: "Next run is an FTF match (dev)" toggle | Built |

Nothing is playable yet: customers aren't tied to trucks, and there is no truck to cook in.

## Design for v1

v1 supports at most 4 players and does not need Restaurants of Texas (RoT). Everyone in the session is expected to have FTF installed.

### The lobby (HQ parking lot)

The lot outside the HQ's roll-up shutter is the FTF lobby. Everything that fixes the shape of a match happens here, before the match scene loads:

- **Parked trucks.** Four trucks are parked in the lot, each with a start zone in front of it.
- **Teams.** Players form teams by standing in a truck's zone. One or two players per truck. Nobody is assigned automatically and nobody has to sit out.
- **Start rule.** The match launches when every player in the session stands in a zone, at least two zones are occupied, no zone holds more than two players, and every occupied truck has a recipe. Uneven teams (2 against 1) are allowed and handled by the handicap below.
- **Truck count.** The number of occupied zones is the number of trucks in the match. The config truck count is only used for dev matches.
- **Recipes.** A recipe table in the lot holds one card per eligible dish. Each parked truck has a pedestal. A player carries a card to their truck's pedestal, so a taken dish is gone from the table and no two trucks can share a recipe. **Only the player who placed a card can pick it back up.** If that player leaves the game, the card returns to the table.
- **Recipe pool.** Vanilla main courses of 3 stars or fewer. No seasonal or modded dishes.
- **Stripe colour.** Chosen here. See "Truck identity".
- **Match settings.** The host sets the setup timer (1, 2, 3 or 5 minutes, default 2) and the final day (default 6) in the FTF preferences menu. A sign in the lot shows the current values to everyone.
- **Door rule.** If the host has FTF, the shutter is open for everyone. Clients follow the host's floorplan.

Truck naming does not happen in the lobby.

### Where the match is played

The match is a separate restaurant run on a fixed layout. It should not look like it takes place outside the HQ. The intent is locations where food trucks are really found: beside a park, a shopping-centre lot, near attractions. Locations will be chosen with something like the vanilla scenario selection. That selector and the real locations are **after v1**.

For v1 there is one location: **a plain, large lot with no buildings**, used to refine the mechanics.

- Trucks stand in a single row with every hatch facing the same open customer area.
- Customers enter from the far edge and walk toward the truck they chose.
- The vanilla fixed camera frames the whole lot. Every player can see every truck and line, which is intended.
- The match loads straight into day 1's setup phase with teams and recipes already fixed. There is no "day 0".

### The truck and its space

Each team owns three nested areas:

| Area | Size | Rules |
| --- | --- | --- |
| Truck | 3×5 | The enclosed kitchen. The serving hatch is in its wall |
| Apron | about 3×2, behind the truck | Blueprint letters land here. Spare appliances can be stored here and they work here. Holds the 2-tile ready pad |
| Buffer ring | 1 tile around truck and apron | The team can walk on it and use it as scratch space during setup. Anything left on it is removed when service begins, like the vanilla sidewalk. The window customer stands on the ring tile outside the hatch |

- **Players are confined to their own truck, apron and ring for the whole match**, in setup and in service. The customer area is off limits to everyone. Rings of neighbouring trucks never share a tile and have at least one lot tile between them, so teams can never touch each other or each other's things.
- **Starting kit.** Each truck starts set up for its recipe: the dish's vanilla starting items, plus a counter, a hob, a bin and a to-go box dispenser. The team can rearrange it.
- **Sizes are provisional.** Expect to change the truck, apron and ring after the first sessions with players in the test trucks. If the GameData dump shows a 3-star recipe's kit can't fit, that recipe leaves the pool; the truck does not grow for it.
- **Appliances.** All automation and cooking appliances stay available; fitting them in the truck is the balance. Removed from the mode: tables, chairs and anything placed at a table, everything for washing dishes, decor (until the decor system exists), and research tech. The full removal list is marked up from the GameData dump.

### Serving

- Customers always come alone and are plain customers (no cats, no event customers).
- The customer at the front of a truck's line is "seated" for game mechanics only. They stand outside the hatch.
- Food goes out the hatch in a to-go container. To-go containers replace plates and there is no dishwashing.
- A served customer leaves at once and the next one steps up.
- Main courses only. There are no cards, so a truck's menu is its one recipe for the whole match.

### How a match runs

Each day: timed setup → 3-second countdown → service.

- **Setup.** The timer is the same length every day. Players rearrange their truck, buy blueprints and can rename the truck.
- **Ready.** Each apron has a 2-tile ready pad. A team is ready while all of its crew stand on the pad; stepping off un-readies. When every running truck is ready, the countdown starts and the rest of the timer is skipped. Otherwise the countdown starts when the timer ends.
- **No practice mode.** It is global and untimed, so it is disabled in FTF matches.
- **Service.** One shared clock for all trucks. After closing time no new customers arrive. Customers already in a line stay until they are served or lost.
- **Between days.** The vanilla end-of-day summary is skipped. A short banner shows each truck's result for the day, then the setup timer starts for everyone at once.
- **No autosave.** The vanilla morning autosave is switched off in FTF runs. A match never appears in the normal save slots and quitting abandons it.

### Customers, lines and patience

- **Volume.** Customers per day = a base rate per truck × the number of trucks still running. Vanilla's player-count curve is not used. The rate rises each day faster than vanilla does, to push a match toward an ending.
- **Choosing a truck.** An arriving customer picks a truck at random, weighted toward shorter lines. (Decor will add to this weight after v1.)
- **Two patience bars per truck**, and only these two are drawn:
  - the **window bar**, for the customer at the hatch;
  - the **line bar**, shared by everyone waiting behind them. It runs only while someone is waiting in line and resets each time the line advances.
- **When the window bar runs out**, the window customer leaves.
- **When the line bar runs out**, the customer who has waited longest in the line leaves and the bar resets. One expiry never empties a line.
- **Where a lost customer goes.** They have a 35% chance of joining the back of another running truck's line. Otherwise they leave the lot.
- **Transferred customers.** A customer who already transferred once and is lost again always leaves the lot.
- **Recipe bonus.** Harder recipes make better food, so customers wait longer for it: both of a truck's bars get +15% patience per recipe star above 1 (2 stars +15%, 3 stars +30%).

### Reputation and elimination

- Reputation starts at 100 and can't go above 100.
- Serving a customer: **+1**, whatever the recipe.
- Losing a customer: **−10**. Losing a customer who transferred in from another truck: **−5**.
- A truck at 0 is **eliminated**:
  - the customers in its line leave the lot (they are not handed to the other trucks);
  - the truck goes dark and stays where it is, greyed out in the HUD;
  - its players move to the vanilla free camera and **cannot interact with anything**. They stay until the match ends.
- Teams can see each other's reputation and line length, never each other's money.

### How a match ends

- **Last truck running wins**, and the match ends the moment only one is left, even mid-day.
- **Final day** (default day 6). If more than one truck survives it, the highest reputation wins.
- **Sudden death**, if the highest reputation is tied:
  - only the tied trucks take part; the others are eliminated at the end of the final day;
  - it starts after a normal setup phase;
  - reputation is frozen and hidden;
  - customers arrive without limit, and patience shrinks by a fixed step every 30 seconds;
  - the first lost customer, from the window or the line, eliminates that truck. With three or more trucks it continues until one is left;
  - the recipe patience bonus still applies.
- The target length for a whole match is 20 to 30 minutes.

### Uneven teams

A truck with fewer crew than the largest crew in the match is handicapped rather than left out:

- it attracts customers at a reduced weight: its crew size ÷ the largest crew size (a solo truck against duos gets about half);
- it earns proportionally more reputation and money per customer served.

The handicap is recalculated whenever a crew changes size mid-match.

### Money and blueprints

- Each truck has its own money. Customers pay the truck that served them, at vanilla dish prices, so harder recipes earn more.
- Each night each truck gets its own **3 blueprint letters**, delivered to its apron, at vanilla prices. Letters not bought are gone when the day starts.
- Each truck has its own reroll, and **the reroll cost climbs per truck**, not for the whole match.
- Starting money is the vanilla amount.
- Money buys nothing else.

### Truck identity

- **Look.** Trucks are white with one horizontal coloured stripe wrapping around them. This stands in for the decor system until it exists.
- **Colour.** Each parked truck has a distinct default stripe (red, blue, yellow, green), and two trucks can't hold the same colour. The stripe colour is the team's colour in the HUD and results.
- **Choosing a colour.** First check whether vanilla has a standalone colour control in the profile editor (needs a decompile; see "Open research"). If it does, reuse it. If not, use a paint interaction: pressing Act on the parked truck in the HQ lot cycles the stripe hue, skipping colours other trucks hold. This is the same feel as the vanilla bedroom colour selector.
- **Name.** Each truck starts with a pun on its recipe and on being a truck (for example "Patty Wagon" for burgers, "Wok and Roll" for stir fry), picked at random from a list for that recipe, with no two trucks sharing a name. This mirrors how vanilla names restaurants after the dish. A team can rename the truck at its nameplate **during any setup phase**. Names can't be changed in the HQ lot.
- The name shows on the truck's side, in the HUD and on the results screen.

### HUD and results

- **Top strip**, one entry per truck: name, stripe colour, reputation bar, line length. Also the day number out of the final day, and the setup timer or countdown.
- **Money**: your own truck's, where vanilla shows money.
- **Results screen**: placement order, and for each truck its name, colour, final reputation, customers served and customers lost.
- After the results everyone returns to HQ. Teams and recipes are not remembered, and there is no rematch button.

### Disconnects and late joiners

- A truck that loses a player carries on short-handed with the handicap recalculated.
- A truck with no players left is eliminated.
- A player who reconnects goes back to their truck if it is still running.
- Anyone else who joins mid-match spectates.

### Dev support

- The dev toggle starts a match without the lobby. A solo dev match is allowed.
- **Uncrewed trucks are inert**: they take no customers and have no patience bars, and customer volume counts crewed trucks only. There is no simulated opponent.
- The dev tab gets per-truck reputation controls (set, +10, −10, eliminate), in the style of DevTools' money button, next to the existing served and walk-away event buttons.

### Other mods

- **Automation: Phase 2 (AP2) is recommended, not required.** With practice mode gone, AP2's grabber editing is the only way to set up smart and rotating grabbers during a match. Without AP2 they stay unconfigured. The README should say so.
- When AP2 is present, FTF's shop filter removes Plate Return, Garbage Disposal and any other dish-related appliance, and keeps the rest.
- RoT is needed only for more than 4 players, which is after v1.

### Numbers (all in config)

| Setting | Default | Notes |
| --- | --- | --- |
| Starting and maximum reputation | 100 | |
| Reputation per customer served | +1 | Scaled up for a short-handed truck |
| Reputation per customer lost | −10 | |
| Reputation per transferred customer lost | −5 | |
| Chance a lost customer transfers | 35% | Allowed range 25 to 50 |
| Patience bonus per recipe star above 1 | +15% | First number to tune in playtests |
| Setup timer | 2 min | Host picks 1, 2, 3 or 5 |
| Countdown | 3 s | |
| Final day | 6 | Host setting |
| Blueprints per truck per night | 3 | |
| Maximum recipe stars | 3 | |
| Base customers per truck, and the daily increase | To tune | Must rise faster than vanilla |
| Sudden-death patience step every 30 s | To tune | No value decided |
| Handicap | crew ÷ largest crew | Applies to customer weight; reward scales the other way |

## Milestones

v1 is A through H, built in this order. The order is risk-first: the two things that could sink the mode (serving through a hatch, and per-truck lines) come before any more lobby work.

| # | Milestone | Contents | Done when |
| --- | --- | --- | --- |
| A | Close out the lobby shell | One in-game check of the untested lot fixes (resized lot, rolled shutter, ready-area fill), then freeze the HQ lot. GameData dump to `docs/VANILLA_INVENTORY.md`, marked up Keep / Remove / Reskin. Check the profile editor for a colour control | Lot verified; inventory committed; colour question answered |
| B | Test lot | Plain match layout: 2 to 4 trucks in a row, each 3×5 with apron and buffer ring. Players confined to their own area. Ring cleared at day start. Fixed camera. Entered by the dev toggle. Per-truck reputation dev buttons. Uncrewed trucks inert | A dev match loads into the lot and players can't leave their area |
| C | Hatch | Serving hatch as a one-seat table whose customer stands outside. Single plain customers. To-go, customer leaves on being served. Fallback if vanilla tables reject the seat: FTF's own order and hand-over flow for the front customer | One truck can serve a stream of customers through the hatch |
| D | Lines and patience | Per-truck lines. Window and line bars. Truck choice by line length. Lost customers and the transfer chance. Each truck's customers order only its recipe. Recipe patience bonus. Volume and daily increase. Closing time | **A dev match can be won and lost by cooking. First playtest with a second player** |
| E | Match flow | Setup timer, ready pads, countdown. Practice mode and autosave off. Day banner. Final day, sudden death. Elimination and spectating with interaction off. HUD strip. Results screen | A full match runs start to finish with no dev buttons |
| F | Economy | Per-truck money, blueprint letters on the apron, per-truck reroll cost. Removal list applied to the shop, including the AP2 dish appliances. Uneven-team handicap | Each truck buys from its own money and offers |
| G | Lobby | Parked trucks and team zones in the HQ lot. Recipe table and pedestals with owner-locked cards. Start rule and launch into the match. Settings sign. Disconnect and late-join rules | A match is launched from the lot without the dev toggle |
| H | Identity | White truck with stripe. Colour choice. Pun name lists and the nameplate. To-go box art | Trucks are told apart by look, colour and name |

Notes for whoever builds these:

- Pun names need the final recipe pool from milestone A. Draft 5 to 8 per recipe and have the user approve or replace them.
- Truck, apron and ring sizes should be easy to change (config or one constants block), because they will change after milestone D's playtest.
- The game DLLs are on the Windows machine only. Anything that needs a decompile has to be done there.

## After v1

In no fixed order:

- **Locations.** A selector like the vanilla scenario selection, and real locations (park, shopping-centre lot, attractions).
- **Saves. To be revisited, not dropped.** The earlier decision was that FTF matches can be saved and reloaded from a separate browser in the lobby. It is deferred because it needs research into vanilla save slots and a custom UI. The autosave switch under "How a match runs" is what changes when this comes back.
- **Decor.** Paint jobs and exterior decorations that change how approachable a truck is and how patient its customers are. Until then, the stripe is the only look and decor is out of the shop.
- **Cards.** Notes are under "Future: cards" in [RESEARCH.md](RESEARCH.md).
- **Sabotage.** Leaving your own area to interfere with another truck. Player confinement is the rule this would relax.
- **5 to 8 players**, with RoT.

## Open research

| Question | Needed for | How |
| --- | --- | --- |
| Does the vanilla profile editor have a standalone colour control a mod can reuse? | H (colour choice) | Decompile on the Windows machine: `ManageProfileEditors`, `ChangeColour`, `CColourByOwner`, `PlayerView.ViewData` |
| How does vanilla generate and edit the restaurant name, and how does it reach clients? | H (names) | Decompile |
| Does every 3-star recipe's starting kit fit in the truck? Which dishes are seasonal? | A, and the recipe pool | GameData dump |
| Do vanilla table and path systems accept a seat outside the truck room? | C | Prototype |
| How vanilla picks and lists save slots | Saves, after v1 | Decompile (`Kitchen.Persistence`) |

What is already recorded about player colour, from earlier decompiles and not re-verified: the vanilla colour change is an in-world interaction on a bedroom appliance that shifts the owner's hue by 0.05 per press (20 hues at fixed saturation and brightness), stored in `CPlayerColour` on the player entity. It is not a menu and can't be pointed at a truck as it stands.

## Earlier decisions this replaces

| Earlier decision | Now |
| --- | --- |
| Recipes and teams are picked on a pre-match night inside the match run | Picked in the HQ lot; the match loads into day 1 setup |
| The match lot looks like the HQ lot | The match is somewhere else; a plain lot for now, real locations later |
| Teams must be the same size; the match starts on an even split | Uneven teams allowed, with a handicap |
| Truck count from config | From occupied zones (config only for dev matches) |
| Every lost customer walks to an opponent and gets a fresh patience bar there | 35% chance to transfer; joins the back of that line under its shared bar |
| Patience per customer | Two bars per truck: window and line |
| An eliminated truck's line is sent to the other trucks | Its customers leave the lot |
| Ready pads in the lot | A ready pad on each truck's apron |
| FTF saves and a save browser in v1 | Deferred, to be revisited |
| Decor changes approachability and patience in v1 | Deferred; white trucks with a coloured stripe |
| No end condition other than last truck running | Final day, highest reputation, sudden death on a tie |
| Players can move around the lot | Confined to truck, apron and ring |
| Practice mode untouched | Disabled in matches |
| Milestones M0 to M9 | Milestones A to H above. M0a to M0e are built and carry over |
