# Changelog

All notable changes to this mod are recorded here, in [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format. The version is in `mod.json`.

## [Unreleased]

### Added

- `[XLR] Tables: N` log line whenever the restaurant's table count changes, to trace runs that start with the wrong number of tables.
- Test hooks for MechChef (`XLRestaurants.Testing.XLRTest`): force XL maps, layout and table report.
- Patience summary on the left of the screen while the camera follows you: the lowest queue, seating, ordering and food patience among all customers, each hidden when nobody is waiting that way. It uses the game's own panels, font and bars. Can be turned off under XLR Camera.

### Fixed

- The patience summary no longer breaks when Chef View and XL Restaurants are both installed (their copies of the panel clashed in Unity).
- Leaving customers at outer tables of XL restaurants no longer vanish on the spot, so they walk out and Automation: Phase 2 Plate Return couriers deliver their plates.

## [0.1.0] - 2026-11-28

### Added

- 8 players, with bunk beds in the HQ.
- Follow camera with a bird's-eye toggle and a follow zoom setting.
- XL restaurants: any map can be switched to a version twice as long and wide.
- More blueprints.
- Per-feature toggles under Options, Mod Preferences, XLR Features.
