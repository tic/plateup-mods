#!/usr/bin/env bash
# Cut a release: work out which mods changed since the last v* tag, bump versions from the changelogs, rebuild as
# release builds, smoke-test in game, then commit, tag and push. See docs/RELEASING.md and
# docs/MOD_MANAGER_PROPOSAL.md section 7.
#
#   tools/release.sh [--dry-run] [--bump <Mod>=major|minor|patch]... [--skip-harness] [--yes]
#
# Runs under Git Bash on the developer machine (the mods need the local game DLLs to build).
#
# Test overrides (used only to test this script; leave unset for a real release):
#   RELEASE_BUILD_CMD       run instead of "mods/<Mod>/build.sh"; gets the mod name as $1 and MOD_RELEASE=1
#   RELEASE_HARNESS_CMD     run instead of the TestHarness smoke scenario
#   RELEASE_DLL_VERSION_CMD run instead of powershell.exe; gets the DLL path as $1, prints its product version
#   RELEASE_SKIP_TOOLCHAIN_CHECKS=1  skip the Docker, env/.env and "PlateUp running" preflight checks
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

DRY_RUN=0
SKIP_HARNESS=0
ASSUME_YES=0
declare -A BUMP_OVERRIDE=()

die() { echo "release: $*" >&2; exit 1; }
info() { echo "release: $*"; }

usage() {
  sed -n '2,8p' "$0" | sed 's/^# \{0,1\}//'
  exit "${1:-0}"
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --dry-run) DRY_RUN=1 ;;
    --skip-harness) SKIP_HARNESS=1 ;;
    --yes|-y) ASSUME_YES=1 ;;
    --bump)
      [[ $# -ge 2 ]] || die "--bump needs <Mod>=major|minor|patch"
      spec="$2"; shift
      [[ "$spec" =~ ^([A-Za-z0-9_.-]+)=(major|minor|patch)$ ]] || die "bad --bump '$spec' (want <Mod>=major|minor|patch)"
      BUMP_OVERRIDE["${BASH_REMATCH[1]}"]="${BASH_REMATCH[2]}"
      ;;
    -h|--help) usage 0 ;;
    *) echo "unknown argument: $1" >&2; usage 2 ;;
  esac
  shift
done

# ---------------------------------------------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------------------------------------------
MANAGER_DIR="tools/ModManager"
MANAGER_PROPS="${MANAGER_DIR}/Directory.Build.props"
MANAGER_CHANGELOG="${MANAGER_DIR}/CHANGELOG.md"
SHARED_PATHS=(mods/ModCommon mods/Directory.Build.targets mods/build-mod.sh linter)

# json_field <file> <key>: the first string value of "key" (single-line "key": "value" entries only).
json_field() {
  sed -n "s/^.*\"$2\"[[:space:]]*:[[:space:]]*\"\([^\"]*\)\".*\$/\1/p" "$1" | head -n 1 | tr -d '\r'
}

# set_json_version <file> <new>: rewrites only the first "version" string.
set_json_version() {
  sed -i "0,/\"version\"[[:space:]]*:[[:space:]]*\"[^\"]*\"/s//\"version\": \"$2\"/" "$1"
}

props_version() { sed -n 's#^.*<Version>\([^<]*\)</Version>.*$#\1#p' "$MANAGER_PROPS" | head -n 1 | tr -d '\r'; }
set_props_version() { sed -i "0,/<Version>[^<]*<\/Version>/s##<Version>$1</Version>#" "$MANAGER_PROPS"; }

is_semver() { [[ "$1" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; }

# bump_version <version> <major|minor|patch>
bump_version() {
  local M m p
  IFS=. read -r M m p <<<"$1"
  case "$2" in
    major) echo "$((M + 1)).0.0" ;;
    minor) echo "${M}.$((m + 1)).0" ;;
    patch) echo "${M}.${m}.$((p + 1))" ;;
  esac
}

