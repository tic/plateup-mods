# PlateReturn

A PlateUp! mod (KitchenLib) that adds a **Plate Return** blueprint: a red-matted workstation where customers drop off their dirty plates on their way out.

## Behaviour

- When a group gets up to leave, **each customer returns at most one plate**. Customers take turns claiming a slot at the **closest Plate Return they can walk to** (navmesh path length, any room) that still has space. Slots claimed by their tablemates count.
- Customers with a slot walk to their own return, which can differ between tablemates, drop their plate off, then leave. Customers without a slot walk straight out.
- The table's plates, including the last course's plate, which only appears after the group gets up, are handed to customers with a slot during the first 1.5 seconds. Plates beyond the number of those customers stay on the table. A customer who ends up with no plate leaves.
- A Plate Return holds **4 plates**. Plain dirty plates and leftover plates (`Plate - Dirty with food` / `with Bone`, from picky eaters) are both accepted and can be mixed.
- Slots claimed by customers still walking over are reserved, so players and other customers can't take them.
- Players use it like a counter. When it's empty they can set down one item of any kind. Once it holds a dirty or leftover plate, it takes plates only, up to 4. A return holding a non-plate item is skipped by customers. Players take items off the top of the pile.
- Customers who can't reach their return within 20 seconds drop their plate off anyway and leave.

The appliance is sold in the shop as a common, medium-priced blueprint (shop tags: Basic and Front of House).

## Building

Everything builds in Docker; you don't need a .NET SDK on the host.

```bash
cp env/.env.template env/.env   # then edit paths if your Steam library differs
./build.sh                      # -> bin/PlateReturn.dll
./build.sh deploy               # build and copy to <PLATEUP_DIR>/Mods/PlateReturn/
```

`env/.env` needs:

| Variable | Meaning |
| --- | --- |
| `PLATEUP_DIR` | Folder containing `PlateUp.exe` (the build references `PlateUp_Data/Managed/*.dll`) |
| `KITCHENLIB_DIR` | KitchenLib Steam Workshop folder (contains `KitchenLib-Workshop.dll`) |

At runtime the mod needs **KitchenLib** and **Harmony** (Steam Workshop items 2898069883 and 2898033283) to be subscribed.

## Testing in game

1. Run `./build.sh deploy`, then launch PlateUp.
2. Check `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\Player.log` for KitchenLib's load line and any exceptions mentioning `PlateReturn`.
3. Also deploy [../DevTools](../DevTools/) (`../DevTools/build.sh deploy`). Start a run as host, press **Ctrl+Shift+T** to open KitchenLib's DevUI, open the **Dev Tools** tab, search for "Plate Return" and click it. A free blueprint letter drops at your feet. Open it, place the Plate Return, and play a day.
4. The **Plate Return** tab adds dirty or leftover plates to every placed return. **Dev Tools → Restart day** reloads the start-of-day autosave, so you can retry without relaunching.

## Layout

- [build.sh](build.sh): thin wrapper around the shared [../build-mod.sh](../build-mod.sh).
- [src/Mod.cs](src/Mod.cs): KitchenLib entry point that registers the appliance.
- [src/PlateReturnAppliance.cs](src/PlateReturnAppliance.cs): the appliance GDO, its properties, and the prefab cloned from the vanilla Workstation.
- [src/Systems/](src/Systems/): ECS systems for customer trips, player placement, and the top-of-pile pointer.
- [docs/GAME_INTERNALS.md](docs/GAME_INTERNALS.md): the vanilla systems this mod hooks into, found by decompiling the game.

## Conductor compatibility

This project opts out. It is a game mod, not a service: there is no container to run, and the output is a DLL copied into the local PlateUp install. Do not add it to `meta/conductor/config/projects.json`.
