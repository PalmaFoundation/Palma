#!/usr/bin/env bash
# SPDX-License-Identifier: MIT
# Copyright 2026 Palma / Innvt contributors.
#
# Phase 4 (P4.04) Full Unfiltered Pre-Release Regression Sweep for Palma.
#
# Executes (strictly inside Standard Sandbox, single-threaded hygiene, auto-scrubbed on EXIT):
#   1. Full Release build of Palma.slnx (0 Warnings / 0 Errors);
#   2. Full unfiltered Palma.Architecture.Tests (incl. License/Notice & ApplicationNotices.props guard);
#   3. Full unfiltered Palma.Core.Tests (AES-256 SQLCipher 4.19.0, BFS Kinship, GEDCOM 7.0, live native Rust MemKernel, <200ms shutdown drain);
#   4. Full unfiltered Palma.UI.Tests (Headless Avalonia Heritage Glassmorphism v3 Retina 2x parity);
#   5. Full unfiltered Repositories/Website contract test suite (node --test);
#   6. Signed macOS arm64 Palma.app packaging refresh + live --cold-launch-smoke;
#   7. Complete license & third-party notice verification across repository + staged packages;
#   8. Guaranteed workspace & Framework hygiene scrub (RESIDUAL_BUILD_DIRS=0, FW_OBJ_EXISTS=0).
#
# Usage (ONLY when Build Slot is granted by Coordinator):
#   ./scripts/run-prerelease-regression.sh [--include-mobile] [--include-cross-desktop]

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${APP_ROOT}/../.." && pwd)"
WEBSITE_ROOT="${REPO_ROOT}/Repositories/Website"
REAL_HOME="${HOME}"
NUGET_CACHE="${NUGET_PACKAGES:-${REAL_HOME}/.nuget/packages}"
DOTNET_BIN="${DOTNET_BIN:-$(command -v dotnet || echo /opt/homebrew/bin/dotnet)}"

INCLUDE_MOBILE=0
INCLUDE_CROSS_DESKTOP=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    --include-mobile) INCLUDE_MOBILE=1; shift ;;
    --include-cross-desktop) INCLUDE_CROSS_DESKTOP=1; shift ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
done

WORK_ROOT="${APP_ROOT}/.artifacts-prerelease"
DOTNET_HOME="${WORK_ROOT}/dotnet-home"
ARTIFACTS_BASE="${WORK_ROOT}/msbuild"

cleanup() {
  rm -rf "${WORK_ROOT}"
}
trap cleanup EXIT

mkdir -p "${DOTNET_HOME}" "${ARTIFACTS_BASE}"

echo "=== [1/7] Building Palma.slnx (Release, -m:1 -nr:false, isolated artifacts) ==="
(
  cd "${APP_ROOT}"
  HOME="${DOTNET_HOME}" \
  DOTNET_CLI_HOME="${DOTNET_HOME}" \
  NUGET_PACKAGES="${NUGET_CACHE}" \
  DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
  DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  AVALONIA_TELEMETRY_OPTOUT=1 \
  "${DOTNET_BIN}" build "${APP_ROOT}/Palma.slnx" \
    -c Release \
    -m:1 -nr:false --disable-build-servers \
    -p:RestoreConfigFile="${APP_ROOT}/nuget.config" \
    -p:RestoreSources="${NUGET_CACHE}" \
    -p:NuGetAudit=false \
    -p:UsedAvaloniaProducts= \
    -p:TreatWarningsAsErrors=true \
    -p:InnvtBuildArtifactsBase="${ARTIFACTS_BASE}"
)

BIN_ROOT="${ARTIFACTS_BASE}/palma/bin"

echo "=== [2/7] Running unfiltered Palma.Architecture.Tests ==="
HOME="${DOTNET_HOME}" DOTNET_CLI_HOME="${DOTNET_HOME}" \
  "${DOTNET_BIN}" "${BIN_ROOT}/Palma.Architecture.Tests/Release/net10.0/Palma.Architecture.Tests.dll"

echo "=== [3/7] Running unfiltered Palma.Core.Tests ==="
HOME="${DOTNET_HOME}" DOTNET_CLI_HOME="${DOTNET_HOME}" \
  "${DOTNET_BIN}" "${BIN_ROOT}/Palma.Core.Tests/Release/net10.0/osx-arm64/Palma.Core.Tests.dll"

echo "=== [4/7] Running unfiltered Palma.UI.Tests ==="
HOME="${DOTNET_HOME}" DOTNET_CLI_HOME="${DOTNET_HOME}" \
  "${DOTNET_BIN}" "${BIN_ROOT}/Palma.UI.Tests/Release/net10.0/osx-arm64/Palma.UI.Tests.dll"

echo "=== [5/7] Running unfiltered Website contract tests ==="
(cd "${WEBSITE_ROOT}" && node --test tests/*.test.mjs)

echo "=== [6/7] Refreshing macOS Palma.app + live --cold-launch-smoke ==="
bash "${SCRIPT_DIR}/package-macos.sh"
"${REPO_ROOT}/artifacts/packaging/macos/Palma.app/Contents/MacOS/Palma.Desktop" --cold-launch-smoke

NOTICE_ARGS=(--macos-app "${REPO_ROOT}/artifacts/packaging/macos/Palma.app")

if [[ "${INCLUDE_MOBILE}" == "1" ]]; then
  echo "=== [6b] Building & verifying P4.02 mobile targets (iOS Simulator + Android 16 KB APK) ==="
  bash "${SCRIPT_DIR}/package-ios-sim.sh"
  bash "${SCRIPT_DIR}/package-android.sh"
  NOTICE_ARGS+=(
    --ios-app "${REPO_ROOT}/artifacts/packaging/ios/Palma.iOS.app"
    --android-apk "${REPO_ROOT}/artifacts/packaging/android/Palma-0.1.0-android.apk"
  )
fi

if [[ "${INCLUDE_CROSS_DESKTOP}" == "1" ]]; then
  echo "=== [6c] Staging & verifying P4.03 Windows MSIX & Linux Snap layouts ==="
  bash "${SCRIPT_DIR}/package-windows.sh" --allow-managed-stage
  bash "${SCRIPT_DIR}/package-linux.sh" --allow-managed-stage
  NOTICE_ARGS+=(
    --windows-stage "${REPO_ROOT}/artifacts/packaging/windows/msix-layout-win-x64"
    --linux-stage "${REPO_ROOT}/artifacts/packaging/linux/snap-stage-linux-x64"
  )
fi

echo "=== [7/7] Running license & third-party notice verification ==="
bash "${SCRIPT_DIR}/verify-notices-and-licenses.sh" "${NOTICE_ARGS[@]}"

echo "SUCCESS: Palma full unfiltered pre-release regression sweep passed."
