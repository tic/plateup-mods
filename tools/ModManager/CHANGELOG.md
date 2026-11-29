# Changelog

All notable changes to the PlateUp Mod Manager are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.0.0] - 2026-11-28

### Added

- Mods tab: install, update, uninstall, enable and disable the mods of `tic/plateup-mods`, with a Stable channel (latest GitHub Release, compared by version) and a Development channel (commits on `master`, compared by git blob SHA).
- "Changed outside manager" detection from `state.json` install records, a Reinstall button, and a Workshop dependency warning.
- Settings tab: every declared setting read from the installed DLL's `ModSettings.json` resource, with value validation, advanced and developer visibility, reset, and a plain editor for older builds.
- Backups tab: manual backups by category, selective restore, automatic backups before restores and mod changes (newest 10 kept), Steam Cloud notes.
- Options tab: channel, game folder, backups folder, developer mods and settings, check on startup.
- Self-update from the latest Stable release (SHA-256 verified, running exe renamed aside).
- All writes blocked while PlateUp is running.
