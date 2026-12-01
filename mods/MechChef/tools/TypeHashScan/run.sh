#!/usr/bin/env bash
# Finds which type (and DLL) a Unity.Entities stable type hash belongs to, e.g. from the game log line
# "Cannot find TypeIndex for type hash N". Runs in Docker; nothing to install.
#
#   ./run.sh <hash>[,<hash>...] [<folder with mod DLLs>...]
#
# Always scans the game's Managed folder and KitchenLib (paths from ../../env/.env). Extra folders are scanned too,
# e.g. the Steam workshop content folder or <game>/Mods-harness-aside. Prints "MATCH <hash> <type> in <dll>".
set -euo pipefail
cd "$(dirname "$0")"
[[ $# -ge 1 ]] || { echo "usage: ./run.sh <hash>[,<hash>...] [<dll folder>...]" >&2; exit 2; }
source ../../env/.env
: "${PLATEUP_DIR:?PLATEUP_DIR not set in env/.env}"
: "${KITCHENLIB_DIR:?KITCHENLIB_DIR not set in env/.env}"
hashes="$1"; shift
mounts=(); scans=(/managed /kl)
i=0
for d in "$@"; do mounts+=(-v "$d:/scan$i:ro"); scans+=("/scan$i"); i=$((i + 1)); done
MSYS_NO_PATHCONV=1 docker run --rm \
  -v "$PWD:/src" \
  -v "${PLATEUP_DIR}/PlateUp_Data/Managed:/managed:ro" \
  -v "${KITCHENLIB_DIR}:/kl:ro" \
  ${mounts[@]+"${mounts[@]}"} \
  -w /tmp/scan \
  mcr.microsoft.com/dotnet/sdk:8.0 \
  bash -c 'cp /src/Program.cs /src/TypeHashScan.csproj . && dotnet run -c Release -- "$@" 2>/dev/null' _ "$hashes" "${scans[@]}"
