#!/usr/bin/env bash
# Builds and tests the PlateUp Mod Manager in a .NET SDK container (no host dotnet needed), then publishes the
# single-file Windows exe to tools/ModManager/dist/.
#   ./build.sh          test + publish
#   ./build.sh test     test only
#   ./build.sh publish  publish only
set -euo pipefail

ACTION="${1:-all}"
MM_DIR="$(cd "$(dirname "$0")" && pwd)"
# Mount the repo root so ../../linter/csharp.props resolves. pwd -W gives the Windows path under Git Bash.
REPO_DIR="$(cd "${MM_DIR}/../.." && (pwd -W 2>/dev/null || pwd))"
IMAGE="mcr.microsoft.com/dotnet/sdk:8.0"

run() {
  MSYS_NO_PATHCONV=1 docker run --rm \
    -v "${REPO_DIR}:/repo" \
    -v plateup-modmanager-nuget:/root/.nuget/packages \
    -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 \
    -w /repo/tools/ModManager \
    "${IMAGE}" "$@"
}

if [[ "${ACTION}" == "all" || "${ACTION}" == "test" ]]; then
  run dotnet test tests/ModManager.Tests/ModManager.Tests.csproj -c Release -nologo
fi

if [[ "${ACTION}" == "all" || "${ACTION}" == "publish" ]]; then
  rm -rf "${MM_DIR}/dist"
  run dotnet publish src/ModManager.App/ModManager.App.csproj -c Release -r win-x64 --self-contained \
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:EnableWindowsTargeting=true \
    -o /repo/tools/ModManager/dist -nologo
  ls -l "${MM_DIR}/dist"
fi
