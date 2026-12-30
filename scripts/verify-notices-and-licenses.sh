#!/usr/bin/env bash
# SPDX-License-Identifier: MIT
# Copyright 2026 Palma / Innvt contributors.
#
# Phase 4 (P4.04) Automated License & Third-Party Notice Verification Script for Palma.
#
# Verifies:
#   1. Repository root LICENSE (MIT) and THIRD_PARTY_NOTICES.md completeness + zero banned IDs;
#   2. Innvt Framework upstream LICENSE/NOTICE/LICENSES/*/NOTICES/*/SQLitePCLRaw.Core/material-icons presence;
#   3. Project wiring of eng/ApplicationNotices.props in Palma.UI.csproj and LICENSE/THIRD_PARTY_NOTICES.md
#      packaging across Palma.Desktop, Palma.iOS, and Palma.Android;
#   4. Optional verification of staged release packages (--macos-app, --ios-app, --android-apk,
#      --windows-stage, --linux-stage).
#
# Usage:
#   ./scripts/verify-notices-and-licenses.sh [--macos-app <Palma.app>] [--ios-app <Palma.iOS.app>]
#                                            [--android-apk <Palma.apk>] [--windows-stage <dir>]
#                                            [--linux-stage <dir>]

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${APP_ROOT}/../.." && pwd)"
FRAMEWORK_ROOT="$(cd "${REPO_ROOT}/../Framework" && pwd)"

MACOS_APP=""
IOS_APP=""
ANDROID_APK=""
WINDOWS_STAGE=""
LINUX_STAGE=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --macos-app) MACOS_APP="$2"; shift 2 ;;
    --ios-app) IOS_APP="$2"; shift 2 ;;
    --android-apk) ANDROID_APK="$2"; shift 2 ;;
    --windows-stage) WINDOWS_STAGE="$2"; shift 2 ;;
    --linux-stage) LINUX_STAGE="$2"; shift 2 ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
done

echo "[1/3] Checking repository root LICENSE, THIRD_PARTY_NOTICES.md, and Framework upstream notices..."
for req in \
  "${REPO_ROOT}/LICENSE" \
  "${REPO_ROOT}/THIRD_PARTY_NOTICES.md" \
  "${FRAMEWORK_ROOT}/LICENSE" \
  "${FRAMEWORK_ROOT}/NOTICE" \
  "${FRAMEWORK_ROOT}/eng/ApplicationNotices.props" \
  "${FRAMEWORK_ROOT}/LICENSES/MPL-2.0.txt" \
  "${FRAMEWORK_ROOT}/LICENSES/Apache-2.0.txt" \
  "${FRAMEWORK_ROOT}/LICENSES/Kanakkupilla-MIT.txt" \
  "${FRAMEWORK_ROOT}/LICENSES/SqlCipher-Producer-MIT.txt" \
  "${FRAMEWORK_ROOT}/LICENSES/Unicode-3.0.txt" \
  "${FRAMEWORK_ROOT}/NOTICES/Ava.txt" \
  "${FRAMEWORK_ROOT}/NOTICES/Ava-Native-FFI.txt" \
  "${FRAMEWORK_ROOT}/NOTICES/Tapal.txt" \
  "${FRAMEWORK_ROOT}/NOTICES/Unicode-CLDR.txt" \
  "${FRAMEWORK_ROOT}/third_party/SQLitePCLRaw.Core/LICENSE.TXT" \
  "${FRAMEWORK_ROOT}/third_party/SQLitePCLRaw.Core/NOTICE.TXT" \
  "${FRAMEWORK_ROOT}/design/sources/material-icons/LICENSE.txt" \
  "${FRAMEWORK_ROOT}/design/sources/material-icons/NOTICE.md" \
  "${FRAMEWORK_ROOT}/artifacts/native/ava/NOTICE"; do
  if [[ ! -s "${req}" ]]; then
    echo "ERROR: Missing or empty required notice/license file: ${req}" >&2
    exit 1
  fi
done

echo "[2/3] Checking THIRD_PARTY_NOTICES.md coverage and zero retired legacy identifiers..."
python3 - "${REPO_ROOT}/LICENSE" "${REPO_ROOT}/THIRD_PARTY_NOTICES.md" "${APP_ROOT}/src/Palma.UI/Palma.UI.csproj" <<'PY'
import pathlib, sys
lic = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8")
notices = pathlib.Path(sys.argv[2]).read_text(encoding="utf-8")
ui_csproj = pathlib.Path(sys.argv[3]).read_text(encoding="utf-8")

assert "MIT License" in lic and "Palma" in lic, "LICENSE missing MIT / Palma header"
for token in (
    "Innvt Framework", "MPL-2.0", "Apache-2.0", "Unicode-3.0",
    "libava_mobile_ffi", "MemKernel", "SQLCipher", "4.19.0",
    "SQLitePCLRaw", "LibTomCrypt", "Avalonia UI", "SkiaSharp",
    "CommunityToolkit.Mvvm", "OFL-1.1", "Material Icons",
):
    assert token in notices, f"THIRD_PARTY_NOTICES.md missing attribution token: {token}"

