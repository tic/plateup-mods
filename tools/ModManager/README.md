# PlateUp Mod Manager

A Windows app (C# / .NET 8 WPF, one self-contained `PlateUpModManager.exe`) that installs, updates, disables and removes the mods in this repo, edits their settings, and backs up and restores PlateUp save data. The design is in [docs/MOD_MANAGER_PROPOSAL.md](../../docs/MOD_MANAGER_PROPOSAL.md).

## Tabs

- **Mods**: install, update, uninstall, enable and disable. Stable compares versions with the latest GitHub Release. Development compares the DLL's git blob SHA with `master`.
- **Settings**: every setting a mod declares in its `settings.json` (read from the installed DLL's `ModSettings.json` resource, never by loading the DLL), with advanced and developer settings behind checkboxes. Older builds without the resource get a plain editor over the stored keys.
- **Backups**: manual backups, selective restore, and automatic backups before every restore, install, update and uninstall (newest 10 kept).
- **Options**: channel, game folder, backups folder, developer mods and settings, check on startup.

The manager updates itself from the latest Stable release.

## Build and test

Do not run `dotnet` on the host. `build.sh` runs everything in the `mcr.microsoft.com/dotnet/sdk:8.0` container (Docker must be running):

```
./build.sh            # unit tests, then publish
./build.sh test       # unit tests only
./build.sh publish    # publish only
```

The exe lands in `dist/PlateUpModManager.exe` (about 65 MB, self-contained, so users install nothing else). Warnings are errors (`linter/csharp.props`).

## Layout

```
Directory.Build.props         the single <Version>, imports ../../linter/csharp.props
build.sh
src/ModManager.Core/          all logic, net8.0, no Windows dependency (unit-tested on Linux)
  GameLocator.cs              Steam libraryfolders.vdf + appmanifest_1599600.acf
  Channels/                   GitHubClient (ETag cache), StableChannel, DevChannel
  Installer.cs                scan, install, update, uninstall, enable, disable, dependency check
  Models.cs                   mod.json / release.json shapes, StatusCalculator
  PeReader.cs                 manifest resources and product version via System.Reflection.Metadata
  Settings/                   schema, validation, .plateupsave read/write
  Backups/                    zip backups, restore, retention
  SelfUpdate.cs               version check, SHA-256 verify, rename-running-exe swap, changelog parser
src/ModManager.App/           net8.0-windows WPF shell: views and view models only
tests/ModManager.Tests/       xunit tests of Core; Fixtures/ holds recorded-shape GitHub responses
```

The GitHub repository is the single constant `Constants.Repo` in `src/ModManager.Core/Constants.cs`.

## Where it keeps things

- `%LOCALAPPDATA%\PlateUpModManager\`: `state.json` (install records and known mods), `options.json`, `etag-cache.json`, `disabled\` (disabled mods live outside the game folder).
- Backups: `%USERPROFILE%\Documents\PlateUp Mod Manager\Backups\` by default.

## Safety rules the code enforces

- Every write (DLLs, settings, restore) is refused while a `PlateUp` process runs. Backups are allowed.
- Downloads are verified (SHA-256 on Stable, git blob SHA on Development) before anything on disk changes. Mod folder names from the catalog are checked so they cannot escape the Mods folder.
- Restore replaces whole category folders, never restores `steam_autocloud.vdf`, and keeps `ModData\TestHarness`. Backups exclude `Player*.log` and `ModData\TestHarness`.
- Preference files are written to a temp file, then renamed. Keys the manager does not know are kept.

## Not covered by automated tests

The WPF views, the real GitHub endpoints, the real game folder and a real self-update swap have not been exercised. See the "Open checks" in the proposal (C1 to C6) and test in game with the TestHarness before relying on a release.
