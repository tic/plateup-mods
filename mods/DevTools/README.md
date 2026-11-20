# DevTools

A PlateUp! mod (KitchenLib) that adds a **Dev Tools** tab to KitchenLib's DevUI (**Ctrl+Shift+T**) for testing mods.

## Features

- **Spawn anything.** Lists every `Appliance` and `Item` in `GameData`, vanilla and modded, with a search box. The list is read from `GameData` when the tab first opens, so GDOs added by other KitchenLib mods (such as [PlateReturn](../PlateReturn/)) show up with no changes here. Use **Refresh list** after loading new mods.
  - Appliances drop a free blueprint letter at your feet.
  - Items are created in your hands. Your hands must be empty.
- **Restart day.** Reloads the start-of-day autosave, the same as leaving to HQ and walking back into the restaurant. It works only inside a restaurant.

Host only. With several players, items go to the first player entity.

## Building

Same as PlateReturn, in Docker through the shared [../build-mod.sh](../build-mod.sh):

```bash
cp env/.env.template env/.env   # set PLATEUP_DIR and KITCHENLIB_DIR
./build.sh                      # -> bin/DevTools.dll
./build.sh deploy               # build and copy to <PLATEUP_DIR>/Mods/DevTools/
```

At runtime it needs **KitchenLib** and **Harmony** from the Steam Workshop.

## How it works

- Spawn list: `GameData.Main.Get<Appliance>()` / `Get<Item>()`. Blueprints use `KitchenLib.Utils.SpawnUtils.SpawnApplianceBlueprintAtPlayer(id, 0f, forcePrice: 0)`. Items are an entity with `CCreateItem { ID, Holder = player }`, which the vanilla `CreateNewItems` system turns into an item and puts in the holder.
- Restart day: creates a `CRestartDayEvent` entity, the same event the game-over "restart day" offer uses. The vanilla `RestartDay` system (`Kitchen.RestaurantMode`) handles it by calling `TransitionUtilities.StartTransition(SceneType.LoadFullAutosave)`. `RestartDay` is a `RestaurantSystem` (it requires `SKitchenMarker`), so an event created at HQ would sit there and fire on the next restaurant load. The menu refuses unless `GameInfo.CurrentScene == SceneType.Kitchen`.

## Conductor compatibility

This project opts out. It is a game mod, not a service. Do not add it to `meta/conductor/config/projects.json`.
