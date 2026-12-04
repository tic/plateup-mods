# Rolling Rivals: v0.2.1 roadmap

Written 2026-12-01, from a design session that built on [ROADMAP_v0.2.md](ROADMAP_v0.2.md). The questions and answers are in [ROADMAP_v0.2.1_GRILLING.md](ROADMAP_v0.2.1_GRILLING.md).

This file changes [ROADMAP.md](ROADMAP.md) and [ROADMAP_v0.2.md](ROADMAP_v0.2.md). **Where they disagree, this file wins.** Anything not mentioned here stays as those files describe it.

Numbers below are starting values, meant to be config values in `RrConfig`, and will be tuned after playtesting.

## Milestones

Each milestone is tested in game before the next one starts. They run in this order.

| Milestone | Contents | Done when |
| --- | --- | --- |
| **v0.2.1-A** Fixes | Reroll sign behind the truck, letters relevant to the truck, Hot Dogs ketchup check, 2 starting counters | No off-menu letters; the reroll sign takes no apron tile |
| **v0.2.1-B** Ownership | Setup lock, back-door barrier, in-truck interaction block, window theft allowed, apron danger zone, eliminated players inert | Rivals can't touch a truck during setup or enter it during service, but can steal from its window and use its apron |
| **v0.2.1-C** Opt-in variants | Per-dish variant list from the game, start-of-day capability check, 35% variant orders, ×1.5 payment | A truck that builds a variant's providers gets variant orders; removing them stops it |
| **v0.2.1-D** Cards | Daily shared modifier cards stacking by difficulty, tags, Sudden Death card, pause-menu Cards section | A full match draws a legal card each day, and every card's effect is visible in play |
| **v0.2.1-E** Star System | _Proposal pending_ | — |

## v0.2.1-A: Fixes

- **Reroll sign.** Moves off the apron to a ring tile behind each truck, one that isn't a night letter slot. The apron tile it frees goes back to standing room or a kit tile. (Replaces the v0.2-D "reroll sign moved" placement.)
- **Letters relevant to the truck.** v0.2-A's wide pool ignored the menu, so a hot dog truck could be offered a brownie tray. A truck's pool is now **generic kit plus its own dish's appliances and providers**, including the providers its opt-in variants need (v0.2.1-C). Day and card gating stay off, so letters stay varied. Variant providers have normal weight.
- **Hot Dogs ketchup check.** The Hot Dogs kit includes `Source - Ketchup`, and the removal list has "Extra Ketchup" (`Source - Ketchup`, -965827229, front of house). Confirm they're different appliances, or that the kit is exempt.
- **2 starting counters.** Each truck starts with 2 counters instead of 1. The second goes in the kitchen's middle row next to the first. If it doesn't fit there, check the layout and decide before building.

## v0.2.1-B: Ownership

Replaces v0.2's "players walk freely". Players can still reach the shared lot and dumpster.

- **Setup:** rivals can't interact with another truck's appliances, letters, apron or anything else of that truck in any way.
- **Service:**
  - **Inside the truck.** A per-team barrier at the back door lets only the truck's crew in. A block on any rival interaction with appliances inside the truck backs it up.
  - **The window.** Rivals may take food from a rival's window or serving shelf. **Stealing is intended.**
  - **The apron is a danger zone.** Rivals may use appliances on a rival's apron during service: take items, place items, use them. In exchange, a team that builds on its apron gets more space. Rivals may **not** rotate grabbers (vanilla tap Act) or change grabber settings with Automation: Phase 2's controls on any rival-owned appliance.
- **Eliminated players** can't interact with anything.

## v0.2.1-C: Opt-in variants

Recipe modifications are opt-in: if a truck can make a variant of its dish, customers order it, and it pays more.

- **Scope.** Vanilla extras and modifications of each dish's main only. No sides or desserts for now. Some dishes may need sides later to compete.
- **Variant list.** Get the real list from the game. Extend the `rr-inventory` MechChef scenario to dump each pool dish's `CPossibleExtra` and `CAvailableIngredient` options, plus the providers they need. Then review balance per dish. Until then, the expected list from vanilla knowledge is: Burgers (cheese, tomato, onion), Pizza (mushroom, onion), Tacos (lettuce, cheese, tomato), Fajitas (onion), and Steak, Pies, Breakfast and Fish (unclear, card-based). Hot Dogs' condiments use removed front-of-house sources.
- **Capability check.** At the start of each day, a variant is enabled for a truck if every provider and appliance it needs is inside the truck or on the truck's own apron. Otherwise it isn't ordered that day. **Players opt out by removing the appliance.** Since the apron counts, a rival may take a provider from it.
- **Orders.** Each customer rolls **35%** to order a variant. If the truck can make more than one, the variant is picked evenly among them.
- **Payment.** A variant dish pays **×1.5** the base dish payment. This may change, depending on a separate idea the user is working on.
- **Letters.** Variant providers are part of the truck's letter pool (v0.2.1-A), and only for trucks whose dish they apply to.

