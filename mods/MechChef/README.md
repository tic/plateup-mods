# MechChef

**A robot that plays PlateUp! so you don't have to.** MechChef is a test harness: a script (or a coding agent) can launch the game, play it, check the results and put everything back the way it was, with nobody at the keyboard.

Every screenshot in this repo's mod pages was taken by MechChef.

## Plays a whole session by itself

- Starts PlateUp!, skips the menus and drops straight into the HQ.
- Adds scripted players who walk with real physics, press buttons, pick things up and put them down.
- Starts seeded runs with any dish, so every test plays out the same way.
- Starts and ends days, speeds up time, and can switch off patience loss so a long test never ends in a game over.

## Checks its work

- Looks inside the game and reports exactly what's going on: players, appliances, customers, anything a mod adds.
- Waits for things to happen (a log line, a scene, a customer arriving) instead of guessing with timers.
- Takes screenshots along the way.
- Shows what it is doing in the game window while it plays: which scenario and step it is on, how many checks passed or failed, and how long it has been running. Screenshots stay clean.
- Ends each run with a clear pass or fail, and fails if the game logged an unexpected error.

## Leaves no trace

- Backs up your saves and game settings before each run and restores them afterwards, even if something crashes.
- Moves your other mods aside, loads only the mods the test needs, then puts everything back.
- Blocks achievements and leaderboards, and mutes the game.
- Does nothing at all unless it was launched by its own runner.

## Ready-made scenarios

There are scenarios for every mod in this repo, from a quick smoke test to full Rolling Rivals matches and Chef View camera checks. Several can run back to back in one game session, and several test runs can queue up safely.

## Not for players

MechChef is a development tool. Never upload it to the Workshop.

How to run it, write scenarios and the full command list: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).
