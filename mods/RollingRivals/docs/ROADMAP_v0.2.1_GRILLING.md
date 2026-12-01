# Rolling Rivals: v0.2.1 design session

Context for [ROADMAP_v0.2.1.md](ROADMAP_v0.2.1.md): the conversation it came from, 2026-12-01. It was run as a grilling: rounds of numbered questions, each with a recommendation, followed by the user's answers. Where a round's answer disagrees with the roadmap, the roadmap wins.

## Starting brief (user)

- **Cards.** Use a mechanic like Turbo, where a card is issued every day. Day 1 gets no card, and cards should mostly be easier ones. RR will need many custom cards. Ideas raised in chat:
  - per-team cards, or "each team gets a random recipe mod", or pick between 2;
  - the observation that "basically any recipe modification torpedoes the run";
  - a single modifier of the day that applies to every team, shown before setup.

  Example cards, grouped by rarity:
  - Common: Good Marketing (+20% customers), Promotion Code (some customers pay half).
  - Uncommon: Hot Potato (angry customers always move to another truck), The Great Equalizer (every team set to 50 reputation), Rain or Shine (bad weather guaranteed).
  - Rare: High Stakes (reputation loss ×3, gain ×10), Faulty Equipment (0.8× operation speed), Food Snobs (some fed customers leave angry, −5 reputation, can't drop a truck below 25), Nothing Under the Sun (appliances outside the truck don't work).
  - Unsure: Lost Customers (customers occasionally order from other menus), AC's Out (players overheat inside the truck; hard to build), Catering Job (no payment up front, 500 gold at the end of the day, −100 per angry customer).

  The user then proposed an alternative model:
  - cards stack, reaching 5 by day 6;
  - cards are grouped by difficulty instead of rarity: day 1 none, days 2 and 3 easy, day 4 easy or medium (50/50), day 5 medium, day 6 hard or extreme (90/10), day 7 none;
  - easy cards can be drawn alongside any card and can stack with copies of themselves;
  - other cards can exclude each other and are drawn at most once.
- **Blueprint letters** show appliances unrelated to the truck, such as a brownie tray in a hot dog truck.
- **The reroll sign** should sit outside the buildable area, behind the truck.
- **Constraining players to their own trucks** during setup.

## Facts found before round 1

From ROADMAP_v0.2.md:
- Off-menu letters come from v0.2-A deliberately ignoring day and card gating in the letter pool, which was a fix for repetitive letters in the playtest.
- The reroll sign sits on the apron's back row.
- Confinement exists in code but is off (`confinePlayers` 0) so that everyone can reach the shared dumpster.

## Round 1

1. **Card model:** stacking by difficulty. **Agreed.**
2. **Scope:** the same card for every team. Recipe mods are left out of the card set. **Agreed.**
3. **Reveal:** at the start of setup, then kept in the HUD. **Agreed.**
4. **Day 7:** this stood for sudden death. Sudden death keeps all current cards and adds none of its own. Instead it always gets a fixed Sudden Death card, with context in the pause menu's Cards section.
5. **Letter pool:** generic appliances plus the truck's own menu. **Agreed**, with a related idea to follow (opt-in variants, below).
6. **Reroll sign:** moves to a ring tile behind the truck that isn't a letter slot. **Agreed.**
7. **Confinement:** agreed in principle, and the details were settled in round 2.

The user also added two things:
- Each truck starts with **2 counters** instead of 1.
- **Opt-in recipe mods.** If a truck can build what a variant needs, customers will order it, and the truck gets a bonus for it.

## Round 2

1. **Ownership:**
   - During setup, rivals can't interact with another truck's appliances or letters in any way.
   - During service, rivals can't enter a rival truck or use any appliance inside it. They can take items from its window and use appliances outside it.
2. **Card types:** only permanent rules. One-shot cards are skipped for now.
3. **What each difficulty does:**
   - Easy cards are a mixed bag and only change values. Promotion-style effects stack by raising the frequency.
   - Medium and harder cards only make the game harder.
4. **Exclusion:** use tags, and make sure tags never block easy cards.
5. **Variant scope:** vanilla extras only. Sides and desserts are ignored for now; some dishes may need sides later to compete.
6. **Variant bonus:** more money. A separate idea on paper may change this.
7. **Variant rate:** 35%. Whether a truck can make a variant is checked at the start of the day, so players can opt out by removing appliances.
8. **Variant letters:** the providers and appliances variants need appear in letters, and only for the truck or recipe they apply to.
9. **Card ideas:** the user asked for a draft list with mostly easy cards, fewer medium and fewest hard or extreme. The list is in the roadmap.

A sub-agent then reported:
- The repo docs don't list each dish's extras. The expected list comes from vanilla knowledge and is recorded in the roadmap.
- The Hot Dogs kit ketchup may be the removed "Extra Ketchup" appliance.
- Weather in RR is whatever the HQ map had and has no documented gameplay effect.
- RR's menu filter already lets a truck's own dish extras through.

## Round 3

1. **Card list:** kept as drafted. Balance will be tuned after testing.
2. **Stacking:** additive. The floor and ceiling are undecided and may need revisiting after testing.
3. **Window theft:** stealing food from a rival's window is **intended** and stays in.
4. **Rival aprons:** apron items can be used by rivals during service, which makes the apron a danger zone: more space, at the risk of rival interference. Automation: Phase 2 grabber filter and rotation edits by rivals are blocked.
5. **Variant pick:** each customer rolls, and the variant is picked evenly among those the truck can make. **Agreed.**
6. **Variant cards on trucks that haven't opted in:** acceptable for now. The user will revisit this with an idea they're working on.
7. **Variant list:** get it from the game with a MechChef dump. **Agreed.**
8. **Rain or Shine:** dropped.

## Round 4

1. **Other match lengths:** stretch or shrink the schedule so the hard card always lands on the final day. **Agreed.**
2. **Keeping rivals out:** a per-team barrier at the back door, backed by an interaction block. **Agreed.**
3. **Grabbers:** block both AP2 edits and vanilla tap-Act rotation on any appliance a rival owns. **Agreed.**
4. **Eliminated players:** they can't interact with anything. **Agreed.**
5. **Variant check:** providers count if they're inside the truck or on its own apron. **Agreed.**
6. **Variant letter weight:** the same as other letters. **Agreed.**
7. **Second counter:** in the middle row next to the first. **Agreed.**
8. **Write-up:** milestones Fixes, Ownership, Opt-in variants and Cards, plus a **Star System** section at the end, left empty for the user's later proposal.

The user then asked for this to become a v0.2.1 roadmap, with this file as the record of the conversation.
