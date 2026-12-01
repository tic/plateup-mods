# Changelog

All notable changes to this mod are recorded here, in [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format. The version is in `mod.json`.

## [Unreleased]

### Added

- `ModCommon.Hud.PatienceHud.Report` test hook: which mod draws the patience panel and its rows.
- Patience summary on the left of the screen in first person: the lowest queue, seating, ordering and food patience among all customers, each hidden when nobody is waiting that way. Can be turned off in Mod Preferences.
- Indicators at eye level: in first person, order bubbles, patience bars, bells, progress bars and event icons sit just above the table, counter or customer they belong to. They keep a steady size on screen near or far, and fade out when right in front of your face or beside you. On by default; switch it off under Mod Preferences → Chef View to get the old look.
- Coin and heart popups over paying tables now turn to face you in first person too.
- `ChefView.Hud.HudReport.Report` test hook: HUD look, ticket and arrow counts, and eye-level indicator counts.

### Changed

- The ticket rail, edge arrows and patience summary now use the game's own panels, font and bars.
- The ticket rail shrinks its tickets to fit narrow screens (4:3), and edge arrows keep clear of the rail and the patience summary.

### Fixed

- Advanced Restaurant Mechanics' order row no longer overlaps the ticket rail: it steps aside while the rail is on screen.

- The patience summary no longer breaks when Chef View and XL Restaurants are both installed (their copies of the panel clashed in Unity).

## [0.1.0] - 2026-11-28

### Added

- First-person camera during service, from your own chef's eyes, with a target marker showing what Grab and Act will reach.
- Carried items drawn in front of you, blue sky, and order bubbles and bars that face you.
- HUD with a ticket rail and edge markers, built only from what the client already shows.
- Overhead peek, and keyboard and gamepad controls with a Mod Preferences page.