# changelog_info <file>: prints "found=1 any=1 Breaking=0 Added=1 Changed=0 Fixed=0 other=0" for ## [Unreleased].
changelog_info() {
  awk '
    /^##[ \t]+\[Unreleased\]/ { found = 1; in_u = 1; next }
    in_u && /^##[ \t]+\[/ { exit }
    in_u && /^###[ \t]+/ { s = $0; sub(/^###[ \t]+/, "", s); sub(/[ \t\r]+$/, "", s); cur = s; next }
    in_u { l = $0; gsub(/[ \t\r]/, "", l)
           if (l != "") { any = 1
             if (cur == "Breaking" || cur == "Added" || cur == "Changed" || cur == "Fixed") seen[cur] = 1
             else other = 1 } }
    END { printf "found=%d any=%d Breaking=%d Added=%d Changed=%d Fixed=%d other=%d\n",
                 found, any, seen["Breaking"], seen["Added"], seen["Changed"], seen["Fixed"], other }
  ' "$1"
}

# level_from_info <version> <info line>: echoes major|minor|patch, or "" when Unreleased has no content.
level_from_info() {
  local ver="$1" info="$2" Breaking Added Changed Fixed other any
  eval "$info"
  [[ "$any" == 1 ]] || { echo ""; return; }
  [[ "$other" == 0 ]] || die "a changelog's Unreleased has entries outside Breaking/Added/Changed/Fixed; fix it"
  if [[ "$Breaking" == 1 ]]; then
    if [[ "${ver%%.*}" == 0 ]]; then echo minor; else echo major; fi
  elif [[ "$Added" == 1 || "$Changed" == 1 ]]; then echo minor
  else echo patch
  fi
}

# fill_unreleased <file> <textfile>: inserts the text under the ## [Unreleased] heading.
fill_unreleased() {
  awk -v tf="$2" '
    { print }
    !done && /^##[ \t]+\[Unreleased\]/ {
      cr = ($0 ~ /\r$/) ? "\r" : ""
      print cr; while ((getline l < tf) > 0) print l cr
      done = 1
    }
  ' "$1" >"$1.tmp" && mv "$1.tmp" "$1"
}

# rename_unreleased <file> <version> <date>: ## [Unreleased] -> fresh empty Unreleased + ## [version] - date.
# An empty section gets "### Added / - Initial release." so the notes are never blank.
rename_unreleased() {
  local file="$1" ver="$2" day="$3" info any
  info="$(changelog_info "$file")"; eval "$info"
  awk -v ver="$ver" -v day="$day" -v add_initial="$([[ "$any" == 1 ]] && echo 0 || echo 1)" '
    !done && /^##[ \t]+\[Unreleased\]/ {
      cr = ($0 ~ /\r$/) ? "\r" : ""
      print; print cr; print "## [" ver "] - " day cr
      if (add_initial == 1) { print cr; print "### Added" cr; print cr; print "- Initial release." cr }
      done = 1; next
    }
    { print }
  ' "$file" >"$file.tmp" && mv "$file.tmp" "$file"
}

# section_body <file> <version>: the text of ## [version] without its heading, trimmed.
section_body() {
  awk -v ver="$2" '
    $0 ~ "^##[ \t]+\\[" ver "\\]" { grab = 1; next }
    grab && /^##[ \t]+\[/ { exit }
    grab { print }
  ' "$1" | tr -d '\r' | sed -e '/./,$!d' | sed -e :a -e '/^\n*$/{$d;N;ba' -e '}'
}

dll_product_version() {
  local dll="$1"
  if [[ -n "${RELEASE_DLL_VERSION_CMD:-}" ]]; then
    bash -c "$RELEASE_DLL_VERSION_CMD" _ "$dll" | tr -d '\r'
  else
    local win; win="$(cygpath -w "$dll" 2>/dev/null || echo "$dll")"
    powershell.exe -NoProfile -NonInteractive -Command "(Get-Item -LiteralPath '$win').VersionInfo.ProductVersion" | tr -d '\r'
  fi
}

