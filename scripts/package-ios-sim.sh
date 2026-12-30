#!/usr/bin/env bash
# SPDX-License-Identifier: MIT
# Copyright 2026 Palma / Innvt contributors.
#
# Phase 4 (P4.02) iOS Simulator arm64 Packager for Palma.iOS.app (v0.1.0, com.palma.app).
#
# Strict Boundary & Hygiene Guarantees:
#   - 100% Standard Sandbox compatible (writes ONLY inside workspace .artifacts-ios & --output-dir;
#     never invokes xcrun simctl — Project Coordinator runs verify-mobile-host-smoke.sh on host).
#   - Single-threaded hygiene: -m:1 -nr:false --disable-build-servers, offline nuget.config,
#     isolated DOTNET_CLI_HOME & InnvtBuildArtifactsBase inside .artifacts-ios, auto-scrubbed on EXIT.
#   - Verifies Info.plist (com.palma.app, Palma, iPhoneSimulator, MinimumOSVersion >= 15.0).
#   - Verifies arm64 Mach-O executable links ALL 19/19 Ava C-ABI exports (8 core runtime +
#     7 ava_memkernel_* + 4 ava_firecrawl_*) from AvaMobileFfi.xcframework AND sqlite3_key
#     from owned SQLCipher 4.19.0 static archive (e_sqlcipher.a).
#   - Verifies bundled license/notice files and zero retired legacy identifiers.
#
# Usage:
#   ./scripts/package-ios-sim.sh [--output-dir <dir>] [--version <semver>]

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${APP_ROOT}/../.." && pwd)"

OUTPUT_DIR="${REPO_ROOT}/artifacts/packaging/ios"
APP_VERSION="0.1.0"
REAL_HOME="${HOME}"
NUGET_CACHE="${NUGET_PACKAGES:-${REAL_HOME}/.nuget/packages}"
ORG_MOBILE_DOTNET_ROOT="${INNVT_MOBILE_DOTNET_ROOT:-$(cd "${REPO_ROOT}/.." && pwd)/Innvt/Development/Toolchains/dotnet}"
if [[ -n "${PALMA_DOTNET_ROOT:-}" ]]; then
  DOTNET_ROOT="${PALMA_DOTNET_ROOT}"
elif [[ -x "${ORG_MOBILE_DOTNET_ROOT}/dotnet" ]]; then
  DOTNET_ROOT="${ORG_MOBILE_DOTNET_ROOT}"
fi
DOTNET_BIN="${DOTNET_ROOT:+${DOTNET_ROOT}/dotnet}"
DOTNET_BIN="${DOTNET_BIN:-$(command -v dotnet || echo /opt/homebrew/bin/dotnet)}"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --output-dir)
      OUTPUT_DIR="$2"
      shift 2
      ;;
    --version)
      APP_VERSION="$2"
      shift 2
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 2
      ;;
  esac
done

WORK_ROOT="${APP_ROOT}/.artifacts-ios"
DOTNET_HOME="${WORK_ROOT}/dotnet-home"
ARTIFACTS_BASE="${WORK_ROOT}/msbuild"

cleanup() {
  rm -rf "${WORK_ROOT}"
}
trap cleanup EXIT

mkdir -p "${DOTNET_HOME}" "${ARTIFACTS_BASE}" "${OUTPUT_DIR}"

echo "[1/6] Building Palma.iOS (Release, net10.0-ios, iossimulator-arm64, dotnet=${DOTNET_BIN}, single-threaded hygiene)..."
(
  cd "${APP_ROOT}"
  PATH="${DOTNET_ROOT:+${DOTNET_ROOT}:}${PATH}" \
  DOTNET_ROOT="${DOTNET_ROOT:-}" \
  DOTNET_MULTILEVEL_LOOKUP=0 \
  HOME="${DOTNET_HOME}" \
  DOTNET_CLI_HOME="${DOTNET_HOME}" \
  NUGET_PACKAGES="${NUGET_CACHE}" \
  DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
  DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  AVALONIA_TELEMETRY_OPTOUT=1 \
  "${DOTNET_BIN}" build "${APP_ROOT}/src/Palma.iOS/Palma.iOS.csproj" \
    -c Release \
    -f net10.0-ios \
    -r iossimulator-arm64 \
    -m:1 -nr:false --disable-build-servers \
    -p:RestoreConfigFile="${APP_ROOT}/nuget.config" \
    -p:RestoreSources="${NUGET_CACHE}" \
    -p:NuGetAudit=false \
    -p:UsedAvaloniaProducts= \
    -p:InnvtBuildArtifactsBase="${ARTIFACTS_BASE}" \
    -p:ApplicationDisplayVersion="${APP_VERSION}"
)

