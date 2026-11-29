# PlateUp! mod manager: proposal

**Status (2026-11-28): revision 2, approved and built; not yet tested in game.** All six phases are implemented: `mods/*/mod.json`, `mods/Directory.Build.targets`, `mods/ModCommon/src/Settings/`, `tools/release.sh`, `.github/workflows/`, `tools/ModManager/`. Corrections found while building: TestHarness writes to `PlateUp\TestHarness\` (not `ModData\TestHarness\`), which no backup category includes; settings groups gained `menuInfo` and `menuCompact` to reproduce existing in-game pages; open check C3 passed for the manager (WPF single-file publish works in the Linux SDK container), but JSON libraries cannot be used inside MSBuild inline tasks, so `settings.json` is validated by a small console tool (`mods/ModCommon/tools/SettingsCheck/`).

Revision 2 adds real per-mod versioning (section 1), moves every mod setting into a ModCommon declaration file that both the game and the manager read (section 2), and automates releases (section 7). It replaces revision 1's "mod writes its schema at load" design. The reasons are in [Decisions](#decisions).

Written against the repo at `39098a8`, PlateUp! 1.5.3, KitchenLib 0.10.1b, Windows 11. Facts marked **VERIFIED** were read from this repo or this machine. Facts marked **UNVERIFIED** need the check named next to them, and those checks are collected in [Open checks](#open-checks).

## Recommendation

Build **PlateUp Mod Manager**, a single Windows `.exe` (C# / .NET 8 WPF, self-contained single file) at `tools/ModManager/`. Three repo changes support it.

**Repo changes**

1. **Versioning.** Each mod gets a `mod.json` holding its id, name, description, dev flag, dependencies and a **semantic version**, plus a `CHANGELOG.md`. The build stamps that version into the DLL. Release builds are stamped `0.2.0`. Everyday builds are stamped `0.2.0+dev.<commit>`. The size of each version bump is worked out from the changelog.
2. **Settings declarations.** Every setting a mod has (in-game options, feature toggles, and today's file-only tunables) is declared in a `settings.json` next to the mod. The build validates it and embeds it in the DLL. ModCommon reads it at load to register the KitchenLib preferences and build the in-game menus. The manager reads the same file from the installed DLL. Each setting is marked `menu` (in game and in the manager), `advanced` (manager only, behind **Show advanced settings**) or `dev` (manager only, behind **Show developer settings**). A build check rejects any preference created outside ModCommon, so no setting can skip the manager.
3. **Release automation.** `tools/release.sh` runs on the developer's machine (the mods need the local game DLLs to build). It works out which mods changed since the last release, bumps their versions from their changelogs, rebuilds them as release builds, runs the TestHarness smoke test in game, then commits, tags and pushes. A tag-triggered GitHub Actions workflow checks the DLLs, builds the manager and publishes the GitHub Release. A second workflow checks every push.

**The manager's tabs**

- **Mods**: install, update, uninstall, enable and disable. You choose between two channels. **Stable** compares installed versions with the latest release's versions. **Development** compares DLL bytes with `master`.
- **Settings**: every declared setting, with the in-game labels and choices.
- **Backups**: manual backups and selective restore, plus automatic backups before every restore and every mod install or update.
- **Options**: channel, game folder, backup folder, "Show developer mods".

The manager updates itself from GitHub Releases. It uses only public, unauthenticated GitHub endpoints, so it needs no server and no login.

---

## What the manager works with (VERIFIED)

| Thing | Where | Notes |
|---|---|---|
| Game folder | `<Steam library>\steamapps\common\PlateUp\PlateUp\` | Found from `libraryfolders.vdf` plus `appmanifest_1599600.acf` (app id 1599600). |
| Installed local mods | `<game>\Mods\<Folder>\<Mod>.dll` | What `mods/build-mod.sh deploy` creates. One folder per mod, no signature file needed. |
| Mod DLLs in the repo | `mods/<Mod>/bin/<Mod>.dll` | Committed on purpose. Seven of them: ARM, AP2, CEV, DevTools, FTF, RoT, TestHarness. Mods target `net472`. |
| Mod identity | `MOD_GUID` in each `src/Mod.cs` | e.g. `tic.chefseyeview`. Every `MOD_VERSION` is the constant `"0.1.0"`, passed to KitchenLib's `BaseMod` constructor and never bumped. There are no git tags yet. |
| Game data | `%USERPROFILE%\AppData\LocalLow\It's Happening\PlateUp\` | `Profile\`, `Progress\` (HQ), `Full\1..5\` (run slots), `UserData\`, `ModData\`, `steam_autocloud.vdf`, `Player.log`. |
| Mod settings | `ModData\KitchenLib\Preferences\<prefsId>\<prefsId>.plateupsave` | JSON array of `{ "Key", "Value" (string), "Type" }`, one file per KitchenLib `PreferenceManager`. KitchenLib provides `PreferenceBool`, `PreferenceInt`, `PreferenceFloat` and `PreferenceString` (strings in `KitchenLib-Workshop.dll`). |
| Other mod data | `ModData\<MOD_GUID>\` | e.g. ARM's `timemachine.txt`. |
| Dependencies | Workshop items KitchenLib `2898069883`, HarmonyX `2898033283` | Under `steamapps\workshop\content\1599600\`. |

**Settings that exist today.** Every in-game control is an `Option<bool>` or `Option<int>` selector.

| Prefs id | Settings | Shown in game? |
|---|---|---|
| `tic.<mod>` (ARM, AP2, CEV, FTF, RoT) | Feature toggles (`FeatureSet`) | Yes, "<Mod> Features" page |
| `tic.chefseyeview.camera` | fov, sensitivity, invertY, snapFacing | Yes |
| `tic.restaurantsoftexas.camera` | followZoom | Yes |
| `tic.foodtruckfrenzy.config` | about 35 ints (`FtfConfig.cs`) plus `devDishTruck0..n` | Only setupMinutes and finalDay (match settings menu). Dev dishes are in the dev menu. The rest are file-only. |

---

## 1. Versioning and mod metadata

### `mods/<Mod>/mod.json`

This file is the single source of truth for a mod's identity and version. It replaces revision 1's hand-kept `catalog.json`.

```json
{
  "id": "tic.chefseyeview",
  "name": "Chef's Eye View",
  "description": "First-person camera with readable indicators.",
  "version": "0.2.0",
  "dev": false,
  "requires": [ { "workshop": 2898069883, "name": "KitchenLib" } ],
  "gameVersion": ">=1.1.0"
}
```

- `version` is the **last released** version. Only `tools/release.sh` changes it.
- `dev: true` (TestHarness, DevTools) hides the mod in the manager unless **Show developer mods** is on.
- The build fails if `id` doesn't match `MOD_GUID`.

### Stamping the DLL

A new `mods/Directory.Build.targets` is picked up by every mod's `.csproj` automatically. It reads `mod.json` (a small MSBuild inline task) and sets:

| Property | Release build (`MOD_RELEASE=1`) | Everyday build |
|---|---|---|
| `Version` / `FileVersion` | `0.2.0` / `0.2.0.0` | same |
| `InformationalVersion` (shown as "Product version") | `0.2.0` | `0.2.0+dev.3f9c2a1` (`.dirty` added if the working tree had changes) |

`build-mod.sh` passes the commit and dirty flag in as environment variables, because the build container has no git. The `+dev...` suffix is semver **build metadata**: it reads as "0.2.0 plus unreleased changes" without sorting below `0.2.0`, which a `-dev` prerelease tag would do.

`Mod.cs` stops hard-coding the version:

```csharp
public static readonly string MOD_VERSION = ModInfo.Version(typeof(Mod).Assembly);        // "0.2.0", passed to BaseMod
public static readonly string MOD_BUILD   = ModInfo.BuildVersion(typeof(Mod).Assembly);   // "0.2.0+dev.3f9c2a1", logged at load
```

KitchenLib gets the plain `X.Y.Z`, so its version handling never sees build metadata. The `Loaded ...` log line prints `MOD_BUILD`, so `Player.log` shows exactly which build ran.

.NET builds are deterministic by default, and the Docker paths are always `/repo/...`. The same source and stamp therefore give the same bytes, so rebuilding without changes doesn't create a spurious update.

### Version rules (written into `docs/RELEASING.md`)

| Change | Bump | While below 1.0 |
|---|---|---|
| Breaks existing saves or runs, renames or removes a setting key, changes a feature's `bit` | major | minor |
| New feature, setting or appliance, or changed behaviour | minor | minor |
| Fixes only | patch | patch |

### Changelogs

Each mod gets a `mods/<Mod>/CHANGELOG.md` in the Keep a Changelog format, and the manager gets one in `tools/ModManager/`. Changes are written under `## [Unreleased]` as they're made, in subsections **Breaking**, **Added**, **Changed**, **Fixed**. The release script turns the subsections into the bump: Breaking means major, Added or Changed means minor, Fixed alone means patch. It then renames the section to the new version. The changelog is also the "what's new" text in the manager and in the release notes.

