# Changelog

All notable changes to this mod are recorded here, in [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format. The version is in `mod.json`.

## [Unreleased]

### Added

- Commands `spawn_appliance`, `appliance_info` and `find_free_tile`.
- Scenario `playtest-fixes.json` covering the first play test's fixes.
- Guide for writing scenarios: `docs/WRITING_SCENARIOS.md`.
- Offline scenario validation: `run.ps1 -Validate` (and automatically before every launch) checks JSON, commands and required arguments, `$name` references, `prefs`/`set_pref` keys against each mod's settings.json, and `call` hooks against the mod sources, reporting every problem at once without starting the game.
- Keep-going mode (`run.ps1 -KeepGoing` or `"keepGoing": true`): failed steps and checks are recorded and the scenario continues; only dependent steps (`$save` references, `"requires"`) are skipped. The summary lists every failure.
- Check op `contains`; checks may refer to their own step's `save`.
- In-game progress overlay during runs (scenario, step, cmd, PASS/FAIL tally, last failure, elapsed time), hidden in screenshots unless the step says `"overlay": true`; `run.ps1 -NoOverlay` turns it off. Command `overlay`; the console prints `[step/total]` progress.
- `tools/TypeHashScan`: finds the type behind a "Cannot find TypeIndex for type hash" log line.

## [0.1.0] - 2026-11-28

### Added

- Test-only mod that lets a script drive the game: scripted players, a seeded run, button presses, ECS state as JSON, screenshots and logs.
- PowerShell runner and JSON scenarios.
