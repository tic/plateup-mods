# XL Restaurants (XLR)

A PlateUp! mod (KitchenLib + Harmony) where everything is bigger. It's part of the mod collection planned in [../../docs/MOD_ROADMAP.md](../../../docs/MOD_ROADMAP.md). Each feature can be turned on or off under **Options → Mod Preferences → XLR Features**. Settings are declared in [settings.json](../settings.json).

| Feature | Status |
| --- | --- |
| 8 players | Built, not yet tested in game |
| Follow camera | Built, not yet tested in game |
| XL restaurants | Built, not yet tested in game |
| More blueprints | Built, not yet tested in game |

## 8 players

- Raises the player limit from 4 to **8**: player slots, the join prompt in the player bar, and the Steam and Photon lobby sizes.
- **Bunk beds:** the HQ has only 4 bedrooms. When player 5 joins, bedroom 1's bed becomes a **bunk bed** and player 5 sleeps there. Player 6 converts bedroom 2, and so on up to player 8. When that player leaves, the bunk goes back to a normal bed. In a shared bedroom, the bed, outfit station and occupancy sign belong to whichever of the two players is closer, so both can change outfit and colour there.
- **Customers:** past 4 players, the customer rate keeps the vanilla step of +0.25 per player (5 → 1.75, 8 → 2.5). Patience, fire spread and money rewards stay at their vanilla 4-player values.
- Players choose their own colours in the lobby, as in vanilla.
- **Gating:** in the HQ, before a run exists, the player limit, lobby size, spawns and bunk beds follow the **host's current preference**. Once a run starts, the player limit and the customer curve follow the **run lock**, like other features, so turning 8 players off mid-run does nothing until the next run. Everyone should run the mod. A client's own setting only affects its player bar.

## Follow camera