### Bundle and manager versions

- **Releases** are repo-wide tags in `vYYYY.MM.N` form (e.g. `v2026.12.1`). Each one carries every mod at its own semver.
- **The manager** has its own semver (`<Version>` in `ModManager.csproj`) and its own changelog. Self-update compares the manager's semver, not the tag.

---

## 2. Settings declarations (ModCommon)

### `mods/<Mod>/settings.json`

Every preference a mod has is declared here: label, type, default, limits and visibility. Here is CEV's file, shortened:

```json
{
  "schemaVersion": 1,
  "groups": [
    {
      "id": "features",
      "prefsId": "tic.chefseyeview",
      "title": "Chef's Eye View",
      "kind": "features",
      "runLocked": false,
      "settings": [
        { "key": "firstPerson", "bit": 0, "type": "bool", "default": false, "visibility": "menu",
          "label": "First person", "description": "First-person camera during service (F5 / hold R3 toggles)" },
        { "key": "targetMarker", "bit": 1, "type": "bool", "default": true, "visibility": "menu",
          "label": "Target marker", "description": "Outline on the tile Grab/Act will reach" }
      ]
    },
    {
      "id": "camera",
      "prefsId": "tic.chefseyeview.camera",
      "title": "Camera",
      "menuPage": "Chef's Eye View",
      "settings": [
        { "key": "fov", "type": "choice", "default": 1, "visibility": "menu", "label": "Field of view",
          "choices": [ { "value": 0, "label": "60" }, { "value": 1, "label": "75" }, { "value": 2, "label": "90" } ] },
        { "key": "invertY", "type": "bool", "default": false, "visibility": "menu", "label": "Invert look" }
      ]
    }
  ]
}
```

