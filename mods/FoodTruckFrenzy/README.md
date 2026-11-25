# Food Truck Frenzy (FTF)

PvP game mode for PlateUp!: 2 to 4 food trucks, each run by a team, compete for the same customers. Reputation is each truck's health bar and the last truck running wins. Design and milestone plan: [docs/ROADMAP.md](docs/ROADMAP.md). Why each decision was made: [docs/ROADMAP_GRILLING.md](docs/ROADMAP_GRILLING.md). Game internals research: [docs/RESEARCH.md](docs/RESEARCH.md).

**Status: early scaffolding, not playable yet.** What is built and what is planned is tracked in the "Milestones" section of [docs/RESEARCH.md](docs/RESEARCH.md).

## Trying it (dev)

**Parking lot (M1, built, not yet checked in game).** When the host has FTF installed, the big roll-up shutter on the loading bay's outer (left, -x) wall is opened for everyone and leads to a parking lot built onto the HQ: it runs along the HQ's whole -x wall (front to back) and reaches `parkingLotDepth` tiles out (config, default 9), with asphalt, painted bays and arrows, a chain-link fence on its three outer sides, a strip of trees and bushes beyond the far fence, and a camera that follows players out. Walk back in to return; there is no scene change. The small arched glass door between the loading bay and the workshop (the layout's `GarageDoor` feature) is left alone. Nothing can be launched from the lot yet (ready pad and save list come later). `Player.log` shows `[FTF] Parking lot (host): exit search`, `[FTF] Parking lot built ...`, `[FTF] Parking lot view built ...` and `[FTF] Shutter probe ...`. Details: [docs/RESEARCH.md](docs/RESEARCH.md) section 1b.

There is no FTF launch area yet. As a stand-in, turn on **Mod Preferences → FTF Features → "Next run is an FTF match (dev)"** in HQ, then start a normal run. That run then:

- deals no cards (every end-of-day card option is dropped),
- ignores vanilla lives (reputation replaces them),
- leaves no dirty plates, cups or bowls (to-go serving; restored when you leave the run),
- tracks one reputation bar per truck, and ends the match as soon as one truck is left.

KitchenLib's DevUI (Ctrl+Shift+T) has a **Food Truck Frenzy** tab: truck status, buttons that fire served and walk-away events per truck, and a recipe-pool listing. Customers aren't assigned to trucks yet, so the buttons are the only way to move reputation for now.

Tunable numbers (truck count, reputation, penalties, max recipe stars, setup length) live in KitchenLib's preference file for `gmf.foodtruckfrenzy.config`.

## Build

```sh
./build.sh          # build in Docker; output bin/FoodTruckFrenzy.dll
./build.sh deploy   # build and copy into <PlateUp>/Mods/FoodTruckFrenzy/
```

Copy `env/.env.template` to `env/.env` and set the paths first (`HARMONY_DIR` is needed: the HQ layout-view patch in `src/Lobby/GarageDoor.cs` uses Harmony, so the Harmony workshop item must be installed in game too). See [../build-mod.sh](../build-mod.sh).

## Layout

- `src/Mod.cs`, `src/FTFFeatures.cs` (run lock via [../ModCommon/](../ModCommon/)), `src/FtfConfig.cs`
- `src/Lobby/`: the parking lot outside the loading bay's roll-up shutter. `ParkingLot.cs` (host: finds the loading bay's exterior wall, appends the lot room to the HQ floorplan, camera bound points), `GarageDoor.cs` (every client: door and exit log, builds the lot view), `ParkingLotView.cs` (asphalt, paint, chain-link fence, removes the wall pieces at the opening), `ShutterProbe.cs` (hides the shutter parts of the `Loading Bay Decorations` view only, builds the rolled-up coil, header and rails, logs the loading bay's exterior)
- `src/Match/`: match and truck entities, reputation rules, walk-away handling, elimination and match end, vanilla lives suppressed, dev menu
- `src/Cards/RemoveCards.cs`: no cards in FTF
- `src/Recipes/RecipePool.cs`: the recipes a truck can bring
- `src/ToGo/ToGoServingware.cs`: no dirty servingware during a match

## Conductor compatibility

This project opts out. It is a game mod, not a service: there is no container to run, and the output is a DLL copied into the local PlateUp install. Do not add it to `meta/conductor/config/projects.json`.
