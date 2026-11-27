# Mod Roadmap: Design Grilling Log

A record of the design session behind [MOD_ROADMAP.md](MOD_ROADMAP.md). The roadmap says **what** was decided. This file says **why**, and lists the options that were turned down or reversed, so the same arguments don't need to be had again. If the two files disagree, the roadmap wins.

## Source material

The ideas came from a chat between two players (User A and User B):

- **Leftovers:** there's no automated way to clear leftover plates. Ideas: scrape them into the trash with a portioner, or a sink with a garbage disposal.
- **A family of add-ons** like the gas valve: garbage disposal (next to one sink, wash takes 20% longer), grease trap (prevents mess from one appliance), fume hood (prevents fires on one appliance).
- **Editing rotating and smart grabbers in build mode,** outside practice mode. This was User A's biggest ask. Suggested UI: tabs "All | Raw | Ingredients | Meals | Toppings | Other" plus a "show items not in scenario" checkbox.
- **Grabbers that pull from full trash bins.**
- **A mod for more players.**
- **Order Display:** a condensed view of the active orders.
- **Time Machine:** a paid restart of the day, priced so it doesn't feel like cheating, with the price rising each use.
- **AI call assistant:** keeps the restaurant booked without a line out the door. Booked customers get a debuff, such as less patience.

Existing mods at the time: `mods/PlateReturn/` (never released, already accepted leftover plates) and `mods/DevTools/` (includes a "Restart day" using `CRestartDayEvent`).

## Decisions, in order

Each entry gives the question, what was decided, and the reason when there is one. "Accepted" means the user agreed to the agent's recommendation.

### Round 1: the collection as a whole

- **Q1 Packaging.** The user wanted to bundle features into themed mods, with a settings menu to turn each feature on or off. Their first grouping was an appliance add-on mod (absorbing PlateReturn), Automation: Phase 2 (AP2) and Advanced Kitchen Mechanics (AKM), plus a separate mod for more players. *Why:* players should be able to turn off one mechanic they think is overpowered, such as pulling trash out of bins, and still keep another, such as editing grabbers.
- **Q2 Balance.** Accepted: features that only change the interface can be pure quality-of-life. Anything that makes a run easier needs a cost on the vanilla scale.
- **Q3 What to cut.** Accepted at first: research More Players before building it, and cut the portioner idea. The portioner idea briefly came back (Q20) and was cut for good at Q35.
- **Q4 Disposal mechanic.** The user came up with the **pre-wash phase**: half the wash time, scaled the way washing scales, only for sinks (not the dishwasher), and no pre-wash if there's no disposal next to the sink. If the disposal is full, progress waits at 100%. The user asked the agent to find out how the wash basin scales with plate count. That couldn't be checked from the agent's machine because the game DLLs are on a Windows install, so it's left as research.
- **Q5** Accepted: keep both the grease trap and the fume hood.
- **Q6 Order of work.** Everything will be built, so the order doesn't matter.

### Round 2: taxonomy and the first pass at the disposal

- **Q7 Taxonomy.** The user moved PlateReturn, the fume hood and the grease trap **into AP2**. AKM keeps the Time Machine, AI booking and Order Display. The separate appliance add-on mod went away.
- **Q8 Scope of the toggles.** Accepted: the host's settings apply and are locked at the start of a run. The user added that players must be able to **see which features are on for the current run**.
- **Q9 Disposal capacity.** First answer: the same capacity as a bin, emptied as trash bags. **Reversed at Q38** once the disposal became a buffer of Food Scraps.
- **Q10 Leftover plate with no disposal.** The plate can be loaded but can't be washed. The agent added that it must be possible to take it back out, so conveyor-fed soaking sinks don't jam.
- **Q11** Accepted: pre-wash scales with the number of **leftover** plates only.
- **Q12** Accepted: the soaking sink runs pre-wash by itself.
- **Q13 More than one disposal.** The user chose to keep it simple: the **first disposal next to the sink that has room, checked clockwise from up**. This replaced the agent's "emptiest disposal first".
- **Q14** Accepted: the disposal is its own blueprint, not an upgrade of the sink.

### Round 3: details of each mod

- **Q15** PlateReturn was never released, so fold it into AP2 without keeping old saves working.
- **Q16** The panel showing this run's features lives in the **pause menu only**.
- **Q17 / Q18** Accepted: press Act during prep to edit grabbers, any player can do it, and the picker gets tabs, a search box and the checkbox.
- **Q19** Trash-grabbing doesn't work on the compactor bin, because it doesn't make bags.
- **Q20 Portioner** scraped leftovers off and left a dirty plate. This was later cut (Q35).
- **Q21 Fume hood** goes on top of an appliance and prevents fire completely. At Q28 it was clarified as a separate entity on that tile, like the floor protector.
- **Q22 Grease trap.** At first it covered every neighboring appliance. **Narrowed at Q29** to the one appliance it faces, because one trap in the middle of a cluster would be too strong.
- **Q23 Time Machine.** Priced like rerolls: starts at 250 and rises by 250 each use. The blueprint costs 1000. Because the reload restores the autosave, the fee and the use count have to be stored outside it.
- **Q24 AI booking.** The user designed the **AI Booking Desk**: a desk variant, 15% less patience, customers shaded gray, a fee of `ceil(day/5)` coins per customer.
- **Q25 Order Display.** The user redesigned it to cover a **room**: players in that room see a HUD sorted from left to right by lowest patience, and how many orders fit depends on screen width.
- **Q26** More Players targets 8.