And a sample of FTF's file-only tunables, which become `advanced` and `dev`:

```json
{ "key": "truckCount", "type": "int", "default": 2, "min": 2, "max": 4, "visibility": "advanced",
  "label": "Trucks", "description": "Food trucks per match" },
{ "key": "repPopupTenths", "type": "int", "default": 10, "min": 1, "max": 50, "scale": 0.1, "unit": "s",
  "visibility": "advanced", "label": "Reputation popup time" },
{ "key": "devSetupSeconds", "type": "int", "default": -1, "min": -1, "max": 600, "visibility": "dev",
  "label": "Dev setup time override", "description": "-1 = use Setup minutes" }
```

**Types.**

| Type | KitchenLib preference | Required fields | In-game control |
|---|---|---|---|
| `bool` | `PreferenceBool` | `default` | Off / On selector |
| `choice` | `PreferenceInt` | `choices` (value + label) | Selector with the labels |
| `int` | `PreferenceInt` | `min`, `max`; optional `step`, `scale`, `unit` | Selector generated from the range. The build fails if a `menu` int has more than 50 steps. |
| `float` | `PreferenceFloat` | `min`, `max`, `step` | Selector generated from the range (same 50-step limit) |
| `string` | `PreferenceString` | `maxLength` | Not allowed with `menu` visibility |

**Visibility.**

| Value | In game | In the manager |
|---|---|---|
| `menu` | Yes | Always shown |
| `advanced` | No | Shown when **Show advanced settings** is ticked |
| `dev` | Only in a mod's own dev UI, if it has one | Shown when **Show developer settings** is ticked (also in Options) |

**Group fields.**

