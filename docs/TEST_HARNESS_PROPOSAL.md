# PlateUp! automated test harness: proposal

**Status (2026-11-25): decided and built, not yet run in game.** The harness exists at [../mods/TestHarness/](../mods/TestHarness/): mod, runner, Phase 0 probe, smoke and FTF milestone B scenarios. See its README for usage. The game has not been launched with it yet; the first launch is the supervised Phase 0 session. "Built vs still proposed" and the user's decisions are at the end of this document.

Originally a proposal. Written 2026-11-25 against PlateUp! 1.5.3-A2B4, Unity 2020.3.48f1, KitchenLib 0.10.1b, on the Windows 11 machine with the game at `C:\Program Files (x86)\Steam\steamapps\common\PlateUp\PlateUp\`.

## Recommendation

Build a **test-harness mod** (`plateup/mods/TestHarness/`, same build as the other mods, never uploaded to the Workshop) plus a **PowerShell runner**. The runner backs up the save folder, deploys the DLLs, starts `PlateUp.exe` directly (Steam must be running) with `-harness -w 1280 -h 720 -logFile <results>\player.log -noklbetawarning`, and waits for a ready file. It then sends JSON commands over a loopback TCP socket, collects screenshots, JSON state dumps and the log into `results/<timestamp>/`, kills the game, restores the saves and exits 0 or 1. Inside the game the harness does no input faking. It calls the code paths vanilla uses: `Session.CreateGame` to skip the menus; `PlayerManager.GetPlayer` + `HandleNewInputData` to create and drive 1 to 4 scripted players (DevTools' dummy-player technique, extended with movement and buttons); `CSeededRunInfo` + `CSelectorActivated` for a seeded run start; `StartNewDay.STriggerStartDay` to start the day; `SGameTime.GameSpeed` and `SIsDebugSpeedrun` to fast-forward; and ECS queries for assertions. Screenshots come from inside the process (camera to RenderTexture), so they work while the window is unfocused.

**It can verify** host-side logic: systems, components, spawns, confinement, reputation, customers, day/night flow, preferences and run locks, multi-player counts and per-player behaviour for up to 4 local players. It can also check that views were built (GameObjects exist, screenshots show them) and that nothing in `Player.log` is an exception.

**It cannot verify** a real second machine. It cannot test client-only code paths, network serialization (beyond an in-process MessagePack smoke test), real controller or keyboard feel, or anything that needs a human to judge "does this look right" beyond a screenshot the user or agent looks at. It also does not remove the game restart after a mod DLL change: hot reload is not feasible (see 6). What it removes is the *manual* part. Restart, navigate, set up and observe all happen unattended in about 2 to 3 minutes per iteration.

---

## Evidence

Legend: **VERIFIED** = read from files or code on this machine (path cited). **DOCUMENTED** = from a web source (cited at the end). **UNVERIFIED** = needs a supervised launch; each one has its confirming experiment, collected in Phase 0.

### 1. Launching

| Finding | Status | Evidence |
|---|---|---|
| No Steam DRM wrapper: `PlateUp.exe` PE sections are `.text .rdata .data .pdata _RDATA .rsrc .reloc`, with no `.bind` section (SteamStub). It is the stock Unity launcher (FileVersion 2020.3.48). | VERIFIED | PE header of `PlateUp.exe` |
| No `steam_appid.txt` in the install. Steam is initialised in managed code through Facepunch.Steamworks (`SteamPlatform.Initialise`, log `Steam Platform Initialise (AppID 1599600)`). Facepunch's DLL contains the `SteamAppId` string, and its FAQ says `steam_appid.txt` is not needed because Init takes the app id. | VERIFIED + DOCUMENTED [F1] | `PlateUp_Data\Managed\SteamPlatform.dll`, `Facepunch.Steamworks.Win64.dll` strings; `Player.log` line 15 |
| `SteamPlatform.dll` has no `RestartAppIfNecessary` reference, so a direct exe launch is not bounced through Steam. | VERIFIED (string absent) | `SteamPlatform.dll` |
| Without Steam running, Steam init fails (Facepunch throws; the game has a `"Steam initialise failed"` string). What the game does next (quit, error screen, or run without a platform) is unknown. `GameCreator.InitialiseGame` waits `while (Platform.Current == null)`, so a failed platform could hang at boot. | UNVERIFIED (E2) | `Kitchen.Common/Kitchen/GameCreator.cs` `InitialiseGame`; [F1] |
| Mods load before the main menu: `EarlyInit` → `ModPreload` (`Loading mods...`, `Found 2 workshop mods`, `Searching for mods in ...\PlateUp\Mods`). They are then injected into **every new ECS world** in `GameCreator.CreateGameWorld` → `InjectMods`. Local mods come from `<game>\Mods\<Folder>\` (KitchenMods `FolderModSource`, `LoadModFromFolder`) and show as id 0 "local". | VERIFIED | `Player.log` lines 34-40, 119-121; KitchenMods.dll strings; `GameCreator.cs` |
| A local mod needs only its folder with the DLL (that is all `build-mod.sh deploy` copies, and the user's practice confirms it works). KitchenMods contains an RSA key and a `signature.txt` string (Workshop items ship `signature.txt`), but the user's local mods already load unsigned, so this is not a blocker. | VERIFIED (practice + files) | `plateup/mods/build-mod.sh`; workshop folders |
| `<game>\Mods\` **does not exist on this machine** yet: nothing has been deployed here. Only FoodTruckFrenzy has an `env/.env` with C: paths. The other mods' templates point at a `B:` drive. | VERIFIED | directory listing; `plateup/mods/*/env/` |
| Workshop subscriptions on this machine: only KitchenLib (2898069883) and HarmonyX (2898033283; it also ships `UniverseLib.Mono.dll`). | VERIFIED | `steamapps\workshop\content\1599600\`, `appworkshop_1599600.acf` |
| Command-line flags the game itself reads: `-lang <Locale>`, `-join <code>`, and **`-w <int> -h <int>`**, which force `Screen.SetResolution(w, h, FullScreenMode.Windowed)` whenever the saved screen preference is applied. Without them the saved resolution preference **overrides** Unity's `-screen-width/-height` after boot. | VERIFIED | `Kitchen.Common/Kitchen/HandleCommandLine.cs`; `Preferences.cs` (ScreenResolution ApplyAction) |
| `-nomods` disables all mods (`"Mods disabled by command line"`). KitchenLib reads `-noklbetawarning`. | VERIFIED | KitchenMods.dll strings; `KitchenLib.Utils/ErrorHandling.cs` |
| Unity flags: `-logFile <path>` works. `-popupwindow` (borderless) and `-screen-fullscreen 0` work but are superseded by `-w/-h`. `-monitor N` can put the window on a second monitor. **`-batchmode` / `-nographics` must not be used**: no display, no input, no graphics device. They break screenshots and almost certainly the game's view and camera setup. | DOCUMENTED [U1] | Unity 2020.3 manual |
| Cold start: Unity's `MonoManager ReloadAssembly` took 7.6 s on this machine, and the previous session's first hosted game was at 76 s (including human time at the menu). Estimated 25 to 50 s to the main menu with KitchenLib building GDOs. | VERIFIED (partial) / UNVERIFIED (E1) | `Player.log` lines 12-13, 108 |

### 2. Skipping menus to a known state

Boot flow, from the decompile (VERIFIED, `Kitchen.Common/Kitchen/GameCreator.cs`, `MainMenuView.cs`, `Session.cs`):

1. `GameCreator.Start` → `InitialiseGame` waits for `Platform.Current`, then `PerformInitialSetup`: `InputSource.Setup()`, `ProfileStore.Main.Load()`, `new ModLoader()`, `Data.BuildGameData()`.
2. If any mod failed, it shows an error screen (`ShowErrorIfAnyFailedMods`). Otherwise `FindInitialEntrypoint` → `MainMenu.BeginSplash()`.
3. The splash waits for **any button** (`MainMenuView.TakeInput`, `MainMenuState.SplashScreen`). The menu then goes through KitchenLib's interposed screens (`KitchenLib.Utils/ErrorHandling.GetNextMenu`: beta warning, failed GDOs, failed mods, game-update warning, `SaveDataDisclosure` on first run) and then `StartMainMenu`.
4. "Singleplayer" ends in `Session.CreateGame(allow_networking: false, retain_players: false)`. "Multiplayer" uses `allow_networking: true`. Its `PerformActionPostAnimation` is the only thing the button does.
5. `Session.CreateGame` → `GameCreator.JoinOwnWorld` queues → next `GameCreator.Update` → `CreateGameWorld`: new ECS world, `InjectMods`, `Persistence.Progress.Load` (the HQ), `InstantJoinDefaultPlayers` (retained players only), then `SPerformSceneTransition { NextScene = Franchise }` (or Tutorial if a retained profile needs it).
6. `MainMenuView.Update` hides itself as soon as `Session.NetworkedPlayState != NotInGame`.

**Harness path to "in HQ"**: once `Platform.Current != null && GameData.Main != null && Session.GameCreator != null`, call `Session.CreateGame(false, false)` from the main thread. This skips the splash, KitchenLib's screens and the menu entirely. With `retain_players: false` no profile is involved and the tutorial branch cannot trigger. The HQ then has **no players**. The harness adds its own (below). If a test needs a real profile, `Players.Main.AddLocalPlayer(id, profileIdentifier)` with a dedicated test profile from `ProfileStore.Main` is the vanilla call (as used in `CreateGameWorld`). UNVERIFIED that an HQ with only scripted players runs every franchise system without complaint (E4).

**HQ to restaurant, deterministic** (VERIFIED, `Kitchen.FranchiseMode/Kitchen/`):
- Seed: set or create the `CSeededRunInfo { FixedSeed = new Seed("abc12345"), IsSeedOverride = true }` entity. `SetSeededRunOverride` then generates the seeded map onto the `SSeededLayoutPedestal` and makes it the `SSelectedLayoutPedestal`. `BeginRestaurant` copies `FixedSeed` into the layout's `CSetting`. `Seed` is an 8-char string (`Kitchen.GameData/Kitchen/Seed.cs`).
- Dish: put a `CDishChoice` item in the dish pedestal's `CItemHolder` (as the player does by carrying the dish card).
- Start: `BeginRestaurant` is `RequireForUpdate(SBeginGameSelector + CSelectorActivated + CGroupSelector)` and needs `SLoadoutStatus.Required == 0`. The harness either adds `CSelectorActivated` to the begin selector or teleports the scripted players onto it with a held button.
- Shortcut: `BeginRestaurant.Instance.InitialiseRandomRestaurant()` is a public vanilla coroutine that starts a run with no input, but it picks a **random** layout and dish (`LayoutList.Random()`, `DishList.Random()`). It is useful only for smoke tests.
- FTF dev match: FTF's toggle is a KitchenLib preference ("Next run is an FTF match (dev)"). KitchenLib keeps every `PreferenceManager` in an internal static `Managers` list (`KitchenLib.Preferences/PreferenceManager.cs`), so the harness can set any mod's preference by mod id through reflection, before the run lock (`ModCommon`) captures it.

**Restaurant to day 1** (VERIFIED, `Kitchen.RestaurantMode/Kitchen/StartNewDay.cs`): `StartNewDay` runs when `SStartDayWarnings` has nothing blocking, *or* when the public singleton `StartNewDay.STriggerStartDay` exists. That bypasses players-not-ready and table-size warnings, though not unopened parcels (`PostUnopened`). It also writes a full save (`Persistence.FullWorld.Save`), so every test day writes a save slot (see 7).

**Restarting a scenario without restarting the game**: calling `Session.CreateGame(false, false)` again disposes the current world and builds a fresh HQ world (`CreateGameWorld` disposes `CurrentWorld`). DevTools' restart-day (`CRestartDayEvent` → `RestartDay` → `LoadFullAutosave`) reloads the start-of-day autosave inside a run. Both are VERIFIED code paths. How clean repeated world rebuilds are in practice is UNVERIFIED (E6).

### 3. Driving the game

#### How input reaches the simulation (VERIFIED)
- Local devices: `GameCreator.InputSource` (`Controllers.InputSource`) → `RouterManager.InputSourceOnInputUpdate` → `LocalInputRouter` → `PerformCommandRouter` → `PlayerManager.HandleNewInputData(UserInputUpdate { SourceIdentifier, Data = InputUpdateEvent { User = playerId, State = InputState } })`. Remote clients' input arrives at the same method through the network router.
- `PlayerManager.HandleNewInputData` creates the player if needed (`GetPlayer(..., create_if_missing: IsAnyButtonHeldOrPressed, source)`), handles `GameStateRequest` (`InstantJoin`, `Disconnect`, `InLocalMenu`, ...) and queues the `InputState` on `Player.InputQueue`. Each frame `Player.Update` writes `CInputData { State }` onto the player entity (`Kitchen.Common/Kitchen/Player.cs`, `InputQueue.cs`).
- `InputState` fields (mirrored by `HueyInputState`): `InteractAction` (Act), `GrabAction`, `SecondaryAction1/2`, `Movement` (Vector2), `StopMoving`, `Menu*`, `Request`. Buttons are `ButtonState` and go through `ApplyUpdatedState`, so a press must be sent as `Pressed`, then `Held`/`Released` frames.
- **Interaction is host ECS**: `AttemptInteraction` reads `CInputData`, `CPosition` and `CPlayer`. So scripted Act and Grab work for any player entity.
- **Movement is not ECS**: `PlayerView.UpdateData` sets `IsMyPlayer = view_data.InputSource == InputSourceIdentifier.Identifier`. Only the machine that owns the player's input source moves the Rigidbody (`PlayerWalkingComponent.UpdateMovement`, using Unity `Time.deltaTime` and `Rigidbody.AddForce`) and reports the position back as `PlayerView.ResponseData`. For other players the view just follows `CPosition`.

Consequences for scripted players:
- **DevTools dummies** (`InputSource = 0x0D0D0D0D`, `plateup/mods/DevTools/src/DummyPlayers.cs`) are "remote" to every machine. Sending them `Movement` does **not** walk them. Setting `CPosition` **teleports** them, and the view follows. Act, Grab and Secondary through `HandleNewInputData` **do** work. This is enough for most logic tests (e.g. FTF confinement: teleport outside, assert `LotRules` moved it back).
- **Scripted local players**: create them with `PlayerManager.GetPlayer(id, out p, true, InputSourceIdentifier.Identifier)` (the local machine's own source) and an id the real `InputSource` doesn't own. `PlayerView` then treats them as "my player". `PlayerWalkingComponent` asks `DefaultInputSource.GetCurrentInputData(id)`, gets false for the unknown id, and **falls back to `inputs.State.Movement` from ECS**. So `Movement` input should physically walk them with real collisions. VERIFIED by reading. Whether anything else in the local input stack trips on an unknown id is UNVERIFIED (E5).
- Keep-alive: vanilla disconnects players after 15 s without input (`Player.DeactivationProgress`, documented in DevTools' README). The harness sends every scripted player one `InputState` per frame anyway (its current "held" state).
- Limit: 4 players (`PlayerManager.MaxPlayers = 4`; RoT patches it).

#### Options compared

| Option | What it is | Effort | Reliability | Verdict |
|---|---|---|---|---|
| **(a) In-process harness mod** | Mod with a command server; acts through ECS and vanilla APIs | 3 to 5 days to a useful v1, then incremental | High: deterministic, focus-independent, can assert on state, survives window being covered | **Recommended** |
| (b) OS input injection (SendInput, AutoHotkey, pyautogui, ViGEm virtual pads) | Fake keys or pads against the window | Low to start, high to make robust | Low. Keyboard `SendInput` needs the window **focused**, so it steals focus from the user. Timing-dependent; no state to assert on; menu navigation is brittle. ViGEm needs a driver install and gives up to 4 real "controllers" (useful for testing the join flow itself), but positions are still blind. None of these tools are installed (`Get-Command`: no AutoHotkey; `python` is only the WindowsApps stub). | Only as a later, narrow add-on for "real controller join" tests |
| (c) Community tools | UnityExplorer (BepInEx/MelonLoader plugin), KitchenLib DevUI | UnityExplorer: needs BepInEx or MelonLoader, which PlateUp's own loader (KitchenMods) does not use. No PlateUp-specific report found [W1]. KitchenLib DevUI (Ctrl+Shift+T) is IMGUI for humans and has no scripting API. | Not automatable | Use DevUI tabs (DevTools, FTF dev menu) as **code to reuse**, not as the interface |
| (d) Hybrid | (a) plus OS-level window capture as a fallback screenshot, plus optional ViGEm for the join flow | +0.5 day | | Phase 4 only if needed |

### 4. Multiplayer

- Transports (VERIFIED, strings in `Kitchen.Networking.dll`, `SteamNetworking.dll`, `SteamPlatform.dll`): `LobbyNetworkTransport` / `SteamLobbyTransport` (Steam lobbies + Steam P2P, `"Rejected P2P with {0} (not in my lobby)"`), plus Photon (`PhotonRealtime`, `SteamPlatform.GetPhotonAuth`, likely crossplay). Join codes go through `NetworkServices.CreateTargetFromJoinCode` (`-join <code>`). **No LAN or direct-IP transport was found.**
- Two instances on one machine with one Steam account: both would get the same SteamID, and Steam P2P to your own SteamID in your own lobby is not a supported case. Expect it to fail. Both instances would also share `LocalLow\It's Happening\PlateUp` (saves, preferences) and race on it. UNVERIFIED; not worth the experiment unless the user wants it.
- A real second client needs a **second Steam account that owns PlateUp** on a second Windows session, VM or PC (Family Sharing does not allow the owner and borrower to play at once). That is outside what an agent can set up.
- **Practical ceiling: one host instance with up to 4 local players (scripted dummies and scripted local players).** On a host, views are built locally too (`RouterManager.SetupRouters`: host gets a `LocalViewRouter`), so views, HUD and lot visuals are exercised.
- Can be verified without a client: all host ECS, host views, per-player crews and indices, player join and leave (`Disconnect` request), dummies counted by the customer curve.
- **Cannot be verified**: client-only view code, `IsMyPlayer` on a client, anything that relies on the network round trip, KitchenLib's client sync.
- **Partial cover for the known bug class** (modded `IViewData` not crossing the network, see `plateup/docs/MOD_ROADMAP.md` "Lessons"): a `netcheck` command can serialize every view-data object the `LocalViewRouter` broadcasts with the same `MessagePackSerializer<List<INetworkData>>` the `NetworkRouter` uses (`RouterManager.SetupRouters`) and report types that throw. UNVERIFIED that the host path exercises the AOT formatter the same way a send does (E7).

### 5. Observing

**Focus and background.** `Application.runInBackground` defaults to false. When false, the player pauses when in the background, and it can be set at runtime [U2]. PlateUp's own setting is unknown. The decompiled assemblies never touch it (grep: no `runInBackground`, no `OnApplicationFocus` handlers), so it is the Unity project default. The harness sets `Application.runInBackground = true` at boot and logs the old value (E3). The game's own pause is ECS-only (`CGamePauseRequest`/`CGamePauseBlock` → `UpdateTime` sets `SGameTime.IsPaused` and forces `Time.timeScale` to 0/1, `Kitchen.Common/Kitchen/UpdateTime.cs`). It comes from menus, not from focus.

**Screenshots.**
- In-process, recommended: render the main camera, then the UI camera (`GameCreator.UICamera`), into a `RenderTexture`, `ReadPixels`, `EncodeToPNG`. This does not depend on the window being visible or focused. Whether it works while **minimized** is UNVERIFIED (Unity may skip rendering when the swap chain is zero-sized); E3 tests it. `ScreenCapture.CaptureScreenshot` is simpler (it reads the back buffer at end of frame) and works unfocused while visible; minimized is unknown.
- OS-level (`Graphics.CopyFromScreen` in PowerShell): needs the window visible, unobscured, on an unlocked desktop. It fails on a locked or disconnected session. `PrintWindow(PW_RENDERFULLCONTENT)` and Windows Graphics Capture cope with occluded but not minimized windows (general Windows behaviour, not verified here). Keep it as a fallback only.
- Locked session or RDP: the in-process capture should keep working while the process keeps rendering. UNVERIFIED (E3 optional).

**Structured state (primary assertion source).** `dump` command returns JSON. Minimum useful set:
- `scene`: `GameInfo.CurrentScene`, `Session.NetworkedPlayState`, `SDay.Day`, day or night (`SIsDayTime`/`SIsNightTime`), `STime` (TimeOfDay, DayLength), `SGameTime` (paused, speed), `SMoney`, `SGameOver`.
- `players`: per `CPlayer`: ID, Index, InputSource, `CPosition`, held item (`CItemHolder` → `CItem.ID` + GDO name), `CInputData`.
- `entities`: query by component type names, e.g. `{"all":["CFtfTruck"],"fields":true}`. Generic reflection over `IComponentData` fields, capped count. This covers FTF trucks, crews, reputation without the harness knowing FTF types.
- `appliances`: id, GDO name, tile, for layout assertions.
- `log`: lines since a marker, with exceptions flagged.

**Logs.** The default is `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\Player.log` (VERIFIED, exists). Unity rotates it to `Player-prev.log` on start. With `-logFile` [U1] the runner puts it straight in the results folder. Mod prefixes `[FTF] [AP2] [ARM] [RoT] [DevTools]` already exist. The harness adds `[HARNESS]`. The runner fails a run on any `Exception` or `NullReferenceException` line not in an allow-list. The allow-list must include the Discord `ResultException` and the `Fallback handler could not load library` noise seen in the current log.

### 6. Speed

- `Time.timeScale` is **useless**: `UpdateTime` overwrites it every frame (VERIFIED).
- `SGameTime.GameSpeed` exists, defaults to 1, is **never written by vanilla**, and multiplies `DeltaTime` (clamped `unscaledDeltaTime` ≤ 0.25 s × speed). Setting it to e.g. 4 speeds up every ECS timer: day clock (`AdvanceTime` uses `base.Time.DeltaTime`), cooking, patience. Player walking uses Unity `Time.deltaTime` and physics, so it is **not** sped up; scripted walks take real time. Values above about 4 risk big per-frame steps (a 0.25 × 8 = 2 s jump) skipping thresholds. UNVERIFIED tolerance (E6).
- Shorter days: write `STime.DayLength`. Instant end of day: vanilla `AdvanceTime` ends the day immediately when `SIsDebugSpeedrun` exists during daytime (VERIFIED). Start of day: `STriggerStartDay` (above).
- Frame rate: preferences `MaxFPS` (default 60) and `VSyncCount` (1) (`Preferences.cs`). The harness can uncap them for the session; simulation is time-based, so this mainly cuts real time for "wait N frames" steps.
- **Hot reload of a mod DLL: not feasible.** Mono in Unity cannot unload an assembly from the main domain. KitchenLib builds custom GDOs once into `GameData` at boot, and Harmony patches and registered `IModSystem` types are bound to the loaded assembly. Loading a renamed copy by bytes would duplicate GDO ids and systems. Conclusion: **every mod code change needs a game restart**. What can change without a restart: scenarios (data), preferences, and harness-driven state. The harness itself should never need a rebuild for a new test.
- One process across many scenarios: yes. `reset` = `Session.CreateGame(false,false)` (fresh HQ world). A batch of scenarios on the same build shares one boot.
- Realistic loop, unattended (estimates, E1 measures the boot): Docker build 20 to 40 s + deploy 1 s + cold start 30 to 50 s + scenario 20 to 90 s + teardown and restore 5 s ≈ **1.5 to 3 minutes**, with zero user time. The agent then reads the JSON, log and PNGs and iterates on its own.

### 7. Safety and side effects

- **Saves live in** `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\` (VERIFIED): `Profile\`, `Progress\` (HQ and progression), `Full\1..5\` (run slots), `ModData\KitchenLib\` (mod preferences and achievements), `UserData\`, `steam_autocloud.vdf`. The path is chosen by the platform (`Kitchen.Persistence/Kitchen/Persistence.cs` uses `SaveStorage(Platform.Current, "Profile")` etc. at `BeforeSplashScreen`, before mods run). **Redirecting the data path from a mod is too late**, so don't.
- **Plan: snapshot and restore.** Before launch the runner copies the whole folder to `results/<ts>/save-backup/` (it is small: KB to MB). After the process exits it restores the folder exactly (mirror), so the HQ, run slots and KitchenLib preference changes the harness made are rolled back. The runner refuses to start if `PlateUp.exe` is already running.
- **Steam Cloud** (`steam_autocloud.vdf` present = Auto-Cloud on): Steam may upload the test-modified files when the game exits, before the restore. The restore then wins locally, but the cloud copy is the test one until the next normal session uploads again. Whether a directly launched exe triggers the exit sync is UNVERIFIED. Safest: the user turns off Steam Cloud for PlateUp (game Properties → General) while harness testing is in use. Decision D3.
- **Achievements unlock while modded** (VERIFIED: this machine's `Player.log` shows `UnlockedAchievement: DISH_BURGER`, `CHEF_SCHOOL`, `WHAT_A_STATE` with KitchenLib and Harmony loaded). The harness Harmony-patches the platform achievement unlock and leaderboard submit to no-ops while `-harness` is on.
- **Workshop auto-updates**: KitchenLib can update between runs; the runner logs the KitchenLib version line (`Registered: KitchenLib:kitchenlib v...`) per run so a regression can be tied to it.
- **Leftover processes**: the runner owns the PID, has a hard timeout (default 5 min), kills `PlateUp.exe` (and `UnityCrashHandler64.exe` it spawned) on timeout or failure, and checks none is left.
- **Focus stealing**: a new window takes focus at launch, once per boot. Mitigations: `-w 1280 -h 720` windowed on `-monitor 2` if there is one. The harness then never needs focus. Unity's input system ignores keyboard input while unfocused by default, so the user typing elsewhere doesn't leak into the game (UNVERIFIED for this game's settings, E3).
- **User at the machine vs away**: away is the better fit (one boot steals focus; audio plays; set `OverallVolume` 0 via the harness). The user must not play PlateUp at the same time (shared saves). Locked-screen running depends on E3.
- **Mod deploy collisions**: `build.sh deploy` writes into the same `<game>\Mods\` the user plays from. The harness mod is inert unless `-harness` is on the command line, so leaving it deployed is harmless, but the runner removes it after a run by default (D2).

### 8. Agent workflow

```
pwsh plateup/mods/TestHarness/runner/run.ps1 -Scenario plateup/mods/TestHarness/scenarios/ftf-confinement.json `
     -Deploy FoodTruckFrenzy,DevTools -Timeout 300
```

The runner:
1. Checks Steam is running (`steam.exe` process) and PlateUp is not.
2. Runs each listed mod's `build.sh deploy` and the harness's.
3. Backs up the save folder.
4. Starts `PlateUp.exe -harness -harness-port 47811 -w 1280 -h 720 -logFile results\<ts>\player.log -noklbetawarning`.
5. Waits for `results\<ts>\ready.json` (written by the harness with pid and port) or `[HARNESS] ready` in the log (timeout 120 s).
6. Sends steps one at a time over TCP, saving every reply.
7. Writes `results\<ts>\report.json` + `summary.txt`.
8. Sends `quit`, waits 10 s, kills the process if needed, restores the saves.
9. Exits 0 (all asserts pass, no unexpected exceptions) or 1.

Scenario format: JSON (PowerShell reads it natively with `ConvertFrom-Json`; no Python here). Steps run in order; each step is one harness command plus optional `expect`.

```json
{
  "name": "ftf-confinement",
  "prefs": { "gmf.foodtruckfrenzy": { "devMatchNextRun": true }, "gmf.foodtruckfrenzy.config": { "truckCount": 2 } },
  "steps": [
    { "cmd": "new_game" },
    { "cmd": "wait_scene", "scene": "Franchise", "timeout": 60 },
    { "cmd": "add_player", "kind": "local", "count": 2 },
    { "cmd": "start_run", "seed": "ftftest1", "dish": "Burger" },
    { "cmd": "wait_scene", "scene": "Kitchen", "timeout": 60 },
    { "cmd": "wait_log", "match": "\\[FTF\\] Match started with 2 trucks", "timeout": 20 },
    { "cmd": "screenshot", "name": "setup" },
    { "cmd": "dump", "what": "entities", "all": ["CFtfTruck"], "save": "trucks",
      "expect": { "count": 2 } },
    { "cmd": "dump", "what": "players", "save": "players-before" },
    { "cmd": "teleport", "player": 0, "tile": [0, -6] },
    { "cmd": "wait_frames", "n": 10 },
    { "cmd": "dump", "what": "players", "save": "players-after",
      "expect": { "player0.inTruckArea": 0 } },
    { "cmd": "wait_log", "match": "\\[FTF\\] Player .* was outside truck 0's area", "timeout": 5 },
    { "cmd": "move", "player": 1, "dir": [0, -1], "seconds": 3 },
    { "cmd": "dump", "what": "players", "expect": { "player1.inTruckArea": 1 } },
    { "cmd": "screenshot", "name": "after" },
    { "cmd": "quit" }
  ]
}
```

(`inTruckArea` is an FTF-specific derived field. See "Mod test hooks" below. Preference keys above are illustrative; the real ids come from `ModCommon/src/Features.cs` and `FtfConfig.cs`.)

Results folder: `plateup/mods/TestHarness/results/<yyyyMMdd-HHmmss>-<scenario>/` (gitignored) with `player.log`, `steps.jsonl`, `*.png`, `*.json`, `report.json`, `save-backup/`.

---

## Design

### Components
1. **`plateup/mods/TestHarness/`**: a KitchenLib mod like the others: `TestHarness.csproj` (same references as DevTools + Harmony + `UnityEngine.ImageConversionModule`), `build.sh` → `../build-mod.sh`, `env/.env.template`, `README.md` with the "Conductor compatibility" opt-out (same wording as DevTools).
   - `HarnessBoot`: on mod init, if `-harness` is not in `Environment.GetCommandLineArgs()` it does nothing at all. Otherwise it sets `runInBackground`, starts the server and installs Harmony patches: a `GameCreator.Update` postfix as the **main-thread pump** (it runs every frame from boot, including the main menu where no ECS world exists; avoids the "MonoBehaviours created in OnPostActivate don't update" lesson), achievement and leaderboard no-ops, and optionally mute.
   - `CommandServer`: `TcpListener(IPAddress.Loopback, port)` on a background thread. Newline-delimited JSON request and response, one client at a time, plus a ready file. Commands go into a `ConcurrentQueue` and complete on the main thread. Loopback-only binding should not raise a firewall prompt (UNVERIFIED, E1). Fallback: file-drop directory.
   - `HarnessSystem : GenericSystemBase, IModSystem`: per-frame work inside the world. Scripted players' input each frame, button press/hold/release sequencing, `wait_*` conditions, timed moves.
   - `Commands/*`: one class per command; `Dump/*` with the generic component reflector.
   - `Capture`: camera to RenderTexture to PNG.
2. **`runner/run.ps1`** (+ `HarnessClient.psm1`): PowerShell 5.1, no installs. Backup and restore, deploy, launch, TCP client, assertions, report, cleanup.
3. **`scenarios/*.json`**: committed. One per feature under test; FTF ones grow with its milestones.

### Mod test hooks (optional, no compile-time coupling)
The harness looks for `public static` methods on a type named `<ModNamespace>.TestHooks` via reflection (e.g. `FoodTruckFrenzy.TestHooks.Describe(EntityManager) → object`, `Call("eliminate", args)`). A mod can expose derived facts (`inTruckArea`) and dev actions (the FTF dev menu's reputation buttons) without referencing the harness. Release builds are unaffected: it's just a static class that nobody calls without the harness.

### Command protocol
Request `{"id":7,"cmd":"dump","what":"players"}`. Response `{"id":7,"ok":true,"frame":1234,"t":56.2,"data":{...}}` or `{"id":7,"ok":false,"error":"..."}`. `wait_*` commands reply when the condition holds or on timeout (`ok:false`). Everything is idempotent where possible; the runner holds a scenario-level timeout as well.

### First ten commands
1. `status`: boot phase (`boot`/`menu`/`world`), scene, NetworkedPlayState, day, frame, harness version, loaded mods list.
2. `new_game {networked:false}`: `Session.CreateGame(networked, false)`. Also serves as reset.
3. `wait_scene {scene, timeout}` / `wait_frames {n}` / `wait_log {match, timeout}` (the harness hooks `Application.logMessageReceived`, so no file tailing is needed in-process).
4. `set_pref {mod, key, value}`: KitchenLib `PreferenceManager` by mod id (reflection on `Managers`). Plus `set_game_pref` for vanilla `Preferences` (volume, MaxFPS).
5. `add_player {kind: "dummy"|"local", count}` / `remove_player {index}`: DevTools technique; "local" uses the local input source id (see 3).
6. `input {player, act|grab|secondary: "press"|"hold"|"release", move:[x,y], seconds}` and `move` / `teleport {player, tile|pos}`: per-frame `InputState` via `HandleNewInputData`; teleport sets `CPosition` (for local players also through the view's forced position, `PlayerView.SetPosition` with `Force`).
7. `start_run {seed, dish, setting?}`: `CSeededRunInfo` override + dish pedestal + `CSelectorActivated`. `start_day`: `STriggerStartDay`. `end_day`: `SIsDebugSpeedrun` for one daytime frame. `restart_day`: `CRestartDayEvent`.
8. `time {speed, dayLength?}`: `SGameTime.GameSpeed`, `STime.DayLength`.
9. `dump {what: scene|players|entities|appliances, all:[...], any:[...], none:[...], limit}`.
10. `screenshot {name, width?, height?}` and `quit` (`Session.SoftExit` → `Platform.Current.Quit`, with a hard `Application.Quit` fallback).

Later: `spawn {appliance|item}` (reuse DevTools' `SpawnUtils` / `CCreateItem`), `money`, `hook {mod, name, args}` (TestHooks), `netcheck`, `log_mark`.

### Staying out of release builds
- It is its own mod folder and DLL. No other mod references it. It is never uploaded to the Workshop. Its README says so.
- It is inert without `-harness` (no listener, no patches), so a forgotten deployment cannot affect a normal play session.
- The runner deploys it at the start and removes `<game>\Mods\TestHarness\` at the end by default.
- `TestHooks` classes in feature mods are plain static code with no harness dependency; optionally wrap them in `#if TESTHOOKS` if the user wants them out of shipped DLLs entirely.

---

## Phased plan

**Phase 0: de-risk (agent ~2 h of building; user ~30 to 45 min supervising, at the machine).**
- 0a, no code. The user stays at the machine, with saves backed up first (runner-style copy):
  - **E1** launch: Steam running, run `PlateUp.exe -w 1280 -h 720 -logFile <scratch>\p.log -noklbetawarning` directly. Confirm windowed 1280×720, mods load, no Steam re-launch. Time the boot from launch to the splash log line.
  - **E2** no Steam: exit Steam, launch directly once, note whether it quits, hangs or runs. Kill after 60 s.
- 0b, a ~150-line `TestHarness` probe build (the user approves the build first). With `-harness` it:
  - logs the original `runInBackground` and sets it true;
  - logs a frame counter every 2 s;
  - auto-calls `Session.CreateGame(false,false)` 3 s after GameData is ready;
  - adds 1 dummy + 1 "local" scripted player;
  - walks the local one forward for 2 s and teleports the dummy;
  - takes screenshots at 5 s and 15 s;
  - logs `[HARNESS] probe done`.
  The user meanwhile clicks into another window (**E3**: does the frame counter keep going? does the screenshot while unfocused render?), then minimizes the game (E3b), and optionally locks the screen for 30 s (E3c). Confirms **E4** (HQ with scripted players only), **E5** (local scripted player walks and reports its position) and the loopback socket (firewall prompt or not).
- Exit criterion: E1, E3, E4 and E5 pass. If E3 fails (no simulation when unfocused even with `runInBackground`), the plan still works but needs the window left visible, which costs the user their screen while tests run.

**Phase 1: walking skeleton (2 days).** Command server, runner with backup, restore, deploy and cleanup, commands 1 to 3, 5, 9, 10, and `[HARNESS]` log checks. Scenario: "boot → HQ → 2 dummies → dump players → screenshot → quit". Useful on its own: a boot-and-load smoke test for every mod ("did anything throw at load or in HQ?").

**Phase 2: runs (1 to 2 days).** `start_run` (seeded), `start_day`/`end_day`, `time`, `set_pref`, input commands. Scenario: FTF dev match setup + confinement (above). Useful: FTF milestones B/C regression checks without the user.

**Phase 3: depth (1 to 2 days, as needed).** Generic entity dump filters, TestHooks discovery, `spawn`, `restart_day`, multi-scenario batches in one process, a `netcheck` MessagePack smoke test (**E7**), and an `all.ps1` that runs every scenario and prints a table.

**Phase 4 (optional).** OS-level capture fallback; ViGEm virtual pads (needs a driver install, D4) to test the real controller join flow and the splash; a second-machine client run if the user ever has a second account and PC.

Unverified items and their experiments:

| Id | Question | Experiment |
|---|---|---|
| E1 | Direct exe launch with Steam running works; `-w/-h` windowed; boot time; loopback socket has no firewall prompt | Phase 0a/0b |
| E2 | Behaviour without Steam running | Phase 0a |
| E3 | Sim and render keep going unfocused / minimized / locked with `runInBackground=true`; in-process screenshot works in each | Phase 0b frame counter + screenshots |
| E4 | HQ and franchise systems run fine with zero real players and no profile | Phase 0b |
| E5 | A player created with the local input-source id and an unknown player id walks from ECS `Movement` and reports its position | Phase 0b |
| E6 | `GameSpeed` 2 to 4 is stable; repeated `new_game` world rebuilds don't leak or break | Phase 2: same scenario 10× in one process, compare dumps |
| E7 | MessagePack smoke test catches non-vanilla view data the way a real send would | Phase 3: run against a known-bad type (AP2's history) |

## Risks and limits

- **Biggest: E3.** If PlateUp does not simulate while unfocused even with `runInBackground` forced on (e.g. something native pauses the player), tests need the visible window and the user can't use that screen during runs. Still useful while the user is away; less so while working.
- **E5 failing** means scripted players can't walk; tests fall back to teleport + ECS. That keeps most logic tests but loses "walk into a wall" and real-collision tests.
- **False confidence on multiplayer**: the harness will be green on things that break on a real client (FTF's hardest bug class). Every multiplayer-sensitive change still needs a human 2-machine session; the harness only shortens the path to that session.
- **Maintenance**: a game update can rename internals (`BeginRestaurant`, `STriggerStartDay`, `PlayerManager`). The harness touches more internals than any feature mod. Expect a fix-up after major game patches. KitchenLib updates are logged per run.
- **Save safety depends on the runner's restore**. A crash of the runner itself (not the game) could leave test saves in place. The backups are kept in the results folder for manual restore, and the runner restores on its next start if it finds an unfinished marker.
- **Steam Cloud** could sync test saves before restore unless turned off for PlateUp (D3).
- **Not worth it if**: the user's bugs are mostly visual or feel ("does the shutter look right", "is the camera framing good") or client-side. Then screenshots for the user to look at are the only win, and a lighter "auto-navigate to state X and screenshot" (Phase 1 + `start_run`) is the right stopping point.
- Building against `build-mod.sh` means the harness also needs Harmony (`HARMONY_DIR`), like FTF and RoT.

## Decisions (made by the user, 2026-11-25)

1. **Phase 0: go, kept brief.** One command (`runner/phase0.ps1`), about 5 minutes of game time, under 15 minutes of the user's time, with a short human checklist (TestHarness README).
2. **Deploy policy:** unattended deploy and replacement of mod DLLs in `<game>\Mods\` is fine. The runner removes TestHarness after each run (`-KeepHarness` to keep it).
3. **Steam Cloud:** the user manages it, and it is already off for PlateUp on this machine. The README says to keep it off while using the harness and where the setting is. It is not a step before Phase 0.
4. **When it runs:** also while the user works at the machine.
5. **No Phase 4:** no second Steam account or PC, no virtual gamepad driver, no driver installs.
6. **Achievements:** blocking them while the harness is active is OK (done).

## Built vs still proposed

Built (2026-11-25; builds with 0 warnings; never run in game):
- Mod `plateup/mods/TestHarness/`:
  - inert without `-harness`;
  - loopback TCP JSON-lines channel, with the `GameCreator.Update` postfix as the main-thread pump;
  - ready and heartbeat files, log capture, achievement and leaderboard blocking, muting;
  - commands: `status`, `log_mark`, `log`, `wait_log`, `wait_scene`, `wait_frames`, `wait_seconds`, `wait_entities`, `new_game`, `set_pref`, `prefs`, `add_player` (`dummy` and `local`), `remove_player`, `teleport`, `move`, `walk_to`, `button`, `start_run` (seed, dish, save slot, selector), `start_day`, `end_day`, `restart_day`, `time`, `dump` (`scene`, `players`, `appliances`, `entities` by component type name via reflection, `prefs`), `screenshot` (`screen` / `camera` / direct fallback, with blank detection), `call` (static test hooks), `quit`.
- Runner `runner/run.ps1` + `HarnessRunner.psm1`:
  - save backup and restore, with a leftover-restore marker;
  - deploy (optionally building first), launch with `-w 1280 -h 720 -logFile`, ready wait;
  - scenario steps with `save`, `expect` and `$references`;
  - `player.log` exception scan with an allow-list;
  - kill and cleanup in `finally`; `summary.txt`, `report.json`, exit code.
- `runner/phase0.ps1`: E1/E3/E4/E5 probe plus an optional `-NoSteamTest` (E2), writing `summary.md`.
- Scenarios: `smoke.json` and `ftf-milestone-b.json`.

Phase 0 and first runs (2026-11-25):
- **E1 confirmed:** direct launch with Steam running; about 15 s from launch to the harness being ready; 1280×720 windowed; the game's own `runInBackground` is already true; no firewall prompt.
- **E3 confirmed:** the game keeps running unfocused and minimized, and `screen` screenshots work in every state. The `camera` method renders a wrong camera, so don't use it.
- **E4 confirmed:** the HQ runs with only scripted players and no profile.
- **E5 confirmed after a fix:** a "local" scripted player walks with real physics and is stopped by walls, including FTF's invisible confinement walls. In Phase 0 it didn't move while KitchenLib's "A mod has been updated!" popup was open over the HQ. With the popup suppressed, the same setup walks. The popup's exact mechanism wasn't isolated.
- Also fixed:
  - `start_run` had started a run with dish 0 (an HQ placeholder paper). It now places a dish paper for a named base dish, default Salad.
  - New-recipe popups (they pause the restaurant) are turned off for test runs.
- Added after Phase 0: `interact`, `open_parcels`, `create_item` (including "what this customer ordered"), `wait_until`, `inspect_player`, `move async`, and `where`/`with` filters on entity lookups.
- E2 (behaviour without Steam) is still unmeasured.

Still proposed (not built): the `netcheck` MessagePack smoke test (E7), `spawn` and `money` commands, mod `TestHooks` classes in the feature mods, an OS-level capture fallback, the multi-scenario `all.ps1` table, and the E6 stability batch (the same scenario 10× in one process). Dropped by decision 5: ViGEm and a second client machine.

## Sources

- [U1] Unity 2020.3 Manual, *Unity Standalone Player command line arguments*: https://docs.unity3d.com/2020.3/Documentation/Manual/PlayerCommandLineArguments.html
- [U2] Unity 2020.3 Scripting API, *Application.runInBackground*: https://docs.unity3d.com/2020.3/Documentation/ScriptReference/Application-runInBackground.html
- [F1] Facepunch.Steamworks wiki, *Setting Up* and *FAQ* (steam_appid.txt not needed; Init fails if Steam is closed): https://wiki.facepunch.com/steamworks/Setting_Up, https://wiki.facepunch.com/steamworks/Frequently_Asked_Questions
- [S1] Valve Developer Wiki, *Command line options (Steam)* (`-applaunch <appid> [args]`, adds the game's configured launch options): https://developer.valvesoftware.com/wiki/Command_line_options_(Steam)
- [W1] Search for PlateUp + UnityExplorer found no PlateUp-specific reports; UnityExplorer needs BepInEx/MelonLoader: https://github.com/gibbed/UnityExplorer
- [K1] PlateUp wiki, KitchenLib docs: https://wiki.plateupgame.com/Modding/LibraryMods/KitchenLib/GettingStarted

Local evidence: decompiled sources under the session scratchpad `decomp\` (Kitchen.Common, KitchenMode, Kitchen.RestaurantMode, Kitchen.FranchiseMode, Kitchen.GameData, Kitchen.Persistence, KitchenLib). These do not survive the session; re-decompile with ILSpy in Docker as noted in `plateup/docs/MOD_ROADMAP.md`. KitchenMods, Kitchen.Networking, SteamPlatform, SteamNetworking and EarlyInit were **not** decompiled; findings about them come from metadata and string tables only. The install, `Player.log` (2026-10-12 session), the save folder layout, and `plateup/mods/DevTools/` are on this machine.