### Round 4: follow-ups

- **Q27 → Q35–37.** Food Scraps was meant to make the objects fit together better. See the round 5 reversal below.
- **Q28** The fume hood is a separate entity, like the floor protector.
- **Q29** Accepted: the grease trap covers only the appliance it faces.
- **Q30** Accepted: the Time Machine's fee increase lasts for the **whole run**, it can be used only during service, and the fee is charged after the reload.
- **Q31** The AI Booking Desk can be a **free shop blueprint or researched** from any desk, the same as the other desk variants.
- **Q32** Accepted: the fee is charged per person when the group arrives, and booking stops if you can't pay.
- **Q33** Accepted: the Order Display shows only orders that have been placed, ranked by group patience, and only to players in the room.
- **Q34** Accepted: ModCommon is shared source compiled into each mod.

### Round 5: the disposal changed to a scraps buffer

The agent proposed scraping plates by hand at the disposal (Q36) and letting the disposal act as a bin that only takes food (Q37). The user **turned both down**: in vanilla you already dump leftovers into a bin by hand instantly, so a manual disposal adds nothing. The final model:

- The sink's pre-wash moves the leftovers off the plate into the disposal as **Food Scraps**. Players or grabbers then carry the scraps to a bin.
- **Q35** The portioner idea and the original idea of Food Scraps coming from the portioner are cut.
- **Q38** Accepted: the disposal holds **4** scraps. This replaces bin-layer capacity from Q9.
- **Q39** Accepted: Food Scraps is a normal item. It goes into any bin, including the compactor, as one layer, which makes a fully automated chain possible.
- **Q40** The user decided scraps **can be put back** into a disposal, but the disposal accepts **only** scraps.
- **Q41** Accepted: trash-grabbing and the disposal are separate features with separate toggles.

### Round 6: layout and naming

- **Q42–44** Accepted: the folder layout, the shop listings (Order Display uncommon, Time Machine rare, disposal uncommon), and this roadmap file.
- **Renames:** Advanced Kitchen Mechanics became **Advanced Restaurant Mechanics (ARM)**. More Players became **Restaurants of Texas (RoT)**, themed "everything bigger": up to 8 players and 2× the length and width.

### Round 7: Restaurants of Texas

- **Q45** Accepted: XL layout variants on the HQ map table, chosen per run, rather than scaling every layout. *Why:* a 4× floor area is miserable with 2 players.
- **Q46** Accepted: customer numbers keep rising past 4 players on the vanilla per-player curve, with no extra customers for size. *Why:* to avoid making it harder in two ways at once.
- **Q47** The user chose a **follow camera** over zooming out to fit.
- **Q48** v1 scope is players, restaurant size and **blueprint count**. Other "bigger" ideas are deferred.
- **Q49** Accepted: one extra blueprint in each planning phase in XL restaurants.
- **Q50** Accepted: 8 distinct player colors.
- **Q51** With several local players on one screen, the camera follows their midpoint and **zooms in as far as it can** while keeping all of them on screen. Online, each player's screen follows that player.

### Round 8: feedback on the roadmap

- **Order Display:** the user chose a **global tally** over grouping orders by table. Not knowing which table wants what is the downside. Sorting each meal by the most impatient group waiting for it was proposed by the agent and still needs confirming.
- **8 players:** the decision to assign distinct colors (Q50) was **reversed**. Players already pick a color in the lobby, so assigning one would be confusing.
- **Follow camera:** added a **bird's-eye toggle**, because a view of the whole restaurant is still useful.

### Round 9: Food Truck Frenzy (PvP)

The user's starting idea:

- Teams of 1 or 2 each run a food truck with a 3×5 area and recipes of 3 stars or fewer.
- Customers come alone, a truck seats 1, and food goes out the window.
- Setup is on a timer, followed by a 3-second countdown.
- Reputation acts as health: a small gain for each happy customer, a big loss for each angry one, who walks away to an opponent. A team at 0 is out, and the last truck standing wins.
- Everything is to-go, with no dishes. Irrelevant tech and anything "placed at a table" is removed.
- Decor becomes paint jobs and exterior decorations that change approachability and patience.
- The lobby's loading bay opens onto a parking lot with 4 trucks and a recipe table. A match starts when players are split evenly across the zones in front of the trucks.
- Each truck comes set up for its recipe and can be changed.
- Interfering with other trucks comes later.

Decisions:

- **Q52** A separate mod that requires **RoT** for more than 4 players. The agent proposed sharing the player-count code through ModCommon, and the user overrode that.
- **Q53** Teams are always the same size.
- **Q54** A match lasts several days. The user raised that cards would need reworking to work per truck, which led to Q59.
- **Q55–58** Accepted: customers choose trucks weighted by decor and line length; one recipe per truck with no repeats; interfering with other trucks is deferred; online first.
- **Q59** Accepted: dish cards are per truck, drawn from that truck's recipe pool. Shared difficulty cards apply to every truck automatically on a schedule. Per-truck difficulty cards are deferred.
- **Q60–64** Accepted: each truck has its own money and shop; the setup timer is chosen by the host before the match (default 2 minutes, the same every day); reputation starts at 100, is capped there, +1 per served customer and −10 per lost one, adjustable in config; eliminated players spectate; customer volume is a base rate per truck × the number of trucks still running.

## Not settled (research, not design)

See "Open research" in [MOD_ROADMAP.md](MOD_ROADMAP.md). None of these questions change the design. They decide how it gets built.