- `prefsId` names the KitchenLib `PreferenceManager`. Existing ids and keys are kept exactly, so **existing saved values carry over**.
- `kind: "features"` makes the group the mod's `FeatureSet`. Each feature needs an explicit `bit`, because bits are stored in saved runs (the run lock) and must never shift when the list is reordered. The build fails on duplicate or reused bits.
- `runLocked: true` makes the manager say "applies from the next run".
- `menuPage` groups several groups onto one in-game page (CEV shows features and camera together). `"menuPage": null` means the mod builds that page by hand. FTF's lobby match settings do this: the page still has to read and write through the declared handles, and its items are still `menu` items.

### Build-time checks (in `Directory.Build.targets`)

- `settings.json` is validated: known types, required fields present, `default` within limits or among the choices, unique keys per group, unique `bit`s, unique `prefsId`s, and `menu` ranges no longer than 50 steps.
- It is embedded in the DLL as the manifest resource `ModSettings.json`.
- **No setting can bypass the declarations.** The build fails if mod source outside `mods/ModCommon/` contains `new PreferenceManager(`, `RegisterPreference(` or `new Preference{Bool,Int,Float,String}(`.

### Runtime (ModCommon `src/Settings/`)

```csharp
public static class CEVSettings
{
    public static readonly ModSettings All = ModSettings.Load(typeof(Mod).Assembly); // reads the resource, registers prefs, Load()+Save()
    public static readonly ChoiceSetting Fov     = All.Choice("camera.fov");
    public static readonly BoolSetting   InvertY = All.Bool("camera.invertY");
}

float fov = FovDegrees[CEVSettings.Fov.Value];   // the C# side still maps choice values to meanings
```

- Handles are looked up by `group.key` when the class initialises. A missing key or the wrong type throws at load with a `[<prefix>] settings:` log line, which the TestHarness smoke test fails on.
- `.Value` clamps to the declared limits, as the hand-written clamps (`CEVSettings.FovIndex`, `FtfConfig.Clamp`) do today.
- `ModSettings.RegisterMenus()` builds a KitchenLib page for each `menuPage` from its `menu` items, in both the main menu and the pause menu, and replaces the hand-written page classes.
- `FeatureSet` is built from the features group. Appliances stay in C#: `Set.Appliances("plateReturn", () => new[] { ... })`.
- TestHarness's reflection-based `Prefs.cs` keeps working unchanged, because the KitchenLib managers and keys are the same.

### Migration

| Mod | Moves into `settings.json` | Code that goes away |
|---|---|---|
| ARM, AP2, RoT, FTF, CEV | Feature toggles, with bits matching today's `Set.Add` order | `Set.Add(...)` label and description arguments, `FeatureMenu` page classes |
| CEV | Camera group | `CEVSettings` registration and `CEVMenu` |
| RoT | Follow camera group | `FollowCameraSettings` registration and menu |
| FTF | Config group: setupMinutes and finalDay `menu` (custom page), gameplay tunables `advanced`, `dev*` keys `dev` | `FtfConfig.Load` / `Register` calls. `MatchSettingsMenu` switches to handles. |

`devDishTruckN` holds dish ids, which the manager can't name without game data. It becomes a `dev` int with the description "dish ID (0 = random)". The dev menu keeps showing dish names.

---

## 3. Mods tab

```
┌ PlateUp Mod Manager ─────────────────────────────── Channel: Stable ▾ ┐
│ [Mods] Settings  Backups  Options                    ⟳ Check for updates │
│                                                                          │
│  ● Food Truck Frenzy          0.3.1                     ✔ up to date     │
│  ● Chef's Eye View            0.2.0 → 0.3.0             [Update] What's new│
│  ○ Automation Phase 2         0.1.2 available           [Install]        │
│  ◐ Restaurants of Texas       0.2.0 (disabled)          [Enable]         │
│  ⚠ Adv. Restaurant Mechanics  0.2.0+dev.3f9c2a1  differs from Stable  [Switch] │
│                                                                          │
│  ⚠ KitchenLib is not subscribed on the Workshop. [Open Workshop page]     │
│  [Update all]                                       PlateUp: not running │
└──────────────────────────────────────────────────────────────────────────┘
```

**The installed version** is read from the DLL's Product version (`FileVersionInfo`), so it shows correctly even for DLLs the manager didn't install.

**Channels.**

