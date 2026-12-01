# Chef View (CV)

A PlateUp! mod (KitchenLib + Harmony) that lets you play service in **first person**, from your own chef's eyes. Working name. Design study and staged plan: [../../docs/FIRST_PERSON_PROPOSAL.md](../../../docs/FIRST_PERSON_PROPOSAL.md). Part of the collection in [../../docs/MOD_ROADMAP.md](../../../docs/MOD_ROADMAP.md), but standalone: it needs none of the other mods and works alongside any of them.

## How to try it (first play session)

1. `./build.sh deploy` (or copy `bin/ChefView.dll` to `<PlateUp>/Mods/ChefView/`). KitchenLib and Harmony must be subscribed.
2. Start PlateUp. Options → Mod Preferences → **Chef View** → **First person: On**.
3. Play solo, or with one player on your machine. Start a run. Prep/night stays top-down. **When the day starts the camera blends into your chef's head.**
4. Controls:

| | Keyboard + mouse | Gamepad |
| --- | --- | --- |
| Look | Mouse | Right stick |
| Move / strafe (relative to where you look) | WASD / arrows | Left stick |
| Grab / Act (aimed at the tile in front of where you look; it's outlined) | Left click / Right click (or P / O) | as vanilla (A or RT / X or LT) |
| First person off/on (off lasts until the next day) | **F5** | **hold right-stick click** |
| Peek at the overhead view while held | **Tab** | **RB** |
| Stand still | Space | LB |
| Free the mouse (look and cursor lock pause, cursor shown) | hold **Alt** | |

5. Along the top of the screen is the **ticket rail**: one ticket per seated group, lowest patience first. Each shows its phase, the dishes still owed, a patience bar, and an arrow pointing to the table. The queue is at the left, fires/burning at the right. Arrows at the screen edge point at urgent things out of view (ready to order, patience under a third, fire).
6. Please report on:
   - mouse/stick feel and sensitivity (Low/Normal/High in the menu);
   - comfort;
   - any judder when walking (the eye is smoothed between physics steps);
   - whether the ticket rail and peek are enough to run a day;
   - anything in a menu where the mouse cursor is missing (hold **Alt** to free the mouse at any time);
   - whether on-screen prompts (blueprint info cards, "hold to…" prompts) lag behind when you turn quickly.

   If you play online with a friend who doesn't run CV, ask how your chef looks to them: walking forward should animate normally; strafing glides without the walk animation (deliberate).

Settings (same menu, this machine only):
- each part on/off: target marker, readable indicators, indicators at eye level, ticket rail, edge markers, patience summary;
- field of view 60/75/90;
- look sensitivity;
- invert Y;
- snap facing to 45 degrees.

The toggle and peek are real controls, rebindable under Controls while the feature is on.

## What it does

- **Off by default.** With the First person preference off, every patch returns at once and nothing changes in play. Two things are always present, as with XLR's bird's-eye control: the CV controls ("First person", "Overhead peek") are added to every player's input map, so a binding can be saved, though nothing reads them; and the Mod Preferences page. The Controls menu shows their rows only while the feature is on.
- **Client-only.** Only the player who wants first person needs it. It adds no game data, saved components or network messages. The host and other players just see your chef turn to where you look and walk sideways. (Whether vanilla lets a client with a different mod list join is not yet checked.)
- **When first person is live:** in a restaurant, by day, with exactly one local player on this machine, not in crane mode, not toggled off, not peeking. Otherwise you get the normal camera (or XLR's follow camera if XLR is installed), with a short blend between the two.
- **Targeting:** the host picks Grab/Act targets from the stick vector clients send, read as a world direction. In first person CV sends the look direction instead, so you always act on the tile you look at, moving or not. A white outline marks that tile (on top of the counter or on the floor).
- **Looks:**
  - your own body is hidden (its shadow stays);
  - what you carry is drawn low in front of you;
  - the sky is blue by day instead of the game's dark backdrop;
  - order bubbles, patience bars, bells, progress bars, pings, event icons and coin/heart popups turn to face you. With "Indicators at eye level" (default) they are also lowered to just above their table/counter/customer, scaled with distance to keep a steady size on screen, and faded out when very close to the eye or beside/behind it; without it they only grow a little with distance (the old behaviour).
  - All of this exists only while the first-person camera renders and is undone the moment first person turns off.
- **HUD (ticket rail, edge markers):** drawn with vanilla's own UI pieces under its UI container (see GAME_INTERNALS "Native HUD"); IMGUI only if those can't be found. Built only from what this client's views already show. Hidden bubbles show "?", hidden or obfuscated patience stays hidden, so it never shows more than vanilla does. The dish pictures use the same technique as ARM's Order Display (copied into `src/Hud/DishIcons.cs`). It could later be shared through ModCommon.

## Compatibility

- **Rolling Rivals:** tested in an RR dev match. First person turns on by day for the one local player and Grab aims at the looked-at hatch. No special-casing. The ticket rail shows every customer group this client sees, the same as RR's vanilla camera.
- **XL Restaurants:** not tested in game. From the code: XLR only edits the vanilla camera's target group and zoom limits. CV's camera has a higher Cinemachine priority, so it wins while live, and XLR's camera takes over again when CV is off or peeking. No bindings clash (XLR: F6 / Select). An 8-player lobby with several local players simply keeps first person off.
- **ARM:** independent (no reference either way). Its wall Order Display is visible in first person. Its HUD row shares the top band with the ticket rail and stands down while this machine's rail is on screen: CV raises the process-wide flag `ModCommon.Hud.HudFlags.FirstPersonRail` (an AppDomain slot) every frame the rail is up. Peeking, overhead or the rail switched off: the row is back. Not tested in game.

## Building

The mod's id and version live in `mod.json` and are stamped into the DLL at build time (product version `X.Y.Z+dev.<commit>`; see [../Directory.Build.targets](../../Directory.Build.targets)). Record user-visible changes in [CHANGELOG.md](../CHANGELOG.md) under `[Unreleased]`.

Same as the other mods, in Docker through the shared [../build-mod.sh](../../build-mod.sh). Needs `HARMONY_DIR` in `env/.env`.

```bash
cp env/.env.template env/.env   # then edit paths if your Steam library differs
./build.sh                      # -> bin/ChefView.dll
./build.sh deploy               # build and copy to <PLATEUP_DIR>/Mods/ChefView/
```

## Testing

- `Player.log` lines start with `[CV]`. `[CV] First person: on (...)` / `off (<reason>)` is logged on each change and every 30 s.
- Automated: [../MechChef/scenarios/](../../MechChef/scenarios/) `fp-probe.json` (stage 0 measurements, views), `fp-targeting.json` (movement, aim, grab/place/chop), `fp-off.json` (preference off = vanilla), `fp-service.json` (held item, marker, peek, sky, indicators, ticket rail, restore), `fp-rr.json` (with Rolling Rivals), `fp-smooth.json` (frame pacing, eye smoothness and the mouse cursor; recorder in [src/Testing/CVSmooth.cs](../src/Testing/CVSmooth.cs)). They drive the camera through the hooks in [src/Testing/CVTest.cs](../src/Testing/CVTest.cs) instead of a mouse.
- Only a person can judge: feel, comfort, judder, how a second online player sees you.

## Layout

- [src/Mod.cs](../src/Mod.cs): KitchenLib entry point.
- [settings.json](../settings.json): every CV setting (feature toggles and camera). [src/CVSettings.cs](../src/CVSettings.cs): reads them through ModCommon `ModSettings` handles; the "Chef View" page is generated from the file.
- [src/Eye/](../src/Eye/):
  - `EyeCamera`: the first-person camera driver, ticked by `EyeCameraSystem`;
  - `BodyHider`;
  - `Sky`;
  - `TargetMarker`;
  - `RenderTweaks`: held item and indicators, applied only during the first-person render.
- [src/Inputs/](../src/Inputs/): toggle/look/peek controls and the movement/targeting patches.
- [src/Hud/](../src/Hud/): `ViewScan` (reads the client's views), `DishIcons`, `Overlay` (drives the HUD; IMGUI fallback), `NativeOverlay` (ticket rail and edge arrows from vanilla UI pieces, and `RailLayout`), `HudReport` (test hook: HUD look, card/arrow counts, rail flag, eye-level indicator counts).
- Shared from ModCommon: [../../ModCommon/hud/NativeHud.cs](../../ModCommon/hud/NativeHud.cs) (vanilla UI kit, `HudLayout`, `HudFlags`).
- Patience summary: the shared panel in [../../ModCommon/hud/PatienceHud.cs](../../ModCommon/hud/PatienceHud.cs), claimed each frame from `EyeCamera` while `HudVisible` and the `patienceHud` toggle (bit 5) are on. XLR's follow camera uses the same panel; first person outranks it, so only one is drawn.
- [src/Testing/](../src/Testing/): test hooks and the stage 0 probe.
- [docs/GAME_INTERNALS.md](GAME_INTERNALS.md): what the game does, what CV hooks, what was measured and verified.
