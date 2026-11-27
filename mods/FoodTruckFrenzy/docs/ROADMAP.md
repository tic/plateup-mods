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
| To-go serving, data side (nothing dirty comes back) | Built; to-go trays and box dispensers drawn in a match (milestone H) |
| Recipe pool (vanilla base dishes, 1 to 3 stars, not seasonal, not modded, starting kit fits the truck) | Built. From the GameData dump ([VANILLA_INVENTORY.md](VANILLA_INVENTORY.md)): Burgers, Steak (1 star); Pies, Breakfast, Tacos, Pizza, Salad, Hot Dogs, Fish (2); Fajitas (3). Turkey is seasonal. With the `poolIncludesDessertBases` switch also Coffee (1) and Sundaes (3); Cakes (3) is out, its kit (11) doesn't fit |
| HQ parking lot: loading-bay shutter rolled up, fenced lot along the HQ's west wall (12 deep since milestone G; the painted bays and arrows gave way to the lobby), foliage, camera follow | Tested in game with the TestHarness (`ftf-hq-lot`, milestone A's leftover check): lot 16x12 built and drawn, the opening's wall pieces removed, rolled-up shutter built, the vanilla start pad's fill and border still drawn, a player walks out through the opening, the camera follows and zooms in on the lot once everyone is out, the far fence, both side fences and a parked truck stop a walking player, walking back in restores the HQ framing |
| Dev entry: "Next run is an FTF match (dev)" toggle | Built. Since milestone B it swaps the chosen map for the test lot |
| B: test lot. Fixed lot replacing the HQ-chosen layout; 2 to 4 trucks parked side-on (5-wide, 3-deep kitchen with the hatch on the long side, 5×2 apron, 1-tile ring, 2-tile buffer between rings) in a row facing the customer area; camera widened for the 34-tile 4-truck lot; geometry API; crews round-robin, uncrewed trucks inert; confinement (invisible walls + host snap-back); ring cleared at day start by vanilla's sidewalk rule; parcels moved into truck 0; day starts without tables; per-truck reputation dev buttons and crew display | Built and tested in game with the TestHarness on the side-on geometry for 2, 3 and 4 trucks (`ftf-b-*.json`, `ftf-milestone-b.json`): lot and camera, geometry points, confinement on every side and corner by night and day, the buffer (truck 1 can't reach an appliance on the tile next to truck 0's ring), crews and rejoin, parcels, ring clearing, apron use, save/reload, normal runs untouched (all passing in run 20261125-205428, 12 matches in one game process). Clients not tested (one machine) |
| C: hatch. Serving hatch per truck (a one-place vanilla table; since 2026-11-26 the serving shelf outside the window, see below); single plain customers fed one at a time to each running truck's window during the day (stand-in for D's lines); order taken automatically; customer stands at the window and leaves as soon as served (+1 reputation, vanilla payment to the shared money, nothing dirty); window patience loss costs the walk-away penalty (never charged to an uncrewed or eliminated truck, whose window customer is sent away); servingware providers (plate stack) kept full during a match; vanilla schedule and queue off; arrival and leave watchdogs; dev tab window state and "Bring a customer" | Built and tested in game with the TestHarness on the side-on geometry for 2, 3 and 4 trucks (`ftf-c-*.json`, `ftf-milestone-c.json`, final run 20261125-224358, smoke 20261125-231245): hatch appliance (components, seat, no pick-up/rotate, survives days 2 and 3 and a reload), crew use from behind and both sides but not from outside, standing customer on the window tile facing the hatch, auto order of the truck's dish, serve paths (cap, money once, nothing dirty, next seated, wrong dish stays), plates never run out (six serves from one 4-plate stack), window loss, food and bar expiry in the same frame (served, never lost), crew leaving and elimination (no cost), outer-truck walk-in about 17 s, walk-off out of view, day ends on its own after closing, empty at night, framing at 4:3. Not testable here: crane pick-up (harness), clients (one machine) |
| D: lines and patience. Per-truck lines in front of each hatch (snaking, 15 places on the ground); arrivals spread over the service day at a base rate per running truck rising each day, none after closing; truck choice weighted toward shorter lines × crew handicap; window bar (vanilla patience) and line bar (vanilla indicator view) with recipe bonus and a patience-scale hook; lost customers transfer once at 35% or leave; reputation +1 / −10 / −5 and served/lost counters per truck; eliminated or uncrewed trucks' customers leave; each truck's customers order only its dish (dev dishes per truck from the dev tab); plain single customers only, booking desk off; leaving customers despawn off the lot | Built and tested in game with the TestHarness (`ftf-milestone-d*.json`, all passing in run 20261125-191552): lines and both bars, per-truck menus, volume, window and line losses, transfers, closing time, uncrewed and eliminated trucks, days 1 to 3 across the night saves; no dining tables or chairs; parcels never wedged. Not provoked in game: food accepted as the window bar runs out. Clients not tested (one machine). Patience and volume defaults provisional |
| E: match flow. Timed setup (host setting, snapshotted per match) with a 2-tile ready pad per apron (vanilla selector view), 3-second countdown, service; carried appliances put down and parcels opened at the start of day; vanilla hold-to-ready, practice mode, restart-day, end-of-day summary and every save off in a match; a night banner, then the setup timer for everyone; final day, highest reputation wins, sudden death on a tie (reputation frozen and hidden, clock stopped, patience shrinking, first loss eliminates); elimination makes the truck dark and its players spectators (crane view, no interaction); crew-left grace period then elimination, rejoin to a running truck, late joiners spectate; HUD strip, "Day X / N", timer, countdown, banner, results; reputation popups per team; own truck's money (shared until F); results screen then back to HQ, nothing saved; dev: never-crewed trucks inert and not opponents, solo dev match | Built and tested in game with the TestHarness (`ftf-milestone-e*.json`, whole FTF set of 26 and `smoke`: run 20261126-025918, smoke 20261126-033624, after the coordinator's review): vanilla popups suppressed in a match (recipe, star increase, franchise created, speedrun, end of day, practice, restart) with timers held while one is open and the HUD hidden under it, a default-length match (final day 6) with no popup on any night; abandon ends the match with no winner and never reaches Postgame or endgame stats; same-moment eliminations ranked by reputation; an uncrewed truck can't win and sudden death's same-frame rule counts crewed trucks only; a lobby-style launch waits for and then eliminates a no-show; HQ starting state stripped at match start; larger reputation popups readable at 1280x720 on 2 to 4 trucks; a whole 2-truck match with no dev buttons from night 0 to the return to HQ (save slots identical before and after), then a normal run with every vanilla flow back; disconnects, grace period, rejoin, late joiners, spectators unable to pick up what a crew member can, a disconnecting carrier's appliance back in its truck; solo dev match. Clients not tested (one machine): the HUD payload and popups ride vanilla view types, and the host runs the same client drawing code, but serialisation and a remote `IsLocalUser` are unverified |
| F: economy. Per-truck money (customers pay their truck at vanilla prices; vanilla's shared money stays 0); each night 3 blueprint letters per truck on its own apron, bought with its own money; a reroll sign per truck with its own climbing cost; letters gone at the start of day; an unpacked starting kit per truck (to-go dispenser, counter, hob, bin and its dish's providers and appliances, the kitchen's middle row kept as an aisle); every vanilla parcel dropped; shop filter (tables, washing up, decor and seasonal decorations, research and blueprint desks, front of house, money/shop side channels, anything reaching another truck, AP2's Plate Return and Garbage Disposal); hatches immune to table items; payment popups per team; uneven-teams reward scaling (reputation and money); GameData inventory ([VANILLA_INVENTORY.md](VANILLA_INVENTORY.md)) and the recipe pool from it | Built and tested in game with the TestHarness (`ftf-milestone-f*.json`, `ftf-inventory.json`, 29 FTF scenarios in one process, run 20261126-082458 after the review fixes; the two scenarios with Automation: Phase 2 loaded, run 20261126-090625; `smoke`, 20261126-090734): both crews of a 2-truck match cooked their own dish from their own kit (hot dog, burger), served, and each payment went to its own truck only; unaffordable letters don't sell; a truck rerolls with its own money and cost (10, then 20) while the other's letters and cost are untouched; each truck buys a letter with exactly its price; a crew member trying to open or buy the other truck's letter changes nothing (confinement puts them back first); a truck with no letter can't reroll (its sign is locked and hidden) while the other truck's sign stays shown; two trucks paid in the same frame each get their own payment; FreeMoneyOnStart gives each truck 50, shared money stays 0; the shop sign and letters go with an eliminated truck and at the end of the match; letters gone and bought appliances put down in their own truck at the start of day; kits for Pizza, Fajitas, Salad and Steak on the 4-truck lot, every provider usable from its free side; a solo truck against a duo earns +2 reputation and double money, recalculated when a crew shrinks; no removed appliance offered and no hatch affected by another truck's appliance over four nights with AP2 loaded. Clients not tested (one machine) |
| G: lobby. In the HQ lot (now 12 deep): four parked trucks with start zones (vanilla selector view), a recipe pedestal and a paint station each, a recipe table with one card per recipe, cards anyone may move (no owners, user decision 2026-11-26; a card stays on its pedestal when its placer leaves and goes home when its carrier leaves), the start rule with a shared fill and a status sign, a settings sign showing the host's setup timer and final day (set in "Food Truck Frenzy Match" preferences), the launch into the match without the dev toggle (own layout entity, `FtfMatchStart.Prepare` with crews, dishes, colours, settings, `FromLobby`), the camera framing the lot once everyone is out; HQ lot check from milestone A as a scenario (`ftf-hq-lot`) | Tested in game (`ftf-hq-lot`, `ftf-milestone-g`, `ftf-milestone-g-four`). Clients not testable (one machine) |
| H: identity. Truck bodies in the team colour (light trim, dark skirt and wheel wells, cab end with windows, bumpers, lights, seams; HQ parked trucks closed with a darker roof and roof furniture), over the truck room's full-height vanilla walls in a match (vanilla hatch window and back door, door leaves swung out); the name on a copy of the vanilla restaurant sign on the side facing the bottom of the screen (a second one over the window when that is another side, for first person), "<Colour> truck" on parked trucks; colour and name from the HUD/lobby payloads, dark when eliminated (replaces the translucent box); pun names per dish (draft, for the user's approval), one vanilla nameplate per truck as the rename target, renaming in setup only; to-go trays and box dispensers drawn on every machine during a match | Tested in game (`ftf-milestone-h`, `ftf-milestone-g-four`, `ftf-hq-lot`, `ftf-b-crews-lot3`: 2, 3 and 4 trucks and the HQ lot). Clients not testable (one machine). The sign's size is a trade-off: kept above the wheels, a long name on a 4-truck lot is only a few pixels high at 1280x720 |
| To-go dispenser can't be lost (user decision 2026-11-26): vanilla `CUnsellableAppliance` on every to-go dispenser in a match (no putting it down on any tile the day clears); the nightly replacement kept as a warned fail-soft | Tested in game (`ftf-dispenser-safe`) |
| Hatch debuffs only from touching appliances (user decision 2026-11-26, `HatchEffectRange`; since the shelf moved outside: the inside window tile and its two neighbours along the wall); the window bar uses the table modifier as is | Tested in game (`ftf-hatch-debuff-range`) |
| Reputation popups about 1 s (`repPopupTenths`) over the truck's serving shelf for every cause (centred on it, or out over the window for a side truck, never over the kitchen); on a serve the payment (coins, left) and reputation (right) popups appear in the same frame, side by side, same size and timing; losses alone, stacked when several come at once | Tested in game (`ftf-popups`) |
| HUD: the day ("Day X / Y") only top right; the phase line under the bars keeps the other phase info | Tested in game (`ftf-milestone-h`) |
| Customers wear their first truck's colour (user decision 2026-11-26): the truck a customer is first assigned to is kept on the group (`CFtfFirstTruck`) and sent on vanilla `CustomerNameSubview` data (`CustomOrder` code); every machine tints the customer's skin (`Body`, `_Color0`, MaterialPropertyBlock, blend `customerTintPercent` 85); a customer that moves to another truck keeps its colour; switch `customerTint` | Merged into the main tree (validated first in the tint worktree, run 20261126-131946-ftf-customer-tint-p14512); passes in the main tree's regression (`ftf-customer-tint`): red and blue trucks, every customer view's body drawn with its first truck's colour (checked against the host's record), a forced defector stays red in the blue line, a normal run afterwards has no tinted customer. The customer prefab has no separate head and vanilla has no anger colour, so there is no head tint. Remote clients not tested (one machine) |
| I: lot layouts round a shared court (user decision 2026-11-26): 2 trucks left and right of the court standing along z, windows facing it; 3 add one across the top facing down; 4 are two such rows; customers in from the bottom; court 5 tiles wide (user decision 2026-11-26, `LotDimensions.CourtWidth`); trucks face any direction (`FtfTruckSpace.Local`, facing read from the floorplan on every machine); navmesh obstacles keep customers off team areas; rain/snow moved and scaled to cover the screen (`MatchWeather`) | Merged into the main tree; every scenario passes on the court layouts in the main tree's regression (`ftf-milestone-i-layout2/3/4` and all earlier scenarios, migrated to the truck's own frame) |
| HUD in vanilla's look (user request 2026-11-26): truck cards, phase line, countdown, night summary (a row per truck: served, lost, reputation change and total, coins taken that day, OUT, your own truck marked) and results built from vanilla's UI prefabs (end-of-day summary panel, texts, heading, Shapes bars and divider) under its UI container; non-blocking; the IMGUI HUD stays as the fallback | Tested in game on one machine (`ftf-hud-style`, `ftf-hud-style-four`, `ftf-milestone-i-layout3`: 2, 3 and 4 trucks, 1280x720 and 1024x768). The night summary's "Earned" is the host's takings (`CFtfLine.TakenToday`, wire record `E`), so a purchase during service or a mid-day join doesn't change it. Remote clients unverified |
| Serving shelf (user decision 2026-11-26): the hatch appliance is a thin shelf on the ring tile outside the window; the inside window tile is plain floor and reaches the shelf through the window (`HatchReach`), a player on the ring beside it can serve too; the customer stands in the shelf's tile; nothing may be put down on a truck's rename spot; vanilla's "1" seat count over the shelf hidden in a match | Tested in game (`ftf-serving-shelf`, `ftf-c-hatch`, the layout scenarios) |
| Truck signs (user decisions 2026-11-26): a copy of the vanilla restaurant sign on every truck's side facing the bottom of the screen (light frame, up to 0.3 above the wall top), a second one over the window when the window faces another way (for first-person players across the court); the truck's vanilla nameplate (hidden) is the rename spot in front of it, marked on the ground | Tested in game (`ftf-milestone-h`, the layout scenarios: placement on all four facings, rename spots on the ring clear of the window, line, back door and apron) |

