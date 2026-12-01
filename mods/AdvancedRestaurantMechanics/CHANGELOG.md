# Changelog

All notable changes to this mod are recorded here, in [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format. The version is in `mod.json`.

## [Unreleased]

### Added

- Test hooks for MechChef (`AdvancedRestaurantMechanics.Testing.ARMTest`): money, AI desk on/off, and a report of what the synced views show.
- Test hook `AdvancedRestaurantMechanics.OrderDisplay.OrderDisplayHudReport.Report`: the Order Display row's look and whether it is shown.

### Changed

- Order Display: the order row at the top of the screen uses the game's own panels and font, scales with the screen, and sits below the day bar.
- Order Display: with Chef View in first person, the order row steps aside while Chef View's ticket rail is on screen. The wall screen keeps working.

- The Time Machine is no longer sold in the shop. Research a Teleporter blueprint to get it, and research it again to turn it back.
- Shorter, clearer blueprint descriptions in the style of the game's own.
- AI Booking Desk: the blueprint now costs 60 (vanilla Medium, like the Blueprint Desk) instead of being free, both as a shop upgrade offer and when a desk is researched into it.
- AI Booking Desk: the Research Desk can now turn it back into any vanilla desk (Booking, Copying, Discount, Research or Blueprint Desk), so researching into it is no longer a dead end.

### Fixed

- Time Machine: the price placard and the microwave door, interior glow and countdown now show for players who aren't the host.
- Order Display: the order row at the top of the screen and the wall screen now work for players who aren't the host.
- AI Booking Desk: the robot's on/off lights and the grey shading of booked customers now show for players who aren't the host.

## [0.1.0] - 2026-11-28

### Added

- Time Machine: a rare appliance that restarts the day from the start-of-day autosave, for a fee that rises with each use.
- AI Booking Desk: a desk variant, sold as a free Office upgrade blueprint.
- Order Display: an appliance that shows the current orders.
- Per-feature toggles under Options, Mod Preferences, ARM Features, locked when a run starts.
