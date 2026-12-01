# Changelog

All notable changes to this mod are recorded here, in [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format. The version is in `mod.json`.

## [Unreleased]

### Added

- Test hooks for MechChef (`AutomationPhase2.Testing.AP2Test`): disposal shop filter check, courier and Plate Return reports, serving every waiting group.

### Changed

- Shorter, clearer blueprint descriptions in the style of the game's own.
- Plate Return is no longer sold in the shop. Research a Dish Rack blueprint to get it (and back). It now costs 250.
- Customers taking plates to a Plate Return visibly carry them.
- Garbage Disposal only appears in the shop when Picky Eaters is in play.
- Grease Trap now costs 60, Fume Hood 40.

## [0.1.0] - 2026-11-28

### Added

- Plate Return: customers drop dirty plates off on their way out.
- Grabbers empty full bins.
- Edit rotating grabbers in prep (hold Act).
- Smart grabber picker for choosing a grabber's filter in prep.
- Garbage Disposal, sink pre-wash phase and Food Scraps.
- Fume Hood and Grease Trap, which stop appliances making mess.
- Per-feature toggles under Options, Mod Preferences, AP2 Features, locked when a run starts.
