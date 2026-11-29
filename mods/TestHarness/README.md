# TestHarness

A test-only PlateUp! mod plus a PowerShell runner. Together they let a script (or a coding agent) do the whole test loop without anyone at the game:

1. back up the saves;
2. deploy mod DLLs;
3. start PlateUp;
4. skip the menus;
5. add scripted players;
6. start a seeded run;
7. move players, press buttons, start and end days;
8. check ECS state as JSON, take screenshots, collect the log;
9. quit, restore the saves, and report pass or fail.

Background and design: [../../docs/TEST_HARNESS_PROPOSAL.md](../../docs/TEST_HARNESS_PROPOSAL.md).

**Status:** working in game. Phase 0 ran on 2026-11-25 (direct launch, unfocused/minimized running and in-game screenshots confirmed). `smoke.json`, `ftf-milestone-b.json` and `ftf-milestone-c.json` pass. Scripted "local" players walk with real physics; the Phase 0 failure came from KitchenLib's "A mod has been updated!" popup, which the harness now suppresses.

Things the harness changes inside a test run (all undone by the save restore): KitchenLib's mod-update popup is skipped, vanilla's "skip new recipe popups" option is turned on by `new_game` (those popups pause the restaurant), achievements and leaderboards are blocked, sound is muted. A scenario may also add cheat singletons with `singleton` (e.g. no patience loss); they are tagged `CDoNotPersist` and never reach a save.

Screenshots: use `method: "screen"` (the default). `camera` renders every camera, including a profile-preview camera, and gave a wrong picture in Phase 0. Wait ~3 s after a scene change before a screenshot (the fade-in is black). Always look at the PNGs: the luminance check doesn't catch a wrong picture.

## Safety