| | Stable | Development |
|---|---|---|
| Source | `GET /repos/OWNER/plateup-mods/releases/latest`, then the `release.json` asset | `GET /repos/OWNER/plateup-mods/commits/master`, then `GET /git/trees/<sha>?recursive=1`, then each `mods/*/mod.json` (raw download) |
| Update available when | The release's version is higher than the installed version (semver, build metadata ignored) | The installed **git blob SHA** differs from the tree entry for `mods/<Mod>/bin/<Mod>.dll`. The blob SHA is `sha1("blob <size>\0" + bytes)`, computed locally. |
| Same version, different bytes (e.g. a `+dev` build installed) | Shows **differs from Stable**, with a Switch button | n/a |
| Lower version available | Shows **Switch to Stable 0.2.0 (older)** after a channel change | n/a |
| Download | Release asset, checked against `sha256` in `release.json` | `raw.githubusercontent.com/OWNER/plateup-mods/<commit>/mods/<Mod>/bin/<Mod>.dll`, pinned to the checked commit and checked against the blob SHA |
| What's new | CHANGELOG sections between the installed and the new version | The CHANGELOG `Unreleased` section at that commit, plus commit subjects touching the mod |
| API calls per check | 1 | 2 |

Unauthenticated GitHub allows 60 API calls an hour. Requests send `If-None-Match` (a `304` reply doesn't count), and the manager checks only at startup and on Check. Raw and asset downloads don't count.

**Install records.** `%LOCALAPPDATA%\PlateUpModManager\state.json` holds, per mod: channel, tag or commit, SHA-256 and time. A DLL that no longer matches its record (for example after `./build.sh deploy`) shows **changed outside manager**. The manager doesn't touch it until you press Reinstall.

**Operations.**

- **Install / update**: auto-backup, download to a temp file, verify, atomically replace `<game>\Mods\<Folder>\<Mod>.dll`, and remove any stale `.pdb`.
- **Uninstall**: delete the folder. Preferences and `ModData` are kept unless "also remove settings and data" is ticked.
- **Disable / enable**: move the folder to `%LOCALAPPDATA%\PlateUpModManager\disabled\` and back (outside the game folder; see C1).
- **Dependencies**: if a `requires` Workshop item is missing, show a warning with a `steam://url/CommunityFilePage/<id>` button.
- **Game running**: every write (DLLs, settings, restore) is blocked while a `PlateUp` process is running. Backups are allowed, with a warning.

---

## 4. Settings tab

```
┌ Settings ─────────────────────────────────────────────────────────┐
│ Mod: [Food Truck Frenzy 0.3.1 ▾]   ☐ Show advanced settings        │
│ ── Food Truck Frenzy Features ── (applies from the next run)       │
│  FTF match              [ Off | On ]                               │
│ ── Match ──                                                        │
│  Setup time             [ 1 min | 2 min | 3 min ]                  │
│  Final day              [ Day 4 … Day 8 ]                          │
│ ── Gameplay tuning ── (advanced)                                   │
│  Trucks                 [ 2 ▲▼ ]         2–4                        │
│  Reputation popup time  [ 1.0 s ▲▼ ]     0.1–5.0 s                  │
│                                [Reset group] [Reset all] [Save]    │
└────────────────────────────────────────────────────────────────────┘
```

- **The schema is read from the installed DLL** (the `ModSettings.json` manifest resource, via `System.Reflection.Metadata`; the DLL is never loaded or run). It always matches the installed build, works before the game has ever started, and works for disabled mods.
- **Controls.** `menu` items use the in-game selector. `advanced` and `dev` items use a spinner or slider within `min`/`max`, showing `scale` and `unit`. A text box with `maxLength` is used for strings.
- **Values.** They are read from the `.plateupsave` files. A value outside the declared limits shows "Custom (n)" and is left alone unless changed.
- **Saving.** The file is written in KitchenLib's exact format (values as strings, the same `Type` names). Keys it doesn't know are kept. It writes to a temp file and then renames. If a prefs file doesn't exist yet, it's created with every declared default plus the user's changes (see C5).
- **Older builds.** A mod built before `settings.json` existed has no resource. The manager then shows a plain editor with one control per stored key.
- **Multiplayer note** (shown for `runLocked` groups): the host's toggles are what a run locks in. Changing them on a client does nothing for that run, the same as in game.

---

## 5. Backups tab

```
┌ Backups ──────────────────────────────────────────────────────────┐
│ [Back up now]   Include: ☑ HQ & progress ☑ Run slots ☑ Profiles   │
│                          ☑ Mod settings & data ☑ UserData          │
│  2026-11-28 14:02  manual        "before day 15 attempt"  [Restore…]│
│  2026-11-28 13:40  auto: update Chef's Eye View 0.2.0→0.3.0 [Restore…]│
│  2026-11-27 21:15  auto: restore                          [Restore…]│
│  Backups folder: Documents\PlateUp Mod Manager\Backups   [Open]    │
└────────────────────────────────────────────────────────────────────┘
```

| Category | Folders |
|---|---|
| HQ & progress | `Progress\` |
| Run slots | `Full\` |
| Profiles | `Profile\` |
| Mod settings & data | `ModData\` |
| UserData | `UserData\` |

- **Never included:** `Player*.log` and `ModData\TestHarness\`. `steam_autocloud.vdf` is stored but never restored.
- **`backup.json` in each zip** records: time, reason, label, categories, game build id, and installed mods with **version** and SHA-256. A restore then notes "taken with Chef's Eye View 0.2.0, you have 0.3.0". It only informs and never blocks.
- **Restore** refuses while PlateUp is running, takes an auto-backup, then replaces each chosen category folder completely.
- **Automatic backups** happen before every restore and every mod install, update, channel switch or uninstall. The newest 10 automatic backups are kept. Manual backups are never deleted automatically.
- **Steam Cloud** (C2): restored files get their modified time set to "now", and a one-time note says "If Steam asks about a cloud conflict, choose the local files."

---

## 6. Options

- Update channel: Stable (default) or Development.
- Game folder: auto-detected, with a Browse override. Valid if it contains `PlateUp.exe`.
- Backups folder: default `%USERPROFILE%\Documents\PlateUp Mod Manager\Backups\`.
- Show developer mods: off.
- Show developer settings: off. (Show advanced settings is the checkbox on the Settings tab.)
- Check for updates on startup: on.

---

## 7. Release automation

### `tools/release.sh` (run locally)

It has to run on a developer machine because building mods needs the game's and KitchenLib's DLLs, which never go to CI. It runs under Git Bash, like the mods' `build.sh`.

```
tools/release.sh [--dry-run] [--bump <Mod>=major|minor|patch]... [--skip-harness] [--yes]
```

1. **Preflight.** On `master`, clean tree, in sync with `origin`, Docker running, every mod's `env/.env` present, PlateUp not running.
2. **Last release.** The newest `v*` tag. With no tag, this is the first release: every mod releases at its current `mod.json` version.
3. **Changed mods.** A mod has changed if anything differs since the tag under `mods/<Mod>/` (excluding `docs/`, `README.md` and `env/`), or under `mods/ModCommon/`, `mods/Directory.Build.targets`, `mods/build-mod.sh` or `linter/`. A change in any of the shared paths counts for every mod. The manager has changed if `tools/ModManager/` differs.
4. **Bumps.** Each changed mod's level comes from its CHANGELOG `Unreleased` subsections, or from `--bump` overrides. If a changed mod has an empty `Unreleased`, the script fills it with the commit subjects that touched the mod, under `### Changed`, and stops: "Review the changelogs and run again."
5. **Plan.** It prints a table of mod, old version, new version and reason, then stops if `--dry-run` was given.
6. **Apply.** It writes the new versions to `mod.json` (and `ModManager.csproj`), and renames `[Unreleased]` to `[0.3.0] - 2026-12-04` with a fresh empty `Unreleased` above it.
7. **Release builds.** For each bumped mod it runs `MOD_RELEASE=1 ./build.sh`. It then checks that **every** committed mod DLL's Product version equals its `mod.json` version with no `+dev`. Any mismatch is an error.
8. **In-game gate.** It deploys the release DLLs and runs the TestHarness `smoke` scenario (which restores saves afterwards). With `--skip-harness`, the release notes say "not smoke-tested in game".
9. **Publish.** It writes the release notes (the new CHANGELOG sections of every bumped mod and the manager) into an annotated tag `vYYYY.MM.N`, makes the commit `Release vYYYY.MM.N`, and runs `git push --atomic origin master <tag>`. Unless `--yes` is given, it asks for confirmation before pushing.

If anything fails before step 9, `git restore` / `git clean` on the touched paths puts everything back, and the script prints that command.

### `.github/workflows/release.yml` (on tag `v*`, `windows-latest`)

1. Check out the tag.
2. **Check.** For every `mods/*/mod.json`: the DLL exists, its Product version equals `version` with no `+dev`, and it contains the `ModSettings.json` resource. The workflow fails otherwise, which also catches tags pushed without the script.
3. **Build the manager.** `dotnet publish` single-file self-contained, then run its unit tests.
4. **Assets.** `PlateUpModManager.exe`, every mod DLL, and `release.json`:

   ```json
   { "tag": "v2026.12.1", "manager": { "version": "1.0.0", "sha256": "…" },
     "mods": [ { "id": "tic.chefseyeview", "folder": "ChefsEyeView", "name": "Chef's Eye View",
                 "version": "0.3.0", "dev": false, "requires": [ … ],
                 "asset": "ChefsEyeView.dll", "sha256": "…", "size": 123456 } ] }
   ```
5. `gh release create <tag> --notes-from-tag` with the assets.

The manager reads only `releases/latest`, which excludes drafts and prereleases. A failed workflow therefore leaves Stable on the previous release. Fix the problem and re-run the workflow, or delete the tag.

### `.github/workflows/check.yml` (every push and PR, `ubuntu-latest`)

It can't build mods (no game DLLs), but it checks:
- every `mod.json` and `settings.json` against JSON schemas in `docs/schemas/` (the same rules as the build checks);
- no preference created outside ModCommon (the same grep as the build);
- **stale DLL warning:** source under `mods/<Mod>/src` changed in the push but `bin/<Mod>.dll` didn't;
- **changelog warning:** source changed without a new line under `Unreleased`.

It also builds the manager and runs its tests (`EnableWindowsTargeting`).

### `docs/RELEASING.md`

The version rules, changelog conventions, the release command, and what to do when the workflow fails.

---

## 8. Self-update

At startup the manager compares its semver with `release.json`'s `manager.version`. If newer, it offers to update: download to a temp file, verify the SHA-256, rename the running exe to `PlateUpModManager.old.exe`, put the new one in place, restart, and delete `.old` on the next start. The manager always updates from Stable, whatever the mod channel. The exe is unsigned, so SmartScreen warns on first run (see Later).

---

## 9. Build and layout

```
mods/
  Directory.Build.targets      mod.json → version stamp; settings.json validate + embed; preference grep
  <Mod>/mod.json               identity, version, dependencies
  <Mod>/settings.json          every setting
  <Mod>/CHANGELOG.md
  ModCommon/src/ModInfo.cs     Version / BuildVersion from assembly attributes
  ModCommon/src/Settings/      ModSettings, setting handles, menu builder; FeatureSet built on it
tools/
  release.sh
  ModManager/
    ModManager.csproj          net8.0-windows WPF; imports ../../linter/csharp.props
    build.sh                   Docker: dotnet publish -r win-x64 --self-contained
                               -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
                               -p:EnableWindowsTargeting=true
    CHANGELOG.md
    src/  GameLocator, Channels/{Stable,Dev}, GitBlobHash, Installer, SemVer,
          Settings/{SchemaReader (PE resource), PreferenceFile}, Backups/, SelfUpdate, Views/
    tests/
docs/
  RELEASING.md
  schemas/mod.schema.json, schemas/settings.schema.json
.github/workflows/release.yml, check.yml
```

The exe is expected to be about 50 to 70 MB (self-contained, so users install nothing else).

**Testing.**
- Manager unit tests: semver comparison, blob hashing, PE resource reading, preference file round-trip (unknown keys and value formats kept), backup category selection, and channel status against recorded GitHub responses.
- ModCommon: the build-time validation itself, using sample bad `settings.json` files.
- In game (TestHarness): every migrated menu shows the same items and values as before. A value changed in the manager shows in game and takes effect. A manager install loads (`Player.log` `Loaded 0.3.0`).

---

## Phases

| Phase | Delivers | Touches mods? |
|---|---|---|
| 1. Versioning | `mod.json` ×7, `Directory.Build.targets` stamping, `ModInfo`, `MOD_VERSION` from assembly, CHANGELOGs, `RELEASING.md` | Yes (rebuild all; behaviour unchanged) |
| 2. Settings declarations | `settings.json` ×5, ModCommon `Settings/`, build checks, migration of all menus and `FtfConfig` | Yes. **In-game check that every value and menu survives.** |
| 3. Release tooling | `release.sh`, both workflows, schemas, then the first release `v2026.12.1` with mods only | No |
| 4. Manager core | Game detection, Mods tab on both channels, install records, game-running guard, auto-backup before install, self-update, then a manager release | No |
| 5. Settings tab | Schema from DLL, all controls, advanced and dev toggles, fallback editor | No |
| 6. Backups tab | Categories, restore, retention, Steam Cloud handling | No |

Phases 1 to 3 are worth doing even without the manager: they give real versions and repeatable releases.

## Later (not in scope)

- Code signing to remove the SmartScreen warning.
- Per-mod "pin this version".
- Including installed mod DLLs in backups so a restore rolls mods back too.
- A GitHub token option for shared IPs that hit 60 calls an hour.
- Dish names for FTF's dev dish settings (needs a game-data export).

## Open checks

| # | Question | How to check |
|---|---|---|
| C1 | Does KitchenMods load DLLs from nested folders under `<game>\Mods\`? | Put a mod at `Mods\.disabled\X\X.dll`, launch, and grep `Player.log`. This is only an optimisation, because disabled mods go outside the game folder. |
| C2 | What does Steam Auto-Cloud do after a restore? | Restore an older run slot with Steam running, launch, and record any dialog and which files win. |
| C3 | Do `dotnet publish` of a WPF single-file exe and the `Directory.Build.targets` inline task work in the Linux SDK container? | The first `build.sh` runs. Fallback for the manager: build only on the Windows runner. |
| C4 | Does KitchenLib re-save preference files while the game runs, other than at load and on menu changes? | Moot while writes are blocked when the game is running. |
| C5 | Does KitchenLib load a `.plateupsave` it didn't create (the manager writes one before first launch)? | Delete a mod's prefs folder, save a setting in the manager, launch, and check that the menu shows it. |
| C6 | Are the TestHarness smoke scenario and save restore reliable enough to gate releases? (The harness had not been run in game as of 2026-11-25.) | The harness's own Phase 0. Until it passes, use `release.sh --skip-harness`. |

## Decisions

**User, 2026-11-28 (revision 1)**

| Question | Decision |
|---|---|
| How updates are detected | **Two user-selectable channels**: Stable = latest GitHub Release, Development = new commits on `master`. |
| Manager distribution | **GitHub Releases with self-update.** |
| Release shape | **One bundle release** per tag: manager exe, every mod DLL, `release.json`. |
| Which mods are offered | **Dev mods hidden by default** behind "Show developer mods". |
| Automatic backups | **Before restores** and **before mod installs and updates**. |
| Proposal location | `docs/MOD_MANAGER_PROPOSAL.md` |
| Where setting labels come from | ~~The mod writes its own schema at load.~~ Superseded below. |

**User, 2026-11-28 (revision 2)**

| Request | How the proposal handles it |
|---|---|
| Better version numbers, free hand on versioning and release management | Per-mod semver in `mod.json`, stamped at build (`+dev.<sha>` for everyday builds), bumps derived from Keep a Changelog sections, CalVer bundle tags, separate manager semver. Stable compares versions; Development still compares bytes. |
| Every setting a mod declares must be adjustable in the manager, including ones not shown in game, behind an "advanced" option | All preferences declared in `settings.json` through ModCommon with `menu` / `advanced` / `dev` visibility. A build check forbids preferences created any other way. FTF's file-only tunables become `advanced`, its dev keys `dev`. |
| Automate release creation | `tools/release.sh` (detect changes, bump, release-build, harness gate, tag, push) plus `release.yml` (verify, build manager, publish) and `check.yml` (per-push checks). |

**Why the schema moved from "written at load" to "embedded at build":** a schema the game writes only exists after the mod has run once. It can also lag behind a newly installed DLL until the next launch. A declaration file embedded at build time is in the DLL from the start, always matches the installed build, and is validated by the compiler step. It's also the only design that can stop a mod from adding a setting the manager doesn't know about, which the revision 2 request needs. In game, the behaviour is the same as the revision 1 decision intended: the mod itself remains the source of its settings.