- **When it follows:** in a restaurant, in prep and service alike, at any player count (solo included), the camera follows **this machine's players**. Online, each screen follows its own player. With several local players it frames their midpoint and zooms in as far as it can while keeping all of them on screen. It works by replacing the vanilla camera's target list.
- **When it shows the whole restaurant:** in bird's-eye view, or with the feature off. That is the vanilla framing of the restaurant bounds. In a restaurant XLR raises the camera's zoom-out limit (max distance 40 → 90, FOV kept at the vanilla 25 so it looks like vanilla) so a whole XL floor, front door and street included, fits. Vanilla-size restaurants frame as before, since the camera only zooms out as far as it needs.
- **Bird's-eye view** (default **F6** on keyboard, **Select / View / Back** on a controller, the one button vanilla leaves unbound) switches between the follow camera and the vanilla bird's-eye view. Any local player can press it. The choice isn't saved. Older versions used right stick click; a saved right-stick binding is moved to Select automatically.
- **Follow zoom:** Options → Mod Preferences → **XLR Camera** → Follow zoom: Close / Normal (default) / Far / Very far. Per player, on this machine only, not run-locked; applies immediately.
- The bird's-eye view is a real game control. Each profile can rebind it under **Controls**, below the vanilla rebindable controls, and the binding is saved in the profile like theirs.
- The HQ keeps the vanilla camera.
- **Patience summary:** while the camera is following (not bird's-eye, preference on), the driver calls ModCommon `PatienceHud.Show(PriorityFollowCamera)` each frame. The panel is the shared one in [../../ModCommon/hud/PatienceHud.cs](../../ModCommon/hud/PatienceHud.cs): data from the client's own `CustomerIndicatorView`s, so it works on clients, and one panel even with Chef View installed. Preference: XLR Camera → Patience summary (`camera.patienceHud`, per machine). The overlay is created in the HQ so its one-off IMGUI font warm-up doesn't land in service. Needs `UnityEngine.TextRenderingModule` (added to the csproj). Since 2026-11-30 the panel is drawn with vanilla's UI pieces from the shared [../../ModCommon/hud/NativeHud.cs](../../ModCommon/hud/NativeHud.cs) (IMGUI only as a fallback), which adds `ShapesRuntime`, `Unity.TextMeshPro` and `UnityEngine.UI` to the csproj.
- **Gating:** the camera runs on each machine, so it follows **that player's own preference**, not the host's run lock (the lock only exists on the host).

## XL restaurants

- Every map on the HQ map table (and the seeded-run map) can be switched to its **XL version**: stand at the map's pedestal and press **Act**. Press Act again to switch back. This works whatever the player count. Each map table slot offers both sizes, so you choose per run.
- An XL layout is the same layout **twice as long and twice as wide**: the vanilla layout graph builds the floor plan, then every tile becomes a 2x2 block before the restaurant is furnished. Doors stay one tile wide; hatches double.
- **Despawn bounds.** Vanilla `DespawnCustomerGroups` destroys a leaving group once every member is outside a fixed box, |x| or |z| > 10. That is fine for a vanilla floor but cuts through an XL one: leaving customers at outer tables vanished, and AP2 Plate Return couriers were destroyed before delivering. In an XL run, `SkipVanillaDespawnInXL` skips the vanilla system and `XLDespawnCustomerGroups` ([src/XL/XLDespawnBounds.cs](../src/XL/XLDespawnBounds.cs)) uses the larger of that box and the layout's `CBounds` plus 2 tiles.
- The outdoor ground is extended to cover the larger floor.
- It doesn't bring extra customers or tables. Only player count changes customers.
- **Seeded runs:** a seed alone still gives the vanilla map. Seed + XL is deterministic: put in the seed, then press Act on the seeded map. Everyone who does that with the same seed and setting gets the same XL restaurant. To share an XL run, share "seed + XL".
- **Gating:** offering XL follows the **host's current preference** (there is no run yet in the HQ). Whether a run is XL is decided by the map you start it with and is saved with the run.

## More blueprints

- In an XL restaurant you get **one extra appliance blueprint** each normal night. Decoration days (every 5th day) are unchanged.
- **Gating:** run lock, and only in XL runs.

## Building

The mod's id and version live in `mod.json` and are stamped into the DLL at build time (product version `X.Y.Z+dev.<commit>`; see [../Directory.Build.targets](../../Directory.Build.targets)). Record user-visible changes in [CHANGELOG.md](../CHANGELOG.md) under `[Unreleased]`.

Same as the other mods, in Docker through the shared [../build-mod.sh](../../build-mod.sh). XLR also needs `HARMONY_DIR` in `env/.env` (the Harmony workshop item that contains `0Harmony.dll`), which the build mounts at `/harmony`.

```bash
cp env/.env.template env/.env   # then edit paths if your Steam library differs
./build.sh                      # -> bin/XLRestaurants.dll
./build.sh deploy               # build and copy to <PLATEUP_DIR>/Mods/XLRestaurants/
```

Needs **KitchenLib** and **Harmony** subscribed at runtime.

## Testing in game

- `Player.log` should have no `[XLR]` warning. One means a transpiler didn't find its target after a game update.
- 8 players: join 5+ local controllers in the HQ. The join prompt should stay until 8. Then host online and have more than 3 friends join.
- Bunk beds: join 5+ players. Bedroom 1 should get a bunk bed, and both its players should be able to use the outfit station. Remove player 5 and the bed should turn back.
- Follow camera: start a run (solo is fine). The camera should close in on your player in prep and in service. `Player.log` gets `[XLR] Follow camera driver started (...)` once, then a `[XLR] Follow camera: ...` line on each state change and every 30 s; if it isn't following, that line says why. Press F6 (or Select/View) for bird's-eye: in an XL restaurant the whole floor, front door and street should fit. Rebind it under Controls and check the new binding survives a restart.
- XL ground: an XL restaurant should have ground (grass etc.) on every side, with no black void at the top edge or corners, and no flicker where ground copies overlap.
- XL: press Act on a map pedestal in the HQ. The map should rebuild larger. Start a run on it, check doors, the front door and the street, and that night 1 shows 6 blueprints instead of 5 (day 5 decor shop unchanged). Do the same with a seed and check two machines get the same XL map.

## Layout

- [src/Mod.cs](../src/Mod.cs): KitchenLib entry point.
- [src/XLRFeatures.cs](../src/XLRFeatures.cs): feature list, run lock, and concrete ModCommon systems and menu.
- [src/EightPlayers/](../src/EightPlayers/): player limit, join UI, lobby size, HQ spawns, bunk beds, customer curve and the run-lock tracker.
- [src/FollowCamera/](../src/FollowCamera/): target-group capture, the camera driver and the rebindable bird's-eye control.
- [src/XL/](../src/XL/): XL layout generation (2x blueprint scaling), the HQ map toggle, and the extra blueprint.
- [docs/GAME_INTERNALS.md](GAME_INTERNALS.md): what limits the game to 4 players, how the camera works, and the XL layout / blueprint research.