- **Inert unless `-harness` is on the command line.** Without it, the mod registers with KitchenLib and does nothing else: no listener, no Harmony patches, no systems. The runner adds `-harness`, and removes the mod from `<game>\Mods\` after each run unless you pass `-KeepHarness`. Never upload it to the Workshop.
- **Saves.** Before launch the runner copies `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\` into the run's results folder as `save-backup\`. After the game exits it mirrors that copy back, so test HQ progress, run slots and KitchenLib preference changes are undone. If the runner itself dies, `results\.restore-pending` names the backup, and the next run (or `phase0.ps1`) restores it before doing anything else. The game must not be running during a restore; the runner refuses otherwise.
- **End of a run.** The runner asks the game to quit, waits up to 30 s, then kills the game it launched (by PID), and polls up to 90 s until the game and its crash handler are really gone (re-killing every 10 s) before restoring anything. The restore (save folder + registry) is retried up to 6 times. Only then is the run lock released. If the restore still fails, `summary.txt` starts with `!!! SAVE RESTORE FAILED`, the run counts as failed, and `results\.restore-pending` stays so the next run restores first.
- **Game preferences (registry).** Vanilla preferences (`Kitchen.Preferences`: volume, resolution, "skip new recipe popups", "letters spawn inside", ...) are Unity PlayerPrefs, which on Windows live in the registry under `HKCU\Software\It's Happening\PlateUp`, not in the save folder. The runner exports that key next to the save backup (`save-backup.reg`) and, after the game exits, deletes and re-imports it, so `set_game_pref`, `new_game`'s "skip new recipe popups" and Unity's remembered window size never reach your own game. A leftover restore (`results\.restore-pending`) restores the registry too.
- **Mods folder.** Each run loads exactly TestHarness plus the mods it asks for (see "Mod set per run"). Anything in `<game>\Mods\` the harness didn't put there is moved to `<game>\Mods-harness-aside\` for the run and put back afterwards; it is never deleted. Harness-deployed folders (they contain a `.harness-deployed` marker) are removed when the run ends.
- **Achievements and leaderboards.** While the harness is active, it patches `Platform.UnlockAchievement`, `SteamPlatform.GrantUserAchievement` and `SteamPlatform.SubmitScore` to no-ops, and each blocked call is logged as `[HARNESS] Blocked ...`.
- **Steam Cloud.** Keep Steam Cloud **off for PlateUp** while you use the harness, so Steam never uploads a test save before the runner restores the real one. To find the setting: Steam Library → right-click PlateUp! → Properties → General → "Keep game saves in the Steam Cloud for PlateUp!". It is already off on this machine. Turn it back on only when you stop using the harness on this machine. Check it again on any other machine, or after a Steam reinstall.
- **Other runs.** Don't play PlateUp while a run is going (shared save folder). The runner refuses to start while `PlateUp.exe` is running.
- **Your desktop.** The game window opens once per run (1280×720, windowed) and may take focus at launch; after that, nothing needs focus. The game is muted unless you pass `-Sound`. The runner kills the game (and a Unity crash handler it started) on timeout or failure.

## Running

Requirements: Steam running and logged in, PlateUp closed, Docker Desktop only if you pass `-Build`. Nothing to install; the runner is Windows PowerShell 5.1.

```powershell
# from the repo root
powershell -ExecutionPolicy Bypass -File plateup\mods\TestHarness\runner\run.ps1 -Scenario plateup\mods\TestHarness\scenarios\smoke.json
powershell -ExecutionPolicy Bypass -File plateup\mods\TestHarness\runner\run.ps1 -Scenario plateup\mods\TestHarness\scenarios\ftf-milestone-b.json -Build
```

- Options:
  - `-Build` rebuilds every deployed mod first (its `build.sh`, Docker). Without it, the runner deploys the DLLs already in each mod's `bin\`.
  - `-Mods A,B` deploys extra mods on top of the scenarios' `mods` lists (see "Mod set per run").
  - `-KeepHarness` leaves the harness deployed.
  - `-Sound` turns the game's sound on.
  - `-TimeoutSec N` sets the hard limit for the whole run (default 900).
  - `-Port N` sets the command port (default 47811).
- Exit code: 0 when every step passes **and** `player.log` has no unexpected exception; 1 otherwise; 3 and 4 see "Concurrent runs". `-WaitMinutes N` / `-NoWait` control queueing.
- Results go in `results\<yyyyMMdd-HHmmss>-<scenario>-p<runner PID>\` (gitignored). That folder holds:
  - `summary.txt` and `report.json`;
  - `runner.log`;
  - `steps.jsonl` (every request and response);
  - `player.log` (the game's full log, via `-logFile`);
  - `screenshots\*.png`;
  - `<scenario>\json\*.json` (results saved with `save`);
  - `save-backup\`;
  - `ready.json` and `heartbeat.json`.
- Scenarios in `scenarios\`:
  - `smoke.json`: any mod set; HQ, walking, a seeded Salad run, parcels, day 1, night.
  - `ftf-milestone-b.json`: the FTF lot, crews, confinement by teleport snap-back and by walking into the invisible walls.
  - `ftf-milestone-c.json`: hatches, parcels, day 1, window customers, a real serve (+1 reputation), closing.
  - `diag-walk.json`: debugging scripted movement.
  - `harness-commands.json`: proves game prefs, held appliances, `wait_entities` with only `max`, `ready_up` (blocked while carrying, then the real ready path) and `scene_transition` back to HQ.
  - `fp-*` (ChefsEyeView) and the other `ftf-*` files belong to those mods' agents.
- Several scenarios in one call share one game process (`-Scenario a.json,b.json`). Each should start with `new_game`.

To build only the mod: `./build.sh` from Git Bash (output `bin/TestHarness.dll`). `env/.env` needs `PLATEUP_DIR`, `KITCHENLIB_DIR` and `HARMONY_DIR` (see `env/.env.template`). The mod's id and version live in `mod.json` and are stamped into the DLL at build time (product version `X.Y.Z+dev.<commit>`; see [../Directory.Build.targets](../Directory.Build.targets)). Record user-visible changes in [CHANGELOG.md](CHANGELOG.md) under `[Unreleased]`.

## Concurrent runs

Several agents may call `run.ps1` (or `phase0.ps1`) at the same time. Only one run uses the game at once; the others queue.

- **One run at a time.** A machine-wide lock (named mutex `Global\PlateUpTestHarnessRun`) is held for the whole run: from before the leftover-save-restore check, through deploy, backup, the game run and the kill, until the saves are restored and the harness mod is removed. Every exit path releases it, including errors and Ctrl+C. If the runner's PowerShell process dies, Windows releases it and the next run takes it over. That next run then performs any save restore left pending (`results\.restore-pending`) before doing anything else.
- **Queueing.** A runner that finds the lock taken waits. Every 30 s it prints the holder: PID, script and scenario names, start time, results folder (from `results\.lock-info.json`). Nothing is touched while waiting: no deploy, no backup, no launch.
  - `-WaitMinutes N` sets how long to wait (default 30).
  - `-NoWait` fails at once.
  - Exit codes: `0` all passed, `1` a step or the log check failed, `3` gave up waiting for the lock, `4` a PlateUp process the runner did not start was still running when the wait ran out.
- **Someone else's game.** After taking the lock the runner checks for any running `PlateUp.exe`. One it didn't start (the user playing, or a runner from before the lock existed) is waited for under the same timeout and is **never killed**. The runner also leaves `<game>\Mods\` alone in that case.
- **Rule for agents:** never kill, close or attach to a PlateUp process you did not start. The runner only ever stops the game it launched (by PID) and the crash handler that game spawned. Don't launch the game any other way than through `run.ps1` / `phase0.ps1`, and don't deploy into `<game>\Mods\` by hand while a run may be going: the run's deploy happens inside the lock, so a run's DLLs can't be swapped mid-run by another runner, but a manual copy bypasses that.
- **DLL snapshots.** Each run copies the mod DLLs it deploys from a stable snapshot and records hash and build time in its `deployed.txt`. Another agent rebuilding a mod during your run changes `bin\`, not your running game.
- **Results folders** are unique per invocation: `<yyyyMMdd-HHmmss>-<scenario>-p<runner PID>`.

## Mod set per run

A run loads exactly TestHarness plus the mods it asks for, nothing left over from other runs or other agents:

- **Which mods:** the `mods` list of each scenario in the run (e.g. `"mods": ["FoodTruckFrenzy"]` in `ftf-*`, `["ChefsEyeView"]` in `fp-*`, none in `smoke` and `harness-*`), plus any given with `-Mods A,B`. Each is copied from its `bin\` (or rebuilt with `-Build`).
- **Before launch** (inside the run lock): folders an earlier crashed run moved aside are put back, leftover harness-deployed folders are removed, and every remaining folder in `<game>\Mods\` is moved to `<game>\Mods-harness-aside\<run>\`, logged in `runner.log`.
- **After the run:** every folder with the `.harness-deployed` marker is removed (TestHarness stays with `-KeepHarness`) and the moved-aside folders come back. `<game>\Mods\` ends as it was before the run, minus nothing.
- **Check:** `summary.txt` starts with "Mods loaded (game log): N: ..." from the game's own `Loaded N mods` and `Activate <name>` lines (workshop mods by ID, local mods by name). A local mod outside the run's set, or a requested one that didn't load, is listed as `MOD SET PROBLEM` and fails the run; `report.json` has `modsLoaded`, `modSet` and `modProblems`.
- Held things: `held` in `dump players`, `interact` and `inspect_player` is `null` or `{kind: "item"|"appliance", id, name}` (an appliance a player carries in prep counts).

## Phase 0: the first supervised launch

This runs once, with you at the machine, and takes about 10 minutes of your time. It confirms or refutes the open questions from the proposal (E1, E3, E4, E5 and an optional E2).

```powershell
powershell -ExecutionPolicy Bypass -File plateup\mods\TestHarness\runner\phase0.ps1
```

What it does, in about 5 minutes:

1. Backs up the saves and deploys the harness.
2. Launches `PlateUp.exe` directly and measures the boot time.
3. Measures frames and takes screenshots three times: as launched, with the window visible but unfocused, and minimized. The runner changes the window state itself.
4. Starts an HQ with one dummy and one local scripted player.
5. Walks both players, then teleports the dummy.
6. Starts a seeded run, runs at 4× speed, and starts and ends day 1.
7. Quits, restores the saves, and writes `summary.md` with a verdict per item.

Your checklist:

1. **Before:** Steam is running and logged in. PlateUp is closed.
2. **During:**
   - Don't click into the game window, even though it opens in front of you; the script handles focus itself.
   - Note whether a Windows Firewall prompt appears. None is expected. If one does, click Cancel and note it.
   - Glance at the game once it reaches the HQ and the restaurant: two chefs, no error popup.
3. **After:** open the results folder it prints. Read `summary.md`, then look at the PNGs in `screenshots\`. Do they look like the game? Is anything black, frozen or partly drawn that the summary didn't flag?
4. **Optional, about 2 minutes:** exit Steam completely, then run `phase0.ps1 -NoSteamTest`. This records whether the game starts, hangs or quits without Steam (E2). Start Steam again afterwards.

## Scenario format

JSON. The runner reads it with `ConvertFrom-Json`.

```json
{
  "name": "example",
  "mods": ["FoodTruckFrenzy"],
  "prefs": { "tic.foodtruckfrenzy": { "match": true } },
  "allowLog": ["SomeKnownHarmlessException"],
  "steps": [
    { "name": "new game", "cmd": "new_game" },
    { "cmd": "wait_scene", "scene": "Franchise", "timeout": 90 },
    { "cmd": "add_player", "kind": "dummy" },
    { "cmd": "dump", "what": "players", "save": "before",
      "expect": [ { "path": "players[0].pos.z", "op": ">=", "value": 1.5 } ] },
    { "cmd": "teleport", "player": 0, "pos": [3, -2] },
    { "cmd": "dump", "what": "players",
      "expect": [ { "path": "players[0].pos", "op": "near", "value": "$before.players[0].pos", "tol": 1.5 } ] }
  ]
}
```

- `mods`: deployed with the harness.
- `prefs`: KitchenLib preferences, set before the first step. They are keyed by mod ID, then preference key.
- `allowLog`: regexes for `player.log` exception lines that should not fail the run.
- Step fields:
  - `cmd` and its arguments: sent to the game unchanged.
  - `name`: a label for the report.
  - `timeout`: seconds (default 30), enforced in game.
  - `save`: stores the response `data` under that name and writes `json\<name>.json`.
  - `expect`: a list of checks.
  - `optional`: a failure only warns.
  - `allowFail`: the step passes even if the command itself fails; checks still apply.
  - `always`: runs even after an earlier step failed. Steps after a failure are skipped otherwise.
- Checks are written `{ "path", "op", "value", "tol" }`:
  - `path` goes into the response's `data`, e.g. `players[1].pos.z` or `entities[0].CFtfCrew.Truck`.
  - `op` is one of `== != < <= > >= near far exists missing matches`.
  - `near`/`far` compare `{x, z}` positions within `tol` (default 0.5).
- References: any string value `"$name.path"` (in a check value or a command argument) is replaced by that path in an earlier saved result.
- Wait on log lines or state (`wait_log`, `wait_scene`, `wait_entities`), not on time. Before an action whose log line you want to catch, run `log_mark`; `new_game` also sets the mark.

## Commands

The protocol is one JSON object per line over TCP on `127.0.0.1:<port>`:

- request: `{"id":1,"cmd":"status",...}`
- response: `{"id":1,"ok":true,"frame":..,"scene":"..","data":{..}}`, or with `"ok":false,"error":".."`.

Commands run on the game's main thread, one at a time. Waiting commands answer when their condition holds, or when their `timeout` passes (default 30 s).

| Command | Arguments | Does |
|---|---|---|
| `status` | | Scene, day, players, time, focus, screen size, errors since the log mark |
| `log_mark` | | Sets the log position used by `wait_log` and error counts |
| `log` | `since?`, `match?`, `errors?`, `limit?` | Captured log lines |
| `wait_log` | `match` (regex), `since?` | Waits for a log line after the mark; returns its text and regex groups |
| `wait_scene` | `scene` (`Franchise`, `Kitchen`, ...), `stableFrames?` | Waits until that scene is loaded and settled |
| `wait_frames` / `wait_seconds` | `n` / `seconds` | Waits; `wait_seconds` also reports the game seconds that passed |
| `wait_entities` | `all`/`any`/`none` (component type names), `min?`, `max?` | Waits until the entity count is in range. `min` defaults to 1, or to 0 when only `max` is given, so `"max": 0` waits until none remain |
| `new_game` | `networked?` (false) | `Session.CreateGame` without the menu: fresh world, then the HQ. Also works as a reset |
| `set_pref` / `prefs` | `mod`, `key`, `value` / `mod?` | Sets or lists KitchenLib preferences of any mod (by reflection) |
| `add_player` | `kind` (`dummy` or `local`), `count?`, `playerId?` | Joins scripted players (see below). `playerId` (not `id`, which is the request's own id) is the player ID as an offset from the harness's first ID: a removed player's offset makes it rejoin with the same `CPlayer.ID`, a never-used one (e.g. 10) makes a new player; fails if that ID is in the game. Without it, the lowest ID no scripted player has |
| `remove_player` | `player?` | Disconnects one through the vanilla leave path |
| `teleport` | `player`, `pos` [x, z] | Sets `CPosition` (ForceSnap) |
| `move` | `player`, `dir` [x, z] (world) or `input` [x, y] (stick), `seconds`, `async?` | Holds a direction; returns the distance moved (`async`: returns at once and keeps moving) |
| `walk_to` | `player`, `pos` [x, z], `tolerance?`, `stuck?` | Steers toward a point; `reached` true, or false when the player stops making progress |
| `button` | `player`, `button` (`act`, `grab`, `secondary1`, `secondary2`, `stop`), `action` (`tap`, `hold`, `press`, `release`), `seconds?` | Button input with press, held and release frames |
| `wait_until` | `what?` (`scene`/`players`), `path`, `op?`, `value` | Waits until a dump value matches (e.g. `popupsOpen` == 0) |
| `interact` | `player`, `pos` [x, z] or `component` (+ `where`, `with`, `index`), `button?` (`act`/`grab`), `side?`, `hold?` | Puts the player on a free tile next to the target, facing it, and presses the button: vanilla `AttemptInteraction` does the rest. `side` is [dx, dz], or "sameRoom": the nearest free side tile in the target's own room (never behind a wall from it) |
| `open_parcels` | `player?` | Opens every parcel (`CPreventStartDayPost`) as that player would, trying each free side and diagonal |
| `create_item` | `item` (name or ID) or `order` {`component`, `where`, `with`}; `player` or `holder` {`component`, `where`}; `replace?` | Makes an item with the game's item factory. With `order` it copies exactly what that customer ordered (components included) |
| `inspect_player` | `player` | ECS input/position next to what the player's view sees (`IsMyPlayer`, movement vector, rigidbody), and `held` |
| `start_run` | `seed` (≤8 of `a-z1-9`), `dish?` (base dish name or ID, default `Salad`), `slot?`, `force?` | From the HQ: seeded layout, a dish paper for that dish on the pedestal (like vanilla's fixed-dish paper, so any base dish works and runs are repeatable), a free save slot, then players into the start zone. Answers in the restaurant with `dish`/`dishId`; `dump scene` shows `runDish` |
| `start_day` | | `StartNewDay.STriggerStartDay` (skips the ready and table checks, not the unopened-parcel check). In an FTF match vanilla's start of day is off and FTF reads the trigger as "skip the setup timer" (its 3 s countdown, then the day) |
| `end_day` | `mode?` (`force` or `natural`) | Ends the day now (`SIsDebugSpeedrun` for a moment), or sets the clock to the day's end |
| `restart_day` | | `CRestartDayEvent` (reloads the start-of-day autosave). Refused in an FTF match (never saved): use `allowFail` and check FTF's log |
| `time` | `speed?`, `dayLength?` | `SGameTime.GameSpeed` (0.1 to 16) and `STime.DayLength`. Walking is not sped up |
| `singleton` | `type` (component name), `on?` (default true) | Host only. Ensures an entity with that component exists (created with `CDoNotPersist`), or removes it everywhere (`on: false`). For tag singletons, e.g. vanilla's `SCheatNoPatienceDecrease`, which stops customer and queue patience loss (`UpdateCustomerImpatience`, `UpdateQueuePatience`), so a long wait in service can't end in a game over. `dump scene` reports `gameOver` to assert it didn't happen |
| `dump` | `what`: `scene`, `players`, `appliances`, `entities` (`all`/`any`/`none`/`include`, `limit`), `prefs` | JSON state. `entities` serializes every listed component, mod types included |
| `screenshot` | `file?`, `method?` (`screen`, `camera`, `both`) | PNG in `screenshots\`, with luminance stats (`blank` = flat image) |
| `call` | `type`, `method`, `args?` | Calls a public static method (test hooks a mod can expose without referencing the harness) |
| `set_game_pref` / `get_game_pref` | `key` (a vanilla `Pref` name, e.g. `LettersSpawnInside`), `value` (bool, int or float, as the preference requires) / `key?` | Sets or reads a vanilla game preference; `get_game_pref` without `key` lists the names. Restored after the run (registry backup) |
| `scene_transition` | `scene` (default `Franchise`), `save?` (default true) | The game's own transition in the same world. Restaurant to HQ does what "Quit to lobby" does: full save of the run to its slot, then the transition. Answers when the scene has settled, with `sameWorld` |
| `ready_up` | | Every scripted player presses Ready (SecondaryAction1) once, the vanilla hold-to-ready path; answers when the day starts, or on timeout with the start-day warnings and `playersReady` |
| `save_slots` | | The run slots as HQ lists them (`Persistence.FullWorld.All()`): per slot `state`, saved `day` (-1 if none) and `entities`, plus a `signature` string to compare two calls (e.g. "a match left the slots untouched"). Read-only; slow-ish (loads every slot) |
| `quit` | | Quits the game (the runner also does this) |

Scripted players:

- `dummy`: its own input source, so every machine treats it as remote. It can be teleported and can press buttons, but stick input doesn't walk it: the view follows `CPosition`.
- `local`: the local machine's input source with an ID no device owns. The player view treats it as "my player" and walks it from the ECS input, with real collisions.

Both kinds join through `PlayerManager` like real players and get one input update per frame. That keeps them connected, and FTF and other mods count them like real players. Up to 4 players (vanilla limit; RoT raises it).

## How it works

- `src/Harness.cs`:
  - Reads `-harness`, `-harness-port`, `-harness-out` and `-harness-mute` from the command line.
  - Sets `Application.runInBackground = true`.
  - Captures the log (`Application.logMessageReceivedThreaded`).
  - Writes `ready.json` once the platform and GameData are up, and `heartbeat.json` every 0.5 s from the main thread. A stalled main loop shows up as a stale heartbeat.
- `src/Patches.cs`: Harmony patches, installed only when active. A `GameCreator.Update` postfix acts as the main-thread pump (it runs every frame from boot, menu included). The achievement and leaderboard calls become no-ops.
- `src/CommandServer.cs`: a loopback TCP listener on a background thread that hands each request to the main thread.
- `src/Commands.cs` and `src/RunCommands.cs`: the commands above. `src/ScriptedPlayers.cs`, `src/Dump.cs`, `src/Capture.cs`, `src/Prefs.cs` and `src/Values.cs` (component values to JSON) do the work.
- `runner/HarnessRunner.psm1`: backup and restore, deploy, launch and stop, the command client, scenario evaluation, log scan. `runner/run.ps1` runs scenarios. `runner/phase0.ps1` runs the Phase 0 probe.
