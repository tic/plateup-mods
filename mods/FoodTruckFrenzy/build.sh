#!/usr/bin/env bash
# See ../build-mod.sh.   ./build.sh [deploy]
set -euo pipefail
cd "$(dirname "$0")"
exec ../build-mod.sh "$(basename "$PWD")" "$@"
