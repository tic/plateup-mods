#!/usr/bin/env bash
# Shared build for every mod under mods/. Builds <Mod>/<Mod>.csproj in a .NET SDK container against the
# local PlateUp + KitchenLib DLLs. Called by each mod's build.sh:
#   ./build.sh           build only (output: <Mod>/bin/<Mod>.dll)
#   ./build.sh deploy    build, then copy into <PLATEUP_DIR>/Mods/<Mod>/
set -euo pipefail

MOD="${1:?usage: build-mod.sh <ModName> [deploy]}"
ACTION="${2:-}"
MODS_DIR="$(cd "$(dirname "$0")" && pwd)"
MOD_DIR="${MODS_DIR}/${MOD}"

if [[ ! -f "${MOD_DIR}/env/.env" ]]; then
  echo "${MOD}/env/.env missing - copy env/.env.template and fill in paths" >&2
  exit 1
fi
set -a
# shellcheck disable=SC1091
source "${MOD_DIR}/env/.env"
set +a

: "${PLATEUP_DIR:?PLATEUP_DIR not set in env/.env}"
: "${KITCHENLIB_DIR:?KITCHENLIB_DIR not set in env/.env}"

# env/.env holds Windows paths (B:/...). Git Bash's docker accepts those as-is, but under WSL both docker and cp
# need the /mnt/<drive>/... form.
to_local_path() {
  if command -v wslpath >/dev/null 2>&1 && [[ "$1" =~ ^[A-Za-z]: ]]; then
    wslpath -u "$1"
  else
    printf '%s\n' "$1"
  fi
}
PLATEUP_DIR="$(to_local_path "$PLATEUP_DIR")"
KITCHENLIB_DIR="$(to_local_path "$KITCHENLIB_DIR")"

# Optional: Harmony workshop item (contains 0Harmony.dll), for mods that patch game code. Mounted at /harmony.
HARMONY_MOUNT=()
if [[ -n "${HARMONY_DIR:-}" ]]; then
  HARMONY_MOUNT=(-v "$(to_local_path "$HARMONY_DIR"):/harmony:ro")
fi

# Mount the repo root so the shared linter/csharp.props import resolves.
REPO_DIR="$(cd "${MODS_DIR}/.." && (pwd -W 2>/dev/null || pwd))"

# Version stamp (see Directory.Build.targets). The build container has no git, so work these out here.
# The mod's own bin/ is ignored for the dirty flag: it holds the build output and is committed.
MOD_BUILD_COMMIT="$(git -C "${MODS_DIR}" rev-parse --short=7 HEAD 2>/dev/null || true)"
MOD_BUILD_DIRTY=0
if [[ -n "$(git -C "${MODS_DIR}/.." status --porcelain -- . ":(exclude)mods/${MOD}/bin" 2>/dev/null)" ]]; then
  MOD_BUILD_DIRTY=1
fi
MOD_RELEASE="${MOD_RELEASE:-0}"

MSYS_NO_PATHCONV=1 docker run --rm \
  -e MOD_BUILD_COMMIT="${MOD_BUILD_COMMIT}" \
  -e MOD_BUILD_DIRTY="${MOD_BUILD_DIRTY}" \
  -e MOD_RELEASE="${MOD_RELEASE}" \
  -v "${REPO_DIR}:/repo" \
  -v "${PLATEUP_DIR}/PlateUp_Data/Managed:/managed:ro" \
  -v "${KITCHENLIB_DIR}:/kitchenlib:ro" \
  ${HARMONY_MOUNT[@]+"${HARMONY_MOUNT[@]}"} \
  -w "/repo/mods/${MOD}" \
  mcr.microsoft.com/dotnet/sdk:8.0 \
  dotnet build "${MOD}.csproj" -c Release -o "/repo/mods/${MOD}/bin" -nologo

if [[ "${ACTION}" == "deploy" ]]; then
  dest="${PLATEUP_DIR}/Mods/${MOD}"
  mkdir -p "$dest"
  cp "${MOD_DIR}/bin/${MOD}.dll" "$dest/"
  echo "Deployed to $dest"
fi
