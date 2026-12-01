# Advanced Restaurant Mechanics

**New tools for running the floor.** Rewind a bad day, keep customers coming without the wait, and see every outstanding order at a glance.

> **Status:** built, not yet tested in game.

## Time Machine

Had a day go up in flames? **Go back and try again.**

- A desk with a microwave and a flux capacitor on top. It isn't sold in the shop: research a **Teleporter** blueprint to get one (and research it again to turn it back).
- Press **Act** during service to start a 10-second countdown. The microwave closes, its insides pulse purple and green, and when the timer runs out **the day restarts from the beginning**.
- Changed your mind? Press Act again before the countdown ends to cancel.
- Time travel isn't free: the first trip costs **250**, and each trip after that costs **250 more**, for the rest of the run. The next fee is always shown on a placard hanging from the desk.
- In practice mode you can run a free dry run to see how it works.

## AI Booking Desk

**A robot receptionist that never stops booking.**

- Whenever nobody is walking up or waiting outside, it calls in the next group from the day's schedule, so there's always about one group on the way.
- Every booking rings the phone and pays a small call-in bonus straight away.
- Booked customers are a little less patient (15% less) and are shaded **grey** so you can spot them. Each one costs a small fee when they arrive.
- **Hold Act** to switch it off and on. The robot's eyes go dark when it's off, and it remembers its setting between days.
- Costs **60** from the Office upgrades, or research it from any desk. Research can turn it back into a regular desk too.

## Order Display

**Every dish you owe, on one screen.**

- Hang it on a wall like a painting. It covers the room it's in.
- Stand in that room and a row of dish icons appears across the top of the screen, each with a count: two burgers, three salads, one side of fries…
- Different toppings get different icons, and sides and extra condiments show up separately.
- The most urgent dish comes first. The wall screen itself shows the top order too.
- The row uses the game's own panels and font.
- In co-op, everyone in the room gets their own view.
- With [Chef View](../ChefView/) in first person, the row steps aside for Chef View's ticket rail, which shows the same orders table by table. It comes back when you peek at the overhead view. The wall screen keeps working.

## Turn on only what you want

Every feature has its own switch under **Options → Mod Preferences → ARM Features**. Your choices lock in when a run starts.

## Requirements

[KitchenLib](https://steamcommunity.com/sharedfiles/filedetails/?id=2898069883) and [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2898033283) from the Steam Workshop.

Building, testing and the exact rules for each feature: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