# ---------------------------------------------------------------------------------------------------------------
# Discover mods
# ---------------------------------------------------------------------------------------------------------------
MODS=()
for f in mods/*/mod.json; do
  [[ -f "$f" ]] || continue
  MODS+=("$(basename "$(dirname "$f")")")
done
[[ ${#MODS[@]} -gt 0 ]] || die "no mods/*/mod.json found"

for m in "${!BUMP_OVERRIDE[@]}"; do
  [[ -f "mods/$m/mod.json" ]] || die "--bump: unknown mod '$m' (known: ${MODS[*]})"
done

HAS_MANAGER=0
[[ -f "$MANAGER_PROPS" && -f "$MANAGER_CHANGELOG" ]] && HAS_MANAGER=1

# ---------------------------------------------------------------------------------------------------------------
# 1. Preflight
# ---------------------------------------------------------------------------------------------------------------
PROBLEMS=()
problem() { PROBLEMS+=("$1"); }

branch="$(git rev-parse --abbrev-ref HEAD)"
[[ "$branch" == master ]] || problem "not on master (on '$branch')"
[[ -z "$(git status --porcelain)" ]] || problem "working tree is not clean (commit or stash first)"
if git remote get-url origin >/dev/null 2>&1; then
  git fetch --quiet --tags origin || problem "git fetch origin failed"
  if git rev-parse --verify --quiet origin/master >/dev/null; then
    [[ "$(git rev-parse HEAD)" == "$(git rev-parse origin/master)" ]] || problem "master is not in sync with origin/master"
  else
    problem "origin/master does not exist"
  fi
else
  problem "no 'origin' remote"
fi
if [[ "${RELEASE_SKIP_TOOLCHAIN_CHECKS:-0}" != 1 ]]; then
  docker info >/dev/null 2>&1 || problem "Docker is not running"
  for m in "${MODS[@]}"; do
    [[ -f "mods/$m/env/.env" ]] || problem "mods/$m/env/.env is missing"
  done
  if tasklist.exe 2>/dev/null | grep -qi '^PlateUp\.exe'; then problem "PlateUp is running"; fi
