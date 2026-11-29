# Releasing

Design and reasons: [MOD_MANAGER_PROPOSAL.md](MOD_MANAGER_PROPOSAL.md), sections 1, 2 and 7.

A release is a repo-wide tag `vYYYY.MM.N` (for example `v2026.12.1`; N counts up within the month). It carries every mod DLL at its own version, the PlateUp Mod Manager exe and `release.json`. You cut it with `tools/release.sh` on your machine. GitHub Actions then verifies and publishes it.

## Version rules

Each mod has its own semantic version in `mods/<Mod>/mod.json` (`version` is the last released version; only `tools/release.sh` changes it). The manager's version is the `<Version>` element in `tools/ModManager/Directory.Build.props`.

| Change | Bump | While below 1.0 |
|---|---|---|
| Breaks existing saves or runs, renames or removes a setting key, changes a feature's `bit` | major | minor |
| New feature, setting or appliance, or changed behaviour | minor | minor |
| Fixes only | patch | patch |

An everyday build is stamped `X.Y.Z+dev.<commit>` (`.dirty` added when the tree had changes). A release build (`MOD_RELEASE=1`) is stamped plain `X.Y.Z`. Committed DLLs must be release builds of the version in `mod.json`.

## Changelogs

Every mod has `mods/<Mod>/CHANGELOG.md` and the manager has `tools/ModManager/CHANGELOG.md`, in [Keep a Changelog](https://keepachangelog.com) format. Write each change under `## [Unreleased]` when you make it, in one of four subsections:

| Subsection | Meaning | Bump |
|---|---|---|
| `### Breaking` | See the first row above | major (minor below 1.0) |
| `### Added` | New feature or setting | minor |
| `### Changed` | Changed behaviour | minor |
| `### Fixed` | Bug fix | patch (when it is the only subsection) |

The highest level present wins. Entries under any other heading make the script stop. At release the script renames `## [Unreleased]` to `## [X.Y.Z] - date` and puts a fresh empty `## [Unreleased]` above it. The new sections are also the release notes, and the manager's "What's new" text.

`ModCommon` has no `mod.json` and no changelog. A change there counts as a change to every mod.

## Cutting a release

From Git Bash, at the repo root. Docker must be running, every mod needs its `env/.env`, and PlateUp must be closed (the smoke test starts the game).

```
tools/release.sh [--dry-run] [--bump <Mod>=major|minor|patch]... [--skip-harness] [--yes]
```

| Flag | Effect |
|---|---|
| `--dry-run` | Prints the plan (mod, old version, new version, reason) and stops. Changes nothing. Preflight problems are shown as warnings only. |
| `--bump <Mod>=<level>` | Forces that level for a mod, overriding the changelog, and releases the mod even if nothing changed. Repeatable. `<Mod>` is the folder name. Not allowed on the first release. |
| `--skip-harness` | Skips the in-game smoke test. The release notes then say "Not smoke-tested in game." |
| `--yes` | Does not ask before pushing. |

What it does:

1. **Preflight.** On `master`, clean tree, in sync with `origin`, Docker running, every mod's `env/.env`, PlateUp not running.
2. **Last release.** The newest `v*` tag. With none, this is the first release: every mod and the manager release at their current version, and each `[Unreleased]` section is renamed to that version.
3. **Changed mods.** A mod changed if anything under `mods/<Mod>/` differs since the tag, excluding `docs/`, `README.md` and `env/` (so a rebuilt `bin/<Mod>.dll` counts). A change under `mods/ModCommon/`, `mods/Directory.Build.targets`, `mods/build-mod.sh` or `linter/` counts for every mod. The manager changed if `tools/ModManager/` differs.
4. **Bumps.** From each changed item's `[Unreleased]` subsections, or from `--bump`. If a changed item has an empty `[Unreleased]`, the script drafts it from the commit subjects (under `### Changed`) and stops: review the changelog, commit it, and run again.
5. **Plan.** A table. Stops here with `--dry-run`.
6. **Apply.** New versions go into `mod.json` and `Directory.Build.props`; changelogs are renamed.
7. **Release builds.** `MOD_RELEASE=1 mods/<Mod>/build.sh` for each bumped mod (the manager is built by CI). Then every committed DLL's Product version must equal its `mod.json` version with no `+dev`.
8. **In-game gate.** Deploys the DLLs and runs MechChef `smoke` scenario (`mods/MechChef/runner/run.ps1`; see [its developer guide](../mods/MechChef/docs/DEVELOPMENT.md)). The runner restores your saves afterwards.
9. **Publish.** Makes the commit `Release vYYYY.MM.N`, an annotated tag with the new changelog sections as its message, and (after a y/N prompt unless `--yes`) runs `git push --atomic origin master <tag>`.

If anything fails before step 9, the script prints one command (`git restore ...` and `git clean ...` on the paths it touched) that puts the tree back. Run it, fix the cause, run the script again. If you decline the push, it prints how to discard the local commit and tag, or how to push later.

## What happens in CI

`.github/workflows/release.yml` runs on the `v*` tag push, on `windows-latest`:

1. Checks every `mods/*/mod.json`: the DLL exists, its Product version equals `version` with no `+dev`, and it embeds the manifest resource `ModSettings.json` if the mod has a `settings.json` (`tools/release/check-release-dlls.ps1`). This also catches tags pushed without the script.
2. Runs the manager's unit tests.
3. Publishes the manager as a single-file, self-contained `PlateUpModManager.exe`.
4. Writes `release.json` (`tools/release/make-release-json.ps1`): the manager's version and SHA-256, and per mod its id, folder, name, version, `dev`, `requires`, asset name, SHA-256 and size.
5. `gh release create <tag> --notes-from-tag` with the exe, every mod DLL and `release.json`.

`.github/workflows/check.yml` runs on every push and pull request (`ubuntu-latest`):

- validates every `mods/*/mod.json` and `mods/*/settings.json` against `docs/schemas/*.schema.json`. The schemas cannot express everything: that a `menu` int or float has at most 50 steps, that `default` lies within `min`/`max` or among the choices, and that keys, `bit`s and `prefsId`s are unique are checked by the build only;
- fails when `new PreferenceManager(`, `RegisterPreference(` or `new Preference{Bool,Int,Float,String}(` appears in `mods/*/src/**/*.cs` outside `mods/ModCommon`;
- warns (does not fail) when `mods/<Mod>/src` changed in the push but `bin/<Mod>.dll` did not (stale DLL), or when it changed but the mod's `CHANGELOG.md` gained no new bullet;
- runs the manager's tests with `-p:EnableWindowsTargeting=true`.

## When release.yml fails

The manager reads only `releases/latest`, so a failed workflow leaves Stable on the previous release. Nothing reaches users until it succeeds.

1. Open the run on GitHub and read the failing step.
2. If the cause is the workflow or the environment and the tagged commit is fine, re-run the failed run from the Actions tab. A re-run uses the workflow file from the tag's commit, so a change to the workflow itself needs the retag in step 4.
3. If a committed DLL is wrong (stale or `+dev` version, missing `ModSettings.json`): rebuild with `MOD_RELEASE=1 mods/<Mod>/build.sh`, commit the DLL to `master` and push.
4. Retag the fixed commit with the same release notes: `git push origin :refs/tags/<tag>`, `git tag -d <tag>`, `git tag -a <tag> -F <notes file>`, `git push origin <tag>`. The push re-triggers the workflow. Do not run `release.sh` again for this: the versions and changelogs are already released, so it would bump them a second time.
5. If `gh release create` fails because the release already exists: `gh release delete <tag>` and re-run the workflow.

## Tool locations

| File | Purpose |
|---|---|
| `tools/release.sh` | The release command |
| `tools/release/check-release-dlls.ps1` | DLL gate used by release.yml (Windows PowerShell 5.1) |
| `tools/release/make-release-json.ps1` | Writes `release.json`; runnable locally |
| `docs/schemas/mod.schema.json`, `docs/schemas/settings.schema.json` | Schemas used by check.yml |