Nothing has been played yet. A dev match now runs start to finish with no dev buttons, and both trucks can cook from their own kits and buy from their own shop (milestones C to F, tested with the TestHarness). The lobby (G), truck identity (H), the court layouts (I), the serving shelf and the HUD in vanilla's look are built and pass in game on one machine.

**Not verified yet** (one machine, no first-person run): what remote clients see (HUD, signs, popups, tint, styled HUD); the hatch-side sign read from eye level by a first-person player (ChefsEyeView) across the court; the coin and reputation popup spacing with a two-digit coin amount; the coin popup's look, which the user called "not quite right" without saying how.

### Open at the end of the 2026-11-25 session

The session was stopped early. Nothing is committed. In-game testing uses [../../TestHarness/](../../TestHarness/README.md); scenarios are `ftf-*.json`.

- **Food and bar expiry in the same frame** was provoked in game with a test hook (`HatchTestHooks.RaceWindowExpiry`): served every time, never lost. The "got its food as its patience ran out" branch was never reached with this machine's system order; it stays as a safety net.
- **Every FTF scenario passes on the milestone E build after the review fixes** (all 26 `ftf-*` in one process, run 20261126-025918, 1711 steps; `smoke` alone, 20261126-033624). New with the review: `ftf-milestone-e-full`, `-abandon`, `-places`, `-grace`, `-lobby`.
- **Unverified after the review:** `RefuseDevMatchConsumingHq` (the dev match refusing to start when a franchise or loadout item is selected) needs a franchise, which the harness can't make; a carried appliance with no free tile at all (the "stays carried into the day" branch) was not provoked; reputation popups that land in the same moment on one truck overlap (seen in the 3- and 4-truck screenshots, both still readable). Scenarios put every FTF preference they change back to its default at the end (preferences outlive a scenario in one game process); `ftf-milestone-d-loss` did not and left `maxReputation` at 1000, now fixed. `ftf-b-apron-day` assumes the plate-stack parcel lands on the apron; vanilla's drop is shuffled, and it failed once (stack on the truck's back row) in one of four full runs since milestone E: flaky, not caused by E.
- **Not testable on one machine:** what remote clients see; crane mode cannot pick up anything through the harness, so "the crane can't lift the hatch" rests on the code (`PickUpAndDropAppliance` returns on `CImmovable`).
- **Milestone E** (match flow) is built and passes in game. Coordinator defaults applied, cheap to change in `FtfConfig`: crew-left grace 30 s (the truck is inert meanwhile); the roster closes when day 1's service starts (dev matches too; `FtfMatchSetup.FromLobby` closes it from the start); unopened parcels are opened automatically at the start of day (blueprint letters left alone); results 15 s then HQ; the setup timer runs on game time (stops while the game is paused); a started countdown is not cancelled; sudden death shrinks patience 10% every 30 s down to 20% at day FinalDay+1's arrival rate; no popup for a zero change; if every remaining sudden-death truck loses a customer in the same frame nobody is eliminated. Earlier scenarios changed where E legitimately changes them: `ftf-b-save-reload` and `ftf-c-hatch` (restart-day refused), `ftf-milestone-d` and `ftf-c-*` (no end-of-day summary to dismiss), `ftf-milestone-d-elim` (a mid-match joiner spectates; a never-crewed truck is no opponent), `ftf-c-notrunning` (long grace period), `ftf-b-parcels-ring` (no vanilla start-day warnings).
- **Milestone F** (economy) is built and passes in game. Coordinator defaults applied (2026-11-26), each cheap to change: HQ bonus items and plants dropped (`StripHqStartingState`, already E); other teams' payment popups hidden (`PopupVisibility.Payment`); letter coin colour shows the owner truck's money (`ShopViews.cs`); the dish kit skips what the four standard appliances cover, placed unpacked (`StartingKits`); every research and blueprint desk out (`ShopRules` rule 6); offers drawn from one pool for all trucks' dishes, no appliance offered to two trucks on one night; starting money 0; staples 2 of 3 early; HQ heat stripped (already E); front-of-house appliances out (`ShopRules` rule 9). Dessert-only base dishes in the pool are a switch (`poolIncludesDessertBases`, off). Scenarios changed where F legitimately changes them: `ftf-c-serve` (money is the truck's; plates from truck 0's own dispenser), `ftf-milestone-d` (no parcels: kits unpacked), `ftf-b-parcels-ring`, `ftf-b-apron-day`, `ftf-b-geometry-confine` (an FTF test parcel instead of vanilla's; `ftf-b-apron-day` is now deterministic). Review fixes (2026-11-26): a reroll is charged only if it replaces at least one letter, runs before vanilla's purchase and skips a blueprint being bought that frame; each truck's sign is locked per truck (vanilla `LockRerollsWithoutBlueprints` replaced in place, not skipped: see GAME_INTERNALS "Economy"); delivered letters counted after vanilla `HandleNewShop`; purchase restored in a finalizer. **Deliberate deviation:** a reroll leaves a blueprint a crew member is carrying alone (vanilla `HandleShopReroll` replaces it too). Not provoked in game: two trucks (or a buy and a reroll) completing a hold in the same frame (the harness sends one command per round trip, so two holds can't be made to end on one frame), a truck losing its to-go dispenser (a new one each night). The `ftf-milestone-f` counter steps now name the aisle side: once the harness put the player on the tile in front of the counter (outside the truck) and the plate step failed.
- **Milestones G and H** and the HQ lot check from milestone A are built and pass in game (see the table above).

### Decisions from the user (2026-11-25, after the first in-game runs)

Where these disagree with the design below, these win.

- **No cost for a long line** for now: the line bar refilling on every advance stays. Reassess once balance can be felt in play.
- **Starting numbers accepted for now:** window bar 60 s, line bar 75 s, about 70 customers per truck over a 6-day match of roughly 25 minutes.
- **Line capacity accepted:** 15 places, then customers crowd on the last one.
- **Reputation popups are per team:** a player sees only their own truck's popups. Every truck's reputation total stays visible to everyone in the HUD.
- **A truck cannot lose its to-go dispenser** (2026-11-26). The dispenser is a required item for every recipe in a match. It cannot be put down anywhere it would be deleted when the day begins.
- **Hatch debuffs have a range of 1 tile** (2026-11-26). A sink, bin or hob only debuffs the pickup window when it directly touches it. "Touching" is read as sharing an edge, not diagonal: to be confirmed by the user.
- **Lot layouts around a shared court** (2026-11-26, not built yet; replaces the single row of trucks):
  - **2 trucks:** one on the left and one on the right of a centre court, each standing vertically (long side up-down), windows facing the court. Customers come in from the bottom.
  - **3 trucks:** the 2-truck layout plus a third truck across the top of the court, standing horizontally, window facing down into the court.
  - **4 trucks:** two rows of two, separated by a few tiles. Customers line up in the middle.
  - **Lines** may fit in however they fit. A line that wraps off the screen is fine, as in vanilla.
- **Recipe cards in the lobby have no owner** (2026-11-26). Anyone can pick up and move any recipe card, including one on another truck's pedestal.
- **A solo player cannot start a match from the lobby** (2026-11-26, accepted). The start needs two occupied trucks.
- **The serving counter moves outside the hatch** (2026-11-26, built: `ftf-serving-shelf`). The full countertop inside the hatch goes away. The serving appliance stands on the tile outside the hatch, drawn as a thin delivery shelf against the outside of the truck wall. The inside tile at the window becomes ordinary kitchen floor: a player stands there and reaches out through the window; an appliance may be put there, which blocks reaching from inside (allowed). The customer stands right at the shelf, in the same tile as the shelf. "Touching the hatch" for sink, bin and hob debuffs becomes the inside tile at the window plus the two tiles either side of it along the wall.
- **Signage and HUD approved** (2026-11-26): the vanilla-style sign on the bottom-facing side and the HUD bars as shown.
- **Court layouts and other confirmations** (2026-11-26):
  - 4 trucks are two stacked left/right pairs; 3 trucks put the top truck above the side trucks.
  - Side lines have 8 places, then crowd.
  - The sparser full-screen rain is accepted.
  - The lobby keeps blocking the start while a player stands outside every zone.
  - Dessert bases stay off; the aisle kit layout is kept.
  - Hob and bin effects stay as built; the customer tint stays at 85%; no anger mark for now; customers with a Twitch order stay untinted.
  - The taller sign is kept for now. The pun names are approved.
  - The coin popup at about 1 s is accepted; its look is "not quite right", parked until the user says how.
  - The open back doors stay.
- **Customers are tinted with their truck's colour** (2026-11-26, built). The tint is that of the truck a customer is first assigned to, and it stays if an angry customer moves to another truck. If customers already carry a colour tint when angry, the angry tint goes on the head only. Two teams picking near-identical colours is an accepted risk.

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
| Truck | 5 wide × 3 deep, parked side-on | The enclosed kitchen. The serving hatch is in the middle of the long side facing the customer area; the back door is opposite it |
| Apron | 5×2, behind the truck | Blueprint letters land here. Spare appliances can be stored here and they work here. Holds the 2-tile ready pad |
| Buffer ring | 1 tile around truck and apron | The team can walk on it and use it as scratch space during setup. Anything left on it is removed when service begins, like the vanilla sidewalk. The window customer stands on the ring tile outside the hatch |

- **Players are confined to their own truck, apron and ring for the whole match**, in setup and in service. The customer area is off limits to everyone. Rings of neighbouring trucks are 2 lot tiles apart: an unwalkable buffer, so no tile can be reached by two teams and teams can never touch each other or each other's things. Customers walk freely through it.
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
- **Reputation popups** (added 2026-11-25): each time a truck gains or loses reputation, a small floating number appears at that truck, like the "+X" coins popup the booking desk shows when the phone rings. Gains are white or green ("+1"); losses are red ("−10", "−5"). A player sees only their own truck's popups (decided 2026-11-25); reputation totals stay visible to everyone in the HUD strip. Built in milestone E with the HUD.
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
| G | Lobby | Parked trucks and team zones in the HQ lot. Recipe table and pedestals with recipe cards anyone may move. Start rule and launch into the match. Settings sign. Disconnect and late-join rules | A match is launched from the lot without the dev toggle |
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