## v0.2.1-D: Cards

A daily modifier card, inspired by Turbo's daily cards.

### How cards are drawn

- One card per day, the **same card for every team**, drawn by the host and shown at the **start of setup**. It stays listed in the HUD strip and in a **Cards section of the pause menu**.
- Cards **stack**: every card drawn stays in effect for the rest of the match.
- Every card is a **permanent rule**. There are no one-shot cards for now.
- **Schedule** for a final day of 6, which is the default:

  | Day | Card |
  | --- | --- |
  | 1 | none |
  | 2 | easy |
  | 3 | easy |
  | 4 | easy or medium (50/50) |
  | 5 | medium |
  | 6 | hard (90%) or extreme (10%) |
  | Sudden death | no new card; the fixed **Sudden Death** card is added at the setup of the ordinary night after the final-day tie (revealed like any new card), and its pause-menu entry explains sudden death |

- **Other match lengths.** Stretch or shrink the schedule so the hard or extreme card always lands on the final day. Day 1 and sudden death never draw a card.

### Rules for each difficulty

- **Easy cards** change values without changing how the game is played. They can be good, bad or mixed. They can be drawn alongside any card, can be drawn more than once, and **stack additively** (two copies of +15% give +30%). Effects like "some customers get half off" stack by raising the frequency. Stacked values have a floor and a ceiling, to be decided after testing.
- **Medium, hard and extreme cards** only make the game harder, and each is drawn at most once. Each carries **tags**: a non-easy card can't be drawn while another non-easy card with the same tag is in play. Tags never block easy cards.

### Draft card list

Weighted toward easy cards. Balance comes after testing.

**Easy** (effect per copy)
| Card | Effect | Leaning |
|---|---|---|
| Rush Hour | +15% customers | mixed |
| Slow Day | −10% customers, +10% dish payment | mixed |
| Promo Codes | 10% of customers pay half | bad |
| Big Tippers | 10% of customers pay double | good |
| Short Fuse | −10% patience | bad |
| Easygoing Crowd | +10% patience | good |
| Inflation | letters +15%, dish payment +10% | mixed |
| Tight Margins | −10% dish payment, rerolls −1 coin | mixed |
| Fickle Crowd | +15% chance a lost customer moves to another truck (base 35%) | mixed |
| Word of Mouth | +1 reputation per serve | good |
| Bad Reviews | +1 reputation lost per walk-away | bad |
| Adventurous Eaters | +10% variant order rate | mixed |
| Indecisive | customers take 10% longer to order | bad |

**Medium**
| Card | Effect | Tag |
|---|---|---|
| Faulty Wiring | appliances run at 0.9× speed | `speed` |
| Hot Potato | angry customers always move to another truck | `customers` |
| Food Critics | walk-away reputation loss ×2 | `reputation` |
| Price Gouging | letters +50% | `economy` |
| Lunch Rush | customers arrive in bursts instead of spread out evenly | `customers` |
| Picky Eaters | a variant order that walks away costs an extra 2 reputation | `variants` |
| Double Dipper | 25% of served customers move on to another truck (once each) | `customers` |
| Bad Neighbors | when a truck loses reputation, every other truck loses 2 (doesn't trigger itself) | `reputation` |

**Hard**
| Card | Effect | Tag |
|---|---|---|
| Faulty Equipment | appliances run at 0.8× speed | `speed` |
| Food Snobs | customers have a 5% chance to leave without eating or paying after being served; no reputation penalty, and they can move on to other trucks | `customers` |
| Sticky Situation | start the day with a medium mess on every free tile (kitchen and apron) | `mess` |
| Reputation Matters | trucks with lower reputation get fewer customers (100% at full, 50% at 0) | `customers` |
| Rough Start | trucks start each day with −10×D reputation (not below 1; not in sudden death) | `reputation` |
| Catering Job | no payment at the window; 500 coins at the end of the day, −100 per angry customer | `economy` |
| Skeleton Crew | patience −30% | `patience` |

**Extreme**
| Card | Effect | Tag |
|---|---|---|
| High Stakes | reputation loss ×3, reputation gain ×10 | `reputation` |
| Nothing Under the Sun | appliances outside the truck don't work | `speed` |

Cards that affect variants do nothing for a truck that hasn't opted in. That is accepted, and the design will revisit it alongside the user's pending idea.

**Shelved:**
- Rain or Shine: weather has no gameplay effect in RR, and a weather system isn't worth building for one card.
- The Great Equalizer: one-shot.
- Lost Customers: changes how the game is played.
- AC's Out: hard to implement.
- Per-team recipe-mod cards: replaced by opt-in variants.

## v0.2.1-E: Star System

_Left empty on purpose. The user will bring a proposal._
