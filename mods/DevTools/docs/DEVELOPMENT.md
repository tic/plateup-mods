# DevTools

A PlateUp! mod (KitchenLib) that adds a **Dev Tools** tab to KitchenLib's DevUI (**Ctrl+Shift+T**) for testing mods.

## Features

- **Spawn anything.** Lists every `Appliance` and `Item` in `GameData`, vanilla and modded, with a search box. The list is read from `GameData` when the tab first opens, so GDOs added by other KitchenLib mods (such as [AutomationPhase2](../../AutomationPhase2/)) show up with no changes here. Use **Refresh list** after loading new mods.
  - Appliances drop a free blueprint letter at your feet.
  - Items are created in your hands. Your hands must be empty.
- **Restart day.** Reloads the start-of-day autosave, the same as leaving to HQ and walking back into the restaurant. It works only inside a restaurant.
- **Give money.** **+100**, **+1000**, or type a whole number (negative subtracts) and press **Add**. Works only inside a restaurant; the total is clamped at 0.

- **Dummy players.** **Add dummy player** / **Remove last dummy**, with the current player count (and how many are dummies). Works in the HQ and in a restaurant. A dummy is an idle player that joins through the game's own player manager, so everything that counts players sees it: player index and limit (including XLRestaurants' raised limit), HQ spawns and bunk beds, the customer curve, cameras. Removing one in the HQ frees its index, so XLR's bunk bed for that room reverts. Each dummy gets a colour no other player is using when one is free (re-checked when a real player changes colour).

Host only. With several players, items go to the first non-dummy player entity.

## Building

The mod's id and version live in `mod.json` and are stamped into the DLL at build time (product version `X.Y.Z+dev.<commit>`; see [../Directory.Build.targets](../../Directory.Build.targets)). Record user-visible changes in [CHANGELOG.md](../CHANGELOG.md) under `[Unreleased]`.

Same as the other mods, in Docker through the shared [../build-mod.sh](../../build-mod.sh):

```bash
cp env/.env.template env/.env   # set PLATEUP_DIR and KITCHENLIB_DIR
./build.sh                      # -> bin/DevTools.dll
./build.sh deploy               # build and copy to <PLATEUP_DIR>/Mods/DevTools/
```

At runtime it needs **KitchenLib** and **Harmony** from the Steam Workshop.

## How it works

- Spawn list: `GameData.Main.Get<Appliance>()` / `Get<Item>()`. Blueprints use `KitchenLib.Utils.SpawnUtils.SpawnApplianceBlueprintAtPlayer(id, 0f, forcePrice: 0)`. Items are an entity with `CCreateItem { ID, Holder = player }`, which the vanilla `CreateNewItems` system turns into an item and puts in the holder.
- Restart day: creates a `CRestartDayEvent` entity, the same event the game-over "restart day" offer uses. The vanilla `RestartDay` system (`Kitchen.RestaurantMode`) handles it by calling `TransitionUtilities.StartTransition(SceneType.LoadFullAutosave)`. `RestartDay` is a `RestaurantSystem` (it requires `SKitchenMarker`), so an event created at HQ would sit there and fire on the next restaurant load. The menu refuses unless `GameInfo.CurrentScene == SceneType.Kitchen`.

- Give money: reads and writes the `SMoney` singleton (`Kitchen.SMoney { int Amount }`, the run's coin total, same one vanilla `ProvideTreatMoney` adds to) through an `EntityQuery` on the default world. Refused unless `GameInfo.CurrentScene == SceneType.Kitchen`.

- Dummy players (`src/DummyPlayers.cs`, an `IModSystem`; menu clicks are queued and handled in its `OnUpdate`):
  - Join: `PlayerManager.GetPlayer(id, out player, create_if_missing: true, DummySource)`, the same call vanilla uses for local players (`GameCreator.InstantJoinDefaultPlayers`), then an input update carrying `GameStateRequest.InstantJoin` through `PlayerManager.HandleNewInputData`, which runs `Player.CompleteJoining`. The index comes from vanilla `GetLeastUnusedIndex` (so XLR's `MaxPlayers` patch applies; at the limit the add is refused). New players get `CUnplacedPlayer` and the vanilla spawn systems place them by `CPlayer.Index` markers.
  - Identity: `CPlayer.InputSource = 0x0D0D0D0D` (no real source uses it), IDs from `0x0D0D0000` up (`CPlayer.ID` must be unique, see `RemoveDuplicatedPlayers`). Nothing is added to `Players.Main` (profile/UI metadata); `Players.Main.Get` returns a default `PlayerInfo` for unknown IDs, so name labels show the default.
  - Keep-alive: vanilla disconnects an `Active` player after 15 s without input (`Player.DeactivationProgress`). Each frame the system sends every dummy an empty input update, as a connected idle remote machine would. Dummies are found each frame by `InputSource`, so they survive scene changes and save reloads.
  - Remove: an input update with `GameStateRequest.Disconnect` (highest index dummy first), the vanilla leave path (`PlayerManager.DisconnectPlayer` -> `CDisconnectPlayerEvent` -> `RemovePlayers`, which returns any held item).
  - Colour: vanilla `Player.StartJoining` gives a new player `CPlayerColour = PickOptimalColour()` (first of 4 hues, S/V 0.75, whose hue isn't within half a step of any `Players.Main` profile colour); real players' colours are then overwritten by their profile colour via `CSetPlayerProfile`, and the colour selector appliance (`ChangeColour`) shifts hue by 0.05. Duplicates are not prevented. Dummies have no profile, so they all got the same colour. Each frame the system checks every dummy (lowest index first) against the `CPlayerColour` hues of real players and earlier dummies; on a clash (circular hue distance < 1/16) it sets the first free hue of an 8-hue palette (S/V 0.75). Real players are never changed; with no free hue the dummy keeps its colour. `CPlayerColour` is host-authoritative and reaches clients through the normal views, like `ChangeColour`.
  - Saves: dummy `CPlayer` entities can be written into a save like any player, but `PlayerManager.AfterLoading` destroys every saved player entity and recreates the players present *before* the load, so dummies never come back from disk; they only carry across loads within the session (e.g. restart day). Quitting to the main menu drops them.
  - The customer schedule counts players at day start (`CreateCustomerSchedule`), so add dummies in the HQ or before the next day. XLR's `ExtraHQSpawns` runs on the HQ's first frame, but its markers persist, so dummies added later still spawn in the right bedroom.
  - No hard dependency on XLRestaurants: it only uses vanilla APIs.