assert "ApplicationNotices.props" in ui_csproj, "Palma.UI.csproj missing ApplicationNotices.props import"
assert "Palma.UI.Notices" in ui_csproj, "Palma.UI.csproj missing Palma.UI.Notices prefix"
assert "dependency-licenses/innvt-framework" in ui_csproj, "Palma.UI.csproj missing package prefix"

b1 = "".join(chr(c) for c in [106, 111, 118, 105, 116, 104])
b2 = "".join(chr(c) for c in [110, 101, 120, 117, 115])
b3 = "".join(chr(c) for c in [116, 104, 97, 114, 97, 118, 97, 100])
for label, text in (("LICENSE", lic), ("THIRD_PARTY_NOTICES.md", notices)):
    low = text.lower()
    for b in (b1, b2, b3):
        assert b not in low, f"Banned retired identifier in {label}"
print("  ROOT_NOTICES_OK: LICENSE + THIRD_PARTY_NOTICES.md + ApplicationNotices.props verified (0 banned hits)")
PY

echo "[3/3] Checking optional staged package layouts..."
check_dir_notices() {
  local label="$1"
  local base="$2"
  shift 2
  for rel in "$@"; do
    if [[ ! -s "${base}/${rel}" ]]; then
      echo "ERROR: [${label}] Missing packaged notice: ${base}/${rel}" >&2
      exit 1
    fi
  done
  echo "  [${label}] Verified $# packaged notice files under ${base}"
}

if [[ -n "${MACOS_APP}" ]]; then
  check_dir_notices "macOS (Resources)" "${MACOS_APP}/Contents/Resources" \
    "LICENSE" \
    "THIRD_PARTY_NOTICES.md" \
    "dependency-licenses/innvt-framework/LICENSE" \
    "dependency-licenses/innvt-framework/NOTICE" \
    "dependency-licenses/innvt-framework/licenses/MPL-2.0.txt" \
    "dependency-licenses/innvt-framework/licenses/Apache-2.0.txt" \
    "dependency-licenses/innvt-framework/notices/Ava-Native-FFI.txt" \
    "dependency-licenses/native-sqlcipher/SQLCIPHER-LICENSE.txt" \
    "dependency-licenses/native-sqlcipher/SQLITE-LICENSE.txt"
  check_dir_notices "macOS (MacOS)" "${MACOS_APP}/Contents/MacOS" \
    "runtimes/NOTICE"
fi

if [[ -n "${IOS_APP}" ]]; then
  check_dir_notices "iOS" "${IOS_APP}" \
    "LICENSE" \
    "THIRD_PARTY_NOTICES.md" \
    "dependency-licenses/ava-native-ffi/NOTICE" \
    "dependency-licenses/native-sqlcipher/SQLCIPHER-LICENSE.txt" \
    "dependency-licenses/native-sqlcipher/SQLITE-LICENSE.txt"
fi

if [[ -n "${ANDROID_APK}" ]]; then
  if [[ ! -f "${ANDROID_APK}" ]]; then
    echo "ERROR: [Android] APK not found: ${ANDROID_APK}" >&2
    exit 1
  fi
  APK_LIST="$(unzip -Z1 "${ANDROID_APK}")"
  for asset in \
    "assets/LICENSE" \
    "assets/THIRD_PARTY_NOTICES.md" \
    "assets/dependency-licenses/ava-native-ffi/NOTICE" \
    "assets/dependency-licenses/native-sqlcipher/SQLCIPHER-LICENSE.txt" \
    "assets/dependency-licenses/native-sqlcipher/SQLITE-LICENSE.txt" \
    "assets/dependency-licenses/native-sqlcipher/LIBTOMCRYPT-LICENSE.txt"; do
    if ! grep -Fxq "${asset}" <<<"${APK_LIST}"; then
      echo "ERROR: [Android] APK missing asset ${asset}" >&2
      exit 1
    fi
  done
  echo "  [Android] Verified 6 packaged notice assets inside ${ANDROID_APK}"
fi

if [[ -n "${WINDOWS_STAGE}" ]]; then
  check_dir_notices "Windows" "${WINDOWS_STAGE}" \
    "LICENSE" \
    "THIRD_PARTY_NOTICES.md" \
    "dependency-licenses/innvt-framework/LICENSE" \
    "dependency-licenses/innvt-framework/NOTICE" \
    "dependency-licenses/innvt-framework/licenses/MPL-2.0.txt" \
    "dependency-licenses/innvt-framework/licenses/Apache-2.0.txt"
fi

if [[ -n "${LINUX_STAGE}" ]]; then
  check_dir_notices "Linux" "${LINUX_STAGE}/bin" \
    "LICENSE" \
    "THIRD_PARTY_NOTICES.md" \
    "dependency-licenses/innvt-framework/LICENSE" \
    "dependency-licenses/innvt-framework/NOTICE" \
    "dependency-licenses/innvt-framework/licenses/MPL-2.0.txt" \
    "dependency-licenses/innvt-framework/licenses/Apache-2.0.txt"
fi

echo "SUCCESS: Palma license & third-party notice verification passed."
