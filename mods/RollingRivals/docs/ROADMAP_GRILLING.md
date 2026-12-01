# Rolling Rivals: design session log (2026-11-24)

This is the full record of the design session that produced [ROADMAP.md](ROADMAP.md). It is written for the agent that implements the roadmap. The roadmap says **what** to build. This file says **why**, what the user actually said, and which options were turned down, so the same arguments aren't had again. If the two files disagree, the roadmap wins.

It continues the earlier log in [../../../docs/MOD_ROADMAP_GRILLING.md](../../../docs/MOD_ROADMAP_GRILLING.md) (round 9 covers RR's first design) and the "Decisions" in [RESEARCH.md](RESEARCH.md) (Q-A to Q-M).

## How to read this

- The session ran as rounds of numbered questions. For each question the agent gave a recommendation and the user answered.
- "Accepted" means the user agreed to the recommendation as written.
- The user's answers are quoted where their wording carries intent beyond the decision itself.
- Question numbers (Q1 to Q38) are local to this session. They are different from the Q-numbers in the older log.

## Starting point

What the agent found when the session began:

- RR had foundations built (match and truck state, reputation rules, elimination, no cards, to-go data side, recipe pool, a dev toggle to mark a run as an RR match) and a polished HQ parking lot (rolled-up shutter, fence, bays, arrows, foliage, camera follow).
- Nothing was playable. Customers weren't tied to trucks and there was no truck layout.
- The riskiest pieces, serving through a hatch and per-truck queues, hadn't been started, while several rounds of work had gone into how the lobby looked.
- The docs described two parking lots without separating them: the HQ lot (built, "the lobby") and the lot inside the match run (required because restaurant systems don't run in the HQ scene).
- Gaps: no rule for odd player counts, no way for a match between competent teams to end, no rule for where players may walk, an undefined patience model for per-truck lines, and two expensive features (saves, decor) sitting in the plan with no playable core.

## Round 1

### Q1: two parking lots
**Asked:** where does each pre-match step happen: (a) everything in the HQ lot and the match loads into day 1 setup, (b) only a ready pad in HQ and the rest on a "day 0" night in the match, or (c) teams in HQ and recipes in the match?

**Recommended:** (a), with the match lot styled to look like the HQ lot.

**User:** "(a). The lobby should be used to choose recipes and teams. The match itself should not appear to take place outside of HQ, but instead in locations that food trucks are typically found (near a park, the lot of a shopping center, by attractions, etc.). I'd like to use a system similar to the built in scenario selection. We can discuss different scenes later. For now, I'd like to create a simple large lot absent buildings while we refine the mechanics."

**Outcome:** (a), but the styling recommendation was rejected. The match is somewhere else. A location selector and real locations are future work that the user wants to discuss later; v1 has one plain building-free lot. This revises the old Q-F (pre-match night inside the run).

### Q2: truck count and odd player counts
**Asked:** what decides the truck count, and what happens with 3, 5, 6 or 7 players?

**Recommended:** occupied zones decide; every occupied zone must hold the same number of players; with 5 or 7 someone sits out.

**User:** "This is fine, but no players should be made to sit out." They offered two options: (a) "The unbalanced team has a reduced customer count and increased reward per customer. Unsure if the base game's scaling should apply here." (b) "Remaining players can move around the map and sabotage/help any truck. This could be an issue if people play favorites."

**Outcome:** zones decide the truck count. Sitting out is not acceptable. The choice between (a) and (b) went to Q12.

### Q3: what gets built next
Not answered in round 1. Asked again in round 2.

### Q4: definition of first playable
**Recommended:** 2 to 4 solo or duo trucks with at most 4 players (no XLR), launch from the HQ lot, recipe pick, timed setup and countdown, hatch serving, per-truck queues, walk-aways, per-truck money and shop, rep HUD, elimination, results screen. Not in v1: saves, decor, spectator camera polish, to-go box art.

**User:** "Please clarify what you mean by 'shop'. Assure that eliminated players can't interact with any objects. All other points are fine."

**Outcome:** accepted. "Shop" was clarified as the vanilla blueprint letters: each truck gets its own offers on its apron, pays from its own money, has its own reroll, and nothing else is sold. Eliminated players having no interaction is a hard requirement, not polish.

### Q5: truck footprint and blueprint letters
**Recommended:** a fenced apron of about 3×2 behind each truck where letters land and spare appliances are stored and still work. If a 3-star kit doesn't fit, the dish leaves the pool rather than the truck growing.

**User:** "This all seems fine, but be prepared to make changes here after we get players in the test trucks."

**Outcome:** accepted as provisional. Build the sizes so they are easy to change.

### Q6: where players can walk
**Recommended:** players confined to their own truck and apron for the whole match; the customer lot off limits.

**User:** "Create one tile of buffer space around the usable space you defined. This buffer space should function like the base game's sidewalk, removing anything placed there when the day begins."

**Outcome:** confinement accepted, with a one-tile buffer ring added. Details settled in Q13.

### Q7: how a match ends in reasonable time
**Recommended:** target 20 to 30 minutes; customer volume rises per day faster than vanilla; a final day (default 6) after which the highest reputation wins, with money as the tiebreak.

**User:** "If the final day is reached and reputations are the same, there should be a sudden death round. Sudden death has unlimited customers who get increasingly impatient. The first team to lose a customer loses the match."

**Outcome:** accepted except the tiebreak. Money is not a tiebreak; a tie goes to sudden death. Details settled in Q16.

### Q8: saves
**Recommended:** cut from v1, with the vanilla autosave suppressed.

**User:** "Defer for now but make sure we revisit this."

**Outcome:** deferred, explicitly not cut. The roadmap lists it as "to be revisited". This puts the old Q-E on hold.

### Q9: decor in v1
**Recommended:** defer; choose trucks by line length only; remove decor from the shop.

**User:** "Defer, but research if we can re-use the player color picker UI to allow teams to pick their truck color for now. Trucks should be white with a horizontal colored strip wrapping around them until we finish the decor system."

**Outcome:** deferred. White trucks with a coloured stripe stand in for decor. The colour picker became a research task (see "Research during the session") and Q19 and Q21.

### Q10: patience model in a line
**Recommended:** every customer has their own bar from the moment they join a line; reaching the window resets it; expiry anywhere is the same walk-away.

**User:** "I know I don't want every bar to be visible if each customer has their own. I also think it should only be a chance that the angry customer moves to another truck, somewhere between 25-50%. Probably just two patience bars then, patience for the 'seated' customer and patience for the rest of the line"

**Outcome:** the recommendation was rejected. Two bars per truck (window, and the rest of the line), and a lost customer only sometimes transfers. Details settled in Q15. This replaces the "always walks to an opponent with a fresh bar" part of the old Q-B.

### Q11: playing alone
**Recommended:** a dev-only match with one real truck and one "ghost" truck that takes customers and loses reputation.

**User:** "Skip simulating the ghost truck for now. Add buttons to the dev tools to allow manual manipulation of each truck's reputation (similar to how you built the money tool)"

**Outcome:** no ghost. Dev buttons instead. What an uncrewed truck does was settled in Q20.

## Research during the session: the vanilla colour picker

A subagent was asked whether a mod can reuse the vanilla player colour picker for a truck.

**It could not check the game code.** The game DLLs are not on the Mac this session ran on: every `env/.env.template` points at a Windows install (`B:/Steam/...`), and no decompiled sources survive from earlier sessions. Docker and the ILSpy recipe in `mods/AutomationPhase2/docs/GAME_INTERNALS.md` will work once the Managed folder is reachable. **Nothing below was verified in this session**; it comes from what earlier decompile sessions wrote into the repo's docs.

What the repo records:

- `CPlayerColour { Color }` on the player entity is host-authoritative and reaches clients through the normal player views (`mods/DevTools/docs/DEVELOPMENT.md`, `mods/DevTools/src/DummyPlayers.cs`).
- A joining player gets `PickOptimalColour()` (4 hues at saturation and value 0.75, avoiding existing profiles), then their profile colour overwrites it. Duplicates are not prevented.
- In HQ the colour is changed by "the colour selector appliance (`ChangeColour`)", which shifts hue by 0.05 per use. That gives 20 hues at fixed saturation and value: not swatches, not free RGB.
- The bedroom appliances are gated by owner: `CBedroomPart`, `COwnedByPlayer`, `CColourByOwner`; `ChangeColour` and `ManageProfileEditors` refuse anyone but the owner (`mods/XLRestaurants/docs/GAME_INTERNALS.md`).
- So the picker, as recorded, is an in-world interaction hard-wired to the player entity. There is no menu element or callback to reuse.
- `CColourByOwner` + `COwnedByPlayer` is a vanilla, already-synced way to tint a non-player entity with a player's colour (`XLRestaurants/src/EightPlayers/BunkBeds.cs` uses it). Which renderers it tints is not recorded.
- The profile editor UI has never been examined. If it has a standalone colour control, a real picker gets cheaper and the conclusion above should be revisited.

Options it laid out:

- (a) Reuse the vanilla picker directly: not practical as recorded.
- (b) A KitchenLib menu of named colours, built like AP2's smart grabber picker (`PauseMenuBridge`, `Menu<MenuAction>`, answers sent client to host as a string in `NameplateView.ResponseData`). Feasible, heaviest.
- (c) Derive the stripe from a team member's player colour. No UI, no networking channel, but a duo is stuck with one member's colour and clashes need nudging apart.
- A "paint" interaction: pressing Act on the truck adds 0.05 to a host-side hue on the truck entity. Same feel as vanilla, controller support for free, and no client-to-host channel because interactions already run on the host.

Getting a colour to clients, whichever way it is chosen: send it as a string in a vanilla view-data type, as AP2 does with `AchievementDistributionView.ViewData`, because mod-defined view-data types don't cross the network.

To check when the DLLs are reachable: `ChangeColour` (base class, components, how the result is saved to the profile), `ManageProfileEditors` and the profile editor UI, `CColourByOwner` (what consumes it, what it tints), `PlayerView.ViewData`, and `PlayerColourView` with its `_Color0` property.

**A side note that was closed.** The subagent noticed that the ARM doc says the AI Booking Desk sends a mod-defined view-data type to clients, which the AP2 doc says can't work, so the grey customer shading might only show on the host. The user replied: "The AI booking desk's customer color change was working as expected when I last tested." Treat it as working. Still, don't copy that pattern for the truck colour without a multiplayer test.

## Round 2

### Q3: build order (asked again)
**Recommended:** freeze the HQ lot after one check of the untested fixes, then go risk-first: GameData dump → plain 2-truck test lot entered by the dev toggle → hatch prototype → per-truck queues and walk-aways. Recipe table, team zones and the ready pad wait until a dev match can be won and lost by serving.

**Outcome:** accepted.

### Q12: uneven teams
**Asked:** which of the user's two options, and is 2 against 1 allowed in v1? (Within the 4-player cap the only uneven case is 3 players who prefer 2v1 to three solo trucks; 5 and 7 need XLR.)

**Recommended:** the handicap, with 2v1 allowed in v1. A short-handed truck draws customers at crew size ÷ largest crew size and earns proportionally more reputation and money per serve. Vanilla's player-count curve is not used. The sabotage option depends on a feature that isn't designed and has the favouritism problem the user named.

**Outcome:** accepted.

### Q13: who owns the buffer ring
**Recommended:** the owning team can walk on it and use it as scratch space in setup; everything on it is removed when service starts; the window customer stands on the ring tile outside the hatch; neighbouring rings never share tiles and have at least one lot tile between them.

**Outcome:** accepted.

### Q14: test lot arrangement
**Recommended:** trucks in one row, hatches facing the same open customer area, customers entering from the far edge; the vanilla fixed camera frames the whole lot, which keeps v1 independent of XLR's follow camera.

**Outcome:** accepted.

### Q15: patience mechanics
**Recommended:**
- the line bar runs only while someone waits behind the window customer and resets each time the line advances;
- on line-bar expiry the customer who has waited longest in line leaves, the truck loses 10 and the bar resets;
- on window-bar expiry the window customer leaves, same penalty;
- a leaving customer has a 35% chance (config, 25 to 50) of joining the back of another truck's line, otherwise leaves the lot;
- a transferred customer lost again costs that truck 5 and always leaves;
- only the two bars are drawn.

**Outcome:** accepted.

### Q16: sudden death details
**Recommended:** only the trucks tied for highest reputation take part, the rest are eliminated at the end of the final day; it starts after a normal setup phase; reputation is frozen and hidden; customers arrive continuously and patience shrinks by a fixed percentage every 30 seconds; any lost customer eliminates that truck at once; with three or more it runs until one is left.

**Outcome:** accepted. No value was set for the patience step.

### Q17: recipe choice in the HQ lot
**Recommended:** copy the vanilla dish pedestals. A recipe table holds one card per dish, each parked truck has a pedestal, and carrying a card to it makes the dish physically unavailable to others. A crewed truck with no recipe blocks the start.

**User:** "To prevent issues, see if we can prevent other players from stealing a recipe that has already been placed (only allow the player who placed it at a truck to pick it back up). Agreed other points."

**Outcome:** accepted with the owner lock. Note the wording "see if we can": the lock is wanted, and its feasibility hasn't been checked.

### Q18: shop numbers
**Recommended:** 3 blueprints per truck per night, vanilla prices and reroll cost, vanilla starting money, unbought letters gone at day start.

**User:** "Make sure re-roll costs are per truck, otherwise good"

**Outcome:** accepted. Each truck's reroll cost climbs separately.

### Q19: truck colours
**Recommended:** no duplicates; each parked truck has a distinct default stripe (red, blue, yellow, green) so a match is playable without touching the picker; the stripe is the team's colour in the HUD.

**Outcome:** accepted.

### Q20: dev match with empty trucks
**Recommended:** uncrewed trucks take no customers and have no patience bars; their reputation changes only through dev buttons (set, +10, −10, eliminate); customer volume counts crewed trucks only.

**Outcome:** accepted.

### Q21: how a team sets its stripe colour
Added mid-round when the research came back.

**Recommended:** the paint interaction (Act on the parked truck cycles the hue, skipping colours other trucks hold), over the captain's colour or a custom menu.

**User, first:** "Hold Q21 for the moment, I will have more on that next." **Then:** "the proposal will have to stop with 'we'll see if there is a vanilla color picker'. If there is, we're done, otherwise, we'll probably go with A."

**Outcome:** conditional. Check for a vanilla colour control at the next decompile. If one exists, use it. If not, the paint interaction, which the user called probable rather than certain.

### Added by the user
"Allow players to name trucks during setup, like how in a normal run the restaurant can be named." Followed up in Q22.

## Round 3

### Q22: truck naming
**Recommended:** a nameplate on the truck usable both in the HQ lot and in any setup phase, default "Truck 1" to "Truck 4".

**User:** "not the time in the HQ lot, but before each round when objects are movable and such. the names should be puns on the food names, depending on the recipe, just like how the restaurants work. It would be really awesome if the names were puns on the recipe and the fact that it is being done in a truck!"

**Outcome:** naming only during setup phases, not in the lobby. Default names are puns on the recipe and on being a truck, not "Truck N". The user was noticeably keen on this. How the lists are made was settled in Q34.

### Q23: do harder recipes earn anything extra?
**Recommended:** keep +1 flat and let the higher vanilla dish price be the reward; add a patience bonus only if playtests show everyone picking the easiest dish.

**User:** "probably need some kind of patience bonus. harder recipe -> better food -> more willing to wait for food; that's my idea of the logic"

**Outcome:** the patience bonus is in from the start, not held back. Reputation stays +1 flat. Size and reach settled in Q33.

### Q24: closing time and the gap between days
**Recommended:** no new arrivals after closing time; customers in a line stay until served or lost; skip the vanilla summary popup, show a short banner with each truck's day result, then start the setup timer for everyone at once.

**Outcome:** accepted.

### Q25: practice mode
**Recommended:** disabled in RR matches, because it is global and untimed.

**User:** "I suppose practice mode does conflict. we can nix practice. makes our other mod to set grabbers outside of practice mode a lot more important."

**Outcome:** disabled. The remark about AP2's grabber editing led to Q35.

### Q26: when a truck is eliminated
**Recommended:** its customers leave the lot rather than flooding the survivors with a penalty burst they didn't cause; the truck goes dark and stays in place, greyed in the HUD; its players get the vanilla free camera with interaction off until the match ends.

**Outcome:** accepted. This reverses the earlier plan to send the line to other trucks.

### Q27: disconnects and late joiners
**Recommended:** a truck that loses a player carries on with the handicap recalculated; a truck with no players is eliminated; a reconnecting player returns to their truck if it is still running; anyone else joining mid-match spectates; in the lobby, a recipe card whose placer leaves returns to the table.

**Outcome:** accepted.

### Q28: where match settings live
**Recommended:** the existing RR preferences menu, host only, with a sign in the HQ lot showing the values. An in-world settings board can come with the location selector.

**Outcome:** accepted.

### Q29: after the match
**Recommended:** results show placement order with each truck's name, colour, final reputation, customers served and customers lost; then everyone returns to HQ; no remembered teams, no rematch button.

**Outcome:** accepted.

### Q30: HUD during a match
**Recommended:** a top strip with one entry per truck (name, stripe colour, reputation bar, line length), the day number out of the final day, the setup timer or countdown; own money where vanilla shows it; never opponents' money.

**Outcome:** accepted.

### Q31: autosave
**Recommended:** the vanilla morning autosave is off in RR runs, so a match never lands in the normal save slots and quitting abandons it. This is the switch that changes when saves are revisited.

**Outcome:** accepted.

### Q32: the name
**Recommended:** make "Rolling Rivals" final.

**User:** "it's a working name, we can change it later. no problem"

**Outcome:** still a working name. Don't treat it as final in docs.

## Round 4

### Q33: size and reach of the patience bonus
**Recommended:** both bars (window and line); +15% per star above 1; in config; first thing to tune; sudden death keeps the bonus.

**Outcome:** accepted.

### Q34: where the pun names come from
**Recommended:** the agent drafts 5 to 8 puns per recipe once the GameData dump gives the final pool (examples given: "Patty Wagon" for burgers, "Wok and Roll" for stir fry); the user approves or replaces them; a truck gets a random one from its recipe's list at match start with no two trucks sharing a name; a team can overwrite it at the nameplate in any setup phase.

**Outcome:** accepted. The user's approval of the lists is part of the process.

### Q35: AP2 alongside RR
**Recommended:** recommended, not required. Without AP2, smart and rotating grabbers stay unconfigured. When AP2 is present, RR's shop filter removes Plate Return, Garbage Disposal and other dish-related appliances. The README states the recommendation.

**Outcome:** accepted.

### Q36: readying up inside the match
**Recommended:** a marked 2-tile ready pad on each truck's apron; a team is ready while all its crew stand on it; when every running truck is ready the countdown starts and the rest of the timer is skipped.

**Outcome:** accepted. This moves the ready pads of the old Q-G from the lot to the aprons.

### Q37: revised milestones
**Recommended:** milestones A to H as listed in the roadmap, with v1 being A through H and the first two-player playtest at the end of D.

**Outcome:** accepted.

### Q38: recording this
**Recommended:** edit the three existing docs.

**User:** "deliverable is a new roadmap file encoding all of the decisions and context we have arrived at in this chat. create a secondary file with the full chat context for the implementation agent."

**Outcome:** the new [ROADMAP.md](ROADMAP.md) and this file. The older docs were left as they are apart from a one-line pointer to the new roadmap.

## Things the implementation agent should not assume

- **Sizes are provisional.** The user said to expect changes to the truck, apron and ring after players have been in the test trucks.
- **Saves are deferred, not cut.** The user asked for them to be revisited.
- **The name is a working name.**
- **The recipe-card owner lock was phrased "see if we can".** If it turns out to be impractical, go back to the user rather than dropping it quietly.
- **The stripe colour choice is conditional** on a decompile. The paint interaction is the likely fallback, not a settled one.
- **Locations are the user's to design.** They said "We can discuss different scenes later." Don't design the selector or the locations ahead of that conversation.
- **Several numbers have no decided value**: the base customer rate and its daily increase, and the sudden-death patience step. The handicap ratios are a starting formula. All are in config and meant to be tuned in playtests.
- **Nobody sits out.** Any start rule that leaves a player without a truck is wrong.
- **Eliminated players must not be able to interact with anything.** The user asked for this to be assured, so test it.
- **Game code can't be read from the Mac.** Decompiles happen on the Windows machine.

## Working practice (carried over from the earlier handoff notes)

- The user tests in game and reports with screenshots. Each round goes: diagnose → fix → `./build.sh deploy` → user tests.
- Build only through `build.sh` (Docker). Don't run toolchains on the host.
- Read `Player.log` first when a bug is reported. RR logs with the `[RR]` prefix.
- Commit only when the user asks.

## v0.2 session (2026-11-30, after the first playtest)

The result is [ROADMAP_v0.2.md](ROADMAP_v0.2.md). The user accepted the recommendations unless noted below.

- **Sudden-death spawns.** The proposed linear-then-exponential curve was turned down for something simpler: linear to one customer every 5 s at minute 5, then to every 1 s at minute 10, then held.
- **Sudden-death patience.** The user wants patience to drop on the same schedule (100% → 50% → 15%), so that serving eventually becomes impossible and the mode forces a loss. The 30-second step is dropped.
- **Shop pool.** No plate items, and only the plain Sink kept (there are no plates to wash). The to-go container stack is added to the pool. Duplicate letters are allowed.
- **Readying.** It uses vanilla's real flow: press ready, get a checkmark; when everyone is ready the meter fills, then 3-2-1. Vanilla's flow is a press, not a hold.
- **Reroll.** +1 per reroll; the cost never resets during a match.
- **Angry customers in sudden death.** The user replaced "100% transfer" with redistribution on elimination: the eliminated truck's whole line is dealt round robin to the remaining trucks, and this repeats on each later elimination. It applies **only in sudden death**. Normal days keep the 35% transfer and the line-leaves-on-elimination rule.