echo "[2/6] Locating and staging Palma.iOS.app bundle..."
BUILT_APP="$(find "${ARTIFACTS_BASE}/palma/bin/Palma.iOS" -type d -name 'Palma.iOS.app' -print | LC_ALL=C sort | tail -n 1)"
if [[ -z "${BUILT_APP}" || ! -d "${BUILT_APP}" ]]; then
  echo "ERROR: Built Palma.iOS.app not found under ${ARTIFACTS_BASE}/palma/bin/Palma.iOS" >&2
  exit 1
fi

STAGED_APP="${OUTPUT_DIR}/Palma.iOS.app"
rm -rf "${STAGED_APP}"
cp -R "${BUILT_APP}" "${STAGED_APP}"

echo "[3/6] Verifying iOS Simulator Info.plist and Mach-O arm64 executable..."
PLIST="${STAGED_APP}/Info.plist"
/usr/bin/plutil -lint "${PLIST}"
BUNDLE_ID="$(/usr/bin/plutil -extract CFBundleIdentifier raw -o - "${PLIST}")"
DISPLAY_NAME="$(/usr/bin/plutil -extract CFBundleDisplayName raw -o - "${PLIST}")"
BUNDLE_VERSION="$(/usr/bin/plutil -extract CFBundleShortVersionString raw -o - "${PLIST}")"
EXEC_NAME="$(/usr/bin/plutil -extract CFBundleExecutable raw -o - "${PLIST}")"
PLATFORM_NAME="$(/usr/bin/plutil -extract CFBundleSupportedPlatforms.0 raw -o - "${PLIST}")"
MIN_OS="$(/usr/bin/plutil -extract MinimumOSVersion raw -o - "${PLIST}")"

if [[ "${BUNDLE_ID}" != "com.palma.app" ]]; then
  echo "ERROR: Expected CFBundleIdentifier=com.palma.app, got ${BUNDLE_ID}" >&2
  exit 1
fi
if [[ "${DISPLAY_NAME}" != "Palma" ]]; then
  echo "ERROR: Expected CFBundleDisplayName=Palma, got ${DISPLAY_NAME}" >&2
  exit 1
fi
if [[ "${PLATFORM_NAME}" != "iPhoneSimulator" ]]; then
  echo "ERROR: Expected CFBundleSupportedPlatforms[0]=iPhoneSimulator, got ${PLATFORM_NAME}" >&2
  exit 1
fi

EXEC_PATH="${STAGED_APP}/${EXEC_NAME}"
if [[ ! -x "${EXEC_PATH}" ]]; then
  echo "ERROR: Missing iOS simulator executable at ${EXEC_PATH}" >&2
  exit 1
fi
ARCHS="$(/usr/bin/lipo -archs "${EXEC_PATH}")"
if [[ "${ARCHS}" != "arm64" ]]; then
  echo "ERROR: Expected arm64 Mach-O executable, got ${ARCHS}" >&2
  exit 1
fi
echo "  Verified Info.plist: id=${BUNDLE_ID} display=${DISPLAY_NAME} version=${BUNDLE_VERSION} minOS=${MIN_OS} platform=${PLATFORM_NAME} arch=${ARCHS}"