fi
if [[ ${#PROBLEMS[@]} -gt 0 ]]; then
  for p in "${PROBLEMS[@]}"; do echo "release: preflight: $p" >&2; done
  if [[ $DRY_RUN == 1 ]]; then
    echo "release: (--dry-run: continuing despite preflight problems)" >&2
  else
    exit 1
  fi
fi

# ---------------------------------------------------------------------------------------------------------------
# 2. Last release
# ---------------------------------------------------------------------------------------------------------------
LAST_TAG="$(git tag -l 'v*' --sort=-v:refname | head -n 1)"
FIRST_RELEASE=0
if [[ -z "$LAST_TAG" ]]; then
  FIRST_RELEASE=1
  info "no v* tag: this is the first release; everything releases at its current version"
  [[ ${#BUMP_OVERRIDE[@]} -eq 0 ]] || die "--bump has no meaning on the first release"
else
  info "last release: $LAST_TAG"
fi

# ---------------------------------------------------------------------------------------------------------------
# 3. Changed mods
# ---------------------------------------------------------------------------------------------------------------
changed_since_tag() { # <pathspec>...
  [[ -n "$(git diff --name-only "$LAST_TAG" HEAD -- "$@")" ]]
}

declare -A CHANGED=() OLD_VER=() NEW_VER=() LEVEL=() REASON=() PATHS_OF=()
ITEMS=("${MODS[@]}")
[[ $HAS_MANAGER == 1 ]] && ITEMS+=("@manager")

for it in "${ITEMS[@]}"; do
  if [[ "$it" == "@manager" ]]; then
    OLD_VER[$it]="$(props_version)"
    PATHS_OF[$it]="$MANAGER_DIR"
  else
    OLD_VER[$it]="$(json_field "mods/$it/mod.json" version)"
    PATHS_OF[$it]="mods/$it"
  fi
  is_semver "${OLD_VER[$it]}" || die "$it: version '${OLD_VER[$it]}' is not X.Y.Z"

  if [[ $FIRST_RELEASE == 1 ]]; then
    CHANGED[$it]=1; REASON[$it]="first release"
  elif [[ "$it" == "@manager" ]]; then
    if changed_since_tag "$MANAGER_DIR"; then CHANGED[$it]=1; REASON[$it]="changed since $LAST_TAG"; else CHANGED[$it]=0; fi
  else
    if changed_since_tag "mods/$it" ":(exclude)mods/$it/docs" ":(exclude)mods/$it/README.md" ":(exclude)mods/$it/env"; then
      CHANGED[$it]=1; REASON[$it]="changed since $LAST_TAG"
    elif changed_since_tag "${SHARED_PATHS[@]}"; then
      CHANGED[$it]=1; REASON[$it]="shared code changed since $LAST_TAG"
    else
      CHANGED[$it]=0
    fi
  fi
  if [[ -n "${BUMP_OVERRIDE[$it]:-}" && "${CHANGED[$it]}" == 0 ]]; then
    CHANGED[$it]=1; REASON[$it]="forced by --bump"
  fi
done

# ---------------------------------------------------------------------------------------------------------------
# 4. Bumps (and changelog gap-filling)
# ---------------------------------------------------------------------------------------------------------------
changelog_of() { if [[ "$1" == "@manager" ]]; then echo "$MANAGER_CHANGELOG"; else echo "mods/$1/CHANGELOG.md"; fi; }
label_of() { if [[ "$1" == "@manager" ]]; then echo "ModManager"; else echo "$1"; fi; }

BUMPED=()
NEEDS_REVIEW=()
for it in "${ITEMS[@]}"; do
  [[ "${CHANGED[$it]}" == 1 ]] || continue
  cl="$(changelog_of "$it")"
  [[ -f "$cl" ]] || die "$cl is missing"
  info_line="$(changelog_info "$cl")"
  [[ "$info_line" == found=1* ]] || die "$cl has no '## [Unreleased]' section"

  if [[ $FIRST_RELEASE == 1 ]]; then
    NEW_VER[$it]="${OLD_VER[$it]}"; LEVEL[$it]="-"
    BUMPED+=("$it"); continue
  fi

  lvl="$(level_from_info "${OLD_VER[$it]}" "$info_line")"
  if [[ -z "$lvl" ]]; then
    # Nothing written under Unreleased: draft it from commit subjects and make the developer review it.
    paths=("${PATHS_OF[$it]}")
    [[ "$it" == "@manager" ]] || paths+=("${SHARED_PATHS[@]}")
    subjects="$(git log --format='- %s' "$LAST_TAG..HEAD" -- "${paths[@]}" || true)"
    [[ -n "$subjects" ]] || subjects="- Maintenance release."
    if [[ $DRY_RUN == 1 ]]; then
      info "$(label_of "$it"): Unreleased is empty; a real run would draft it from commit subjects and stop"
    else
      tf="$(mktemp)"; printf '### Changed\n\n%s\n' "$subjects" >"$tf"
      fill_unreleased "$cl" "$tf"; rm -f "$tf"
      info "$(label_of "$it"): Unreleased was empty; drafted it in $cl"
    fi
    NEEDS_REVIEW+=("$cl")
    lvl="${BUMP_OVERRIDE[$it]:-minor}"
  fi
  [[ -n "${BUMP_OVERRIDE[$it]:-}" ]] && lvl="${BUMP_OVERRIDE[$it]}"
  LEVEL[$it]="$lvl"
  NEW_VER[$it]="$(bump_version "${OLD_VER[$it]}" "$lvl")"
  BUMPED+=("$it")
done

if [[ ${#NEEDS_REVIEW[@]} -gt 0 && $DRY_RUN == 0 ]]; then
  echo
  echo "Review the changelogs, commit them, and run again:"
  printf '  %s\n' "${NEEDS_REVIEW[@]}"
  exit 1
fi

# ---------------------------------------------------------------------------------------------------------------
# 5. Plan
# ---------------------------------------------------------------------------------------------------------------
echo
printf '%-28s %-10s %-10s %-7s %s\n' "Mod" "Old" "New" "Bump" "Reason"
for it in "${ITEMS[@]}"; do
  if [[ "${CHANGED[$it]}" == 1 ]]; then
    printf '%-28s %-10s %-10s %-7s %s\n' "$(label_of "$it")" "${OLD_VER[$it]}" "${NEW_VER[$it]:-?}" "${LEVEL[$it]:--}" "${REASON[$it]}"
  else
    printf '%-28s %-10s %-10s %-7s %s\n' "$(label_of "$it")" "${OLD_VER[$it]}" "(same)" "-" "unchanged"
  fi
done
echo
[[ $HAS_MANAGER == 1 ]] || info "tools/ModManager has no Directory.Build.props/CHANGELOG.md yet: manager skipped"

if [[ ${#BUMPED[@]} -eq 0 ]]; then
  info "nothing to release"
  exit 0
fi
if [[ $DRY_RUN == 1 ]]; then
  info "--dry-run: stopping before any change"
  exit 0
fi

# ---------------------------------------------------------------------------------------------------------------
# 6. Apply
# ---------------------------------------------------------------------------------------------------------------
TODAY="$(date +%Y-%m-%d)"
TOUCHED=()
for it in "${BUMPED[@]}"; do
  [[ "$it" == "@manager" ]] || TOUCHED+=("mods/$it/mod.json" "mods/$it/bin")
  [[ "$it" == "@manager" ]] && TOUCHED+=("$MANAGER_PROPS")
  TOUCHED+=("$(changelog_of "$it")")
done

recovery() {
  echo >&2
  echo "release: FAILED before publishing. Nothing was committed or pushed. To undo every change this run made:" >&2
  echo "  cd \"$ROOT\" && git restore --source=HEAD --staged --worktree -- ${TOUCHED[*]} && git clean -fdq -- ${TOUCHED[*]}" >&2
}
RECOVERY_ARMED=1
trap '[[ "${RECOVERY_ARMED:-0}" == 1 ]] && recovery' EXIT
trap 'exit 130' INT TERM

for it in "${BUMPED[@]}"; do
  cl="$(changelog_of "$it")"
  if [[ $FIRST_RELEASE == 0 ]]; then
    if [[ "$it" == "@manager" ]]; then set_props_version "${NEW_VER[$it]}"; else set_json_version "mods/$it/mod.json" "${NEW_VER[$it]}"; fi
  fi
  rename_unreleased "$cl" "${NEW_VER[$it]}" "$TODAY"
  info "$(label_of "$it") -> ${NEW_VER[$it]}"
done

# ---------------------------------------------------------------------------------------------------------------
# 7. Release builds, then check every committed DLL
# ---------------------------------------------------------------------------------------------------------------
for it in "${BUMPED[@]}"; do
  [[ "$it" == "@manager" ]] && continue   # the manager is built by CI
  info "release build: $it"
  if [[ -n "${RELEASE_BUILD_CMD:-}" ]]; then
    MOD_RELEASE=1 bash -c "$RELEASE_BUILD_CMD" _ "$it"
  else
    MOD_RELEASE=1 "$ROOT/mods/$it/build.sh"
  fi
done

BAD=0
for m in "${MODS[@]}"; do
  want="$(json_field "mods/$m/mod.json" version)"
  dll="mods/$m/bin/$m.dll"
  if [[ ! -f "$dll" ]]; then echo "release: $dll is missing" >&2; BAD=1; continue; fi
  got="$(dll_product_version "$dll")"
  if [[ "$got" != "$want" || "$got" == *+dev* ]]; then
    echo "release: $dll product version is '$got', mod.json says '$want' (stale or non-release build)" >&2
    BAD=1
  fi
done
[[ $BAD == 0 ]] || die "DLL version check failed"
info "all committed DLLs match their mod.json versions"

# ---------------------------------------------------------------------------------------------------------------
# 8. In-game gate
# ---------------------------------------------------------------------------------------------------------------
NOTE_UNTESTED=""
if [[ $SKIP_HARNESS == 1 ]]; then
  NOTE_UNTESTED="Not smoke-tested in game."
  info "--skip-harness: $NOTE_UNTESTED"
else
  info "running the TestHarness smoke scenario (the game will start)"
  if [[ -n "${RELEASE_HARNESS_CMD:-}" ]]; then
    bash -c "$RELEASE_HARNESS_CMD" || die "smoke scenario failed"
  else
    extra=()
    for m in "${MODS[@]}"; do [[ "$m" == TestHarness ]] || extra+=("$m"); done
    mods_arg="$(IFS=,; echo "${extra[*]}")"
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(cygpath -w "$ROOT/mods/TestHarness/runner/run.ps1")" \
      -Scenario "$(cygpath -w "$ROOT/mods/TestHarness/scenarios/smoke.json")" -Mods "$mods_arg" \
      || die "smoke scenario failed (see mods/TestHarness/results/)"
  fi
  # The runner restores saves itself; the results folder is gitignored, so the tree should only hold our changes.
fi

# ---------------------------------------------------------------------------------------------------------------
# 9. Publish
# ---------------------------------------------------------------------------------------------------------------
ym="$(date +%Y.%m)"
n=0
while read -r t; do
  [[ -n "$t" ]] || continue
  k="${t##*.}"
  [[ "$k" =~ ^[0-9]+$ && "$k" -gt "$n" ]] && n="$k"
done < <(git tag -l "v${ym}.*")
TAG="v${ym}.$((n + 1))"

NOTES="$(mktemp)"
{
  echo "Release $TAG"
  echo
  [[ -z "$NOTE_UNTESTED" ]] || { echo "$NOTE_UNTESTED"; echo; }
  for it in "${BUMPED[@]}"; do
    if [[ "$it" == "@manager" ]]; then nm="PlateUp Mod Manager"; else nm="$(json_field "mods/$it/mod.json" name)"; [[ -n "$nm" ]] || nm="$it"; fi
    echo "## $nm ${NEW_VER[$it]}"
    echo
    section_body "$(changelog_of "$it")" "${NEW_VER[$it]}"
    echo
  done
} >"$NOTES"

git add -- "${TOUCHED[@]}"
git commit --quiet -m "Release $TAG"
git tag -a "$TAG" --cleanup=whitespace -F "$NOTES"
rm -f "$NOTES"
RECOVERY_ARMED=0

echo
git show --no-patch --format='%h %s' HEAD
git tag -n99 "$TAG"
echo
if [[ $ASSUME_YES != 1 ]]; then
  read -r -p "Push master and $TAG to origin now? [y/N] " ans || ans=n
  if [[ ! "$ans" =~ ^[Yy]$ ]]; then
    echo "Not pushed. The release commit and tag exist locally. To discard them:"
    echo "  git tag -d $TAG && git reset --hard HEAD~1"
    echo "To publish later: git push --atomic origin master $TAG"
    exit 1
  fi
fi
git push --atomic origin master "$TAG" || {
  echo "release: push failed. The commit and tag are still local; fix the cause and run: git push --atomic origin master $TAG" >&2
  echo "         (or discard: git tag -d $TAG && git reset --hard HEAD~1)" >&2
  exit 1
}
info "released $TAG. The GitHub workflow publishes the assets: watch the Actions tab."