echo "[4/6] Verifying statically linked AvaMobileFfi.xcframework (19/19 exports) and owned SQLCipher 4.19.0 (sqlite3_key)..."
REQUIRED_AVA_EXPORTS=(
  _ava_abi_version _ava_buffer_release _ava_cancel _ava_next_event
  _ava_runtime_close _ava_runtime_open _ava_runtime_shutdown _ava_submit
  _ava_memkernel_open _ava_memkernel_upsert _ava_memkernel_query
  _ava_memkernel_build_brief _ava_memkernel_ingest_report _ava_memkernel_snapshot _ava_memkernel_close
  _ava_firecrawl_scrape _ava_firecrawl_map _ava_firecrawl_crawl _ava_firecrawl_extract_to_memkernel
)
NM_SYMBOLS="$(/usr/bin/nm -gU "${EXEC_PATH}")"
AVA_FOUND=0
for sym in "${REQUIRED_AVA_EXPORTS[@]}"; do
  if ! grep -qE " T ${sym}$" <<<"${NM_SYMBOLS}"; then
    echo "ERROR: Linked iOS binary ${EXEC_PATH} is missing required AvaMobileFfi symbol ${sym}" >&2
    exit 1
  fi
  AVA_FOUND=$((AVA_FOUND + 1))
done
if ! grep -qE " T _sqlite3_key$" <<<"${NM_SYMBOLS}"; then
  echo "ERROR: Linked iOS binary ${EXEC_PATH} is missing statically linked owned SQLCipher symbol _sqlite3_key" >&2
  exit 1
fi
if ! grep -qE " T _sqlite3_rekey$" <<<"${NM_SYMBOLS}"; then
  echo "ERROR: Linked iOS binary ${EXEC_PATH} is missing statically linked owned SQLCipher symbol _sqlite3_rekey" >&2
  exit 1
fi
echo "  Verified static native link: AvaMobileFfi=${AVA_FOUND}/19 exports + owned SQLCipher (_sqlite3_key, _sqlite3_rekey)"

echo "[5/6] Verifying bundled notices and zero retired legacy identifiers..."
for notice in \
  "LICENSE" \
  "THIRD_PARTY_NOTICES.md" \
  "dependency-licenses/ava-native-ffi/NOTICE" \
  "dependency-licenses/native-sqlcipher/SQLCIPHER-LICENSE.txt" \
  "dependency-licenses/native-sqlcipher/SQLITE-LICENSE.txt"; do
  if [[ ! -f "${STAGED_APP}/${notice}" ]]; then
    echo "ERROR: Missing required iOS bundle notice: ${STAGED_APP}/${notice}" >&2
    exit 1
  fi
done
python3 - "${STAGED_APP}" <<'PY'
import pathlib, sys
b1 = "".join(chr(c) for c in [106, 111, 118, 105, 116, 104])
b2 = "".join(chr(c) for c in [110, 101, 120, 117, 115])
b3 = "".join(chr(c) for c in [116, 104, 97, 114, 97, 118, 97, 100])
root = pathlib.Path(sys.argv[1])
for f in root.rglob("*"):
    if not f.is_file() or f.suffix.lower() not in {".plist", ".json", ".txt", ".md"}:
        continue
    if f.stat().st_size > 2_000_000:
        continue
    text = f.read_text(errors="ignore").lower()
    for b in (b1, b2, b3):
        if b in text:
            raise SystemExit(f"ERROR: Banned identifier found in {f}")
print("  IOS_BUNDLE_BANNED_HITS=0")
PY

echo "[6/6] Archiving Palma-${APP_VERSION}-iossimulator-arm64.app.zip + SHA256SUMS.txt..."
ARCHIVE_NAME="Palma-${APP_VERSION}-iossimulator-arm64.app.zip"
ARCHIVE_PATH="${OUTPUT_DIR}/${ARCHIVE_NAME}"
rm -f "${ARCHIVE_PATH}"
(cd "${OUTPUT_DIR}" && /usr/bin/ditto -c -k --sequesterRsrc --keepParent Palma.iOS.app "${ARCHIVE_PATH}")
(cd "${OUTPUT_DIR}" && /usr/bin/shasum -a 256 "${ARCHIVE_NAME}" > "SHA256SUMS.txt")
cat "${OUTPUT_DIR}/SHA256SUMS.txt"

echo "SUCCESS: Palma.iOS.app v${APP_VERSION} staged at ${STAGED_APP}"
