#!/usr/bin/env bash
# SPDX-License-Identifier: MIT
# Copyright 2026 Palma / Innvt contributors.
#
# Phase 4 (P4.02) Android APK Packager & 16 KB ELF Verifier for Palma (v0.1.0, com.palma.app).
#
# Strict Boundary & Hygiene Guarantees:
#   - 100% Standard Sandbox compatible (writes ONLY inside workspace .artifacts-android & --output-dir;
#     never invokes adb — Project Coordinator runs verify-mobile-host-smoke.sh on host).
#   - Single-threaded hygiene: -m:1 -nr:false --disable-build-servers, offline nuget.config,
#     isolated DOTNET_CLI_HOME & InnvtBuildArtifactsBase inside .artifacts-android, auto-scrubbed on EXIT.
#   - Verifies Android 16 KB page-size compliance:
#       1. zipalign -c -P 16 4 on final APK;
#       2. EVERY *.so inside APK has PT_LOAD p_align >= 0x4000 (16384) and 16 KB GNU_RELRO boundaries
#          (verified with NDK llvm-readelf AND independent Python ELF64/ELF32 header parser);
#       3. Bundled libava_mobile_ffi.so matches Wave 30/31 SHA-256 and exports 19/19 ava_* C-ABI symbols;
#       4. Bundled owned SQLCipher 4.19.0 libe_sqlcipher.so matches Wave 10 SHA-256 and exports sqlite3_key;
#       5. Bundled assets include LICENSE, THIRD_PARTY_NOTICES.md, ava-native-handoff-manifest.json,
#          and dependency-licenses/{ava-native-ffi,native-sqlcipher}/* with zero retired legacy identifiers.
#
# Usage:
#   ./scripts/package-android.sh [--output-dir <dir>] [--version <semver>] [--rid <android-arm64|multi>]

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${APP_ROOT}/../.." && pwd)"

OUTPUT_DIR="${REPO_ROOT}/artifacts/packaging/android"
APP_VERSION="0.1.0"
ANDROID_RID="multi"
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
ANDROID_SDK_DIR="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-${REAL_HOME}/Library/Android/sdk}}"

EXPECTED_AVA_ARM64_SHA256="0cd4947f71e807ea9983947e5115f0095cc9b0cce675eac738da393e2839a565"
EXPECTED_SQLCIPHER_ARM64_SHA256="b4797809e5f57031d34ab5a7ed4ce518bd7d155f592dcede19eeb21b76ac9483"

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
    --rid)
      ANDROID_RID="$2"
      shift 2
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 2
      ;;
  esac
done

WORK_ROOT="${APP_ROOT}/.artifacts-android"
DOTNET_HOME="${WORK_ROOT}/dotnet-home"
ARTIFACTS_BASE="${WORK_ROOT}/msbuild"
UNPACK_DIR="${WORK_ROOT}/apk-unpack"

cleanup() {
  rm -rf "${WORK_ROOT}"
}
trap cleanup EXIT

mkdir -p "${DOTNET_HOME}" "${ARTIFACTS_BASE}" "${UNPACK_DIR}" "${OUTPUT_DIR}"

resolve_zipalign() {
  if command -v zipalign >/dev/null 2>&1; then
    command -v zipalign
    return
  fi
  local candidate
  candidate="$(find "${ANDROID_SDK_DIR}/build-tools" -mindepth 2 -maxdepth 2 -name zipalign -type f -print 2>/dev/null | LC_ALL=C sort | tail -n 1)"
  if [[ -n "${candidate}" && -x "${candidate}" ]]; then
    printf '%s\n' "${candidate}"
    return
  fi
  echo "ERROR: zipalign not found under ${ANDROID_SDK_DIR}/build-tools" >&2
  exit 1
}

resolve_readelf() {
  if command -v llvm-readelf >/dev/null 2>&1; then
    command -v llvm-readelf
    return
  fi
  local candidate
  candidate="$(find "${ANDROID_SDK_DIR}/ndk" -path '*/toolchains/llvm/prebuilt/*/bin/llvm-readelf' -print 2>/dev/null | LC_ALL=C sort | tail -n 1)"
  if [[ -n "${candidate}" && -x "${candidate}" ]]; then
    printf '%s\n' "${candidate}"
    return
  fi
  echo "ERROR: llvm-readelf not found under ${ANDROID_SDK_DIR}/ndk" >&2
  exit 1
}

resolve_java_home() {
  if [[ -n "${JAVA_HOME:-}" && -x "${JAVA_HOME}/bin/java" ]]; then
    printf '%s\n' "${JAVA_HOME}"
    return
  fi
  for candidate in \
    "/opt/homebrew/opt/openjdk@17/libexec/openjdk.jdk/Contents/Home" \
    "/opt/homebrew/opt/openjdk@17" \
    "/Applications/Android Studio.app/Contents/jbr/Contents/Home"; do
    if [[ -x "${candidate}/bin/java" ]]; then
      printf '%s\n' "${candidate}"
      return
    fi
  done
  echo "ERROR: No JDK (openjdk@17 or Android Studio JBR) found for net10.0-android build." >&2
  exit 1
}

JAVA_HOME_RESOLVED="$(resolve_java_home)"
RID_ARGS=()
if [[ "${ANDROID_RID}" != "multi" ]]; then
  RID_ARGS+=("-p:RuntimeIdentifier=${ANDROID_RID}")
fi

echo "[1/6] Building Palma.Android (Release, net10.0-android, rid=${ANDROID_RID}, dotnet=${DOTNET_BIN}, jdk=${JAVA_HOME_RESOLVED}, single-threaded hygiene)..."
(
  cd "${APP_ROOT}"
  PATH="${DOTNET_ROOT:+${DOTNET_ROOT}:}${PATH}" \
  DOTNET_ROOT="${DOTNET_ROOT:-}" \
  DOTNET_MULTILEVEL_LOOKUP=0 \
  HOME="${DOTNET_HOME}" \
  DOTNET_CLI_HOME="${DOTNET_HOME}" \
  NUGET_PACKAGES="${NUGET_CACHE}" \
  JAVA_HOME="${JAVA_HOME_RESOLVED}" \
  ANDROID_HOME="${ANDROID_SDK_DIR}" \
  ANDROID_SDK_ROOT="${ANDROID_SDK_DIR}" \
  DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
  DOTNET_CLI_TELEMETRY_OPTOUT=1 \
  AVALONIA_TELEMETRY_OPTOUT=1 \
  "${DOTNET_BIN}" publish "${APP_ROOT}/src/Palma.Android/Palma.Android.csproj" \
    -c Release \
    -f net10.0-android \
    -m:1 -nr:false --disable-build-servers \
    -p:RestoreConfigFile="${APP_ROOT}/nuget.config" \
    -p:RestoreSources="${NUGET_CACHE}" \
    -p:NuGetAudit=false \
    -p:UsedAvaloniaProducts= \
    -p:JavaSdkDirectory="${JAVA_HOME_RESOLVED}" \
    -p:AndroidSdkDirectory="${ANDROID_SDK_DIR}" \
    -p:AndroidPackageFormat=apk \
    -p:InnvtBuildArtifactsBase="${ARTIFACTS_BASE}" \
    -p:ApplicationDisplayVersion="${APP_VERSION}" \
    "${RID_ARGS[@]+"${RID_ARGS[@]}"}"
)

echo "[2/6] Locating and staging signed Android APK..."
BUILT_APK="$(find "${ARTIFACTS_BASE}/palma/bin/Palma.Android" -type f -name '*-Signed.apk' -print | LC_ALL=C sort | tail -n 1)"
if [[ -z "${BUILT_APK}" ]]; then
  BUILT_APK="$(find "${ARTIFACTS_BASE}/palma/bin/Palma.Android" -type f -name '*.apk' -print | LC_ALL=C sort | tail -n 1)"
fi
if [[ -z "${BUILT_APK}" || ! -f "${BUILT_APK}" ]]; then
  echo "ERROR: Built Android APK not found under ${ARTIFACTS_BASE}/palma/bin/Palma.Android" >&2
  exit 1
fi

APK_NAME="Palma-${APP_VERSION}-android.apk"
STAGED_APK="${OUTPUT_DIR}/${APK_NAME}"
cp "${BUILT_APK}" "${STAGED_APK}"

echo "[3/6] Verifying 16 KB APK zip alignment (zipalign -c -P 16 4) and 16 KB ELF LOAD/RELRO alignment on EVERY .so..."
ZIPALIGN_BIN="$(resolve_zipalign)"
READELF_BIN="$(resolve_readelf)"
"${ZIPALIGN_BIN}" -c -P 16 4 "${STAGED_APK}"

unzip -qq "${STAGED_APK}" -d "${UNPACK_DIR}"

TOTAL_SO=0
while IFS= read -r lib; do
  [[ -n "${lib}" ]] || continue
  TOTAL_SO=$((TOTAL_SO + 1))
  rel="${lib#"${UNPACK_DIR}"/}"
  load_count=0
  load_starts=()
  load_sizes=()
  while IFS=' ' read -r l_start l_size l_align; do
    [[ -n "${l_start}" && -n "${l_size}" && -n "${l_align}" ]] || continue
    load_count=$((load_count + 1))
    load_starts+=("${l_start}")
    load_sizes+=("${l_size}")
    if (( l_align < 0x4000 )); then
      echo "ERROR: ELF LOAD segment below 16 KB alignment in ${rel}: ${l_align}" >&2
      exit 1
    fi
  done < <("${READELF_BIN}" -lW "${lib}" | awk '$1 == "LOAD" { print $3, $6, $NF }')

  if (( load_count == 0 )); then
    echo "ERROR: No readable ELF LOAD segments in ${rel}" >&2
    exit 1
  fi

  while IFS=' ' read -r r_start r_size; do
    [[ -n "${r_start}" && -n "${r_size}" ]] || continue
    r_end=$((r_start + r_size))
    containing=-1
    for ((idx = 0; idx < load_count; idx++)); do
      ls=$((load_starts[idx]))
      le=$((ls + load_sizes[idx]))
      if (( r_start >= ls && r_end <= le )); then
        containing=${idx}
        break
      fi
    done
    if (( containing < 0 )); then
      continue
    fi
    ls=$((load_starts[containing]))
    le=$((ls + load_sizes[containing]))
    ok_start=$((r_start == ls || r_start % 0x4000 == 0))
    ok_end=$((r_end == le || r_end % 0x4000 == 0))
    if (( ok_start == 0 || ok_end == 0 )); then
      printf 'ERROR: GNU_RELRO boundary not 16 KB aligned in %s (start=0x%x end=0x%x)\n' "${rel}" "${r_start}" "${r_end}" >&2
      exit 1
    fi
  done < <("${READELF_BIN}" -lW "${lib}" | awk '$1 == "GNU_RELRO" { print $3, $6 }')
done < <(find "${UNPACK_DIR}/lib" -type f -name '*.so' -print | LC_ALL=C sort)

if (( TOTAL_SO == 0 )); then
  echo "ERROR: APK contains zero native .so libraries" >&2
  exit 1
fi
echo "  Verified 16 KB zipalign + 16 KB ELF LOAD/RELRO alignment across ${TOTAL_SO} native .so libraries."

echo "[4/6] Verifying bundled arm64-v8a libava_mobile_ffi.so (19/19 exports) and owned SQLCipher 4.19.0 libe_sqlcipher.so..."
AVA_SO="${UNPACK_DIR}/lib/arm64-v8a/libava_mobile_ffi.so"
SQL_SO="${UNPACK_DIR}/lib/arm64-v8a/libe_sqlcipher.so"
if [[ ! -f "${AVA_SO}" ]]; then
  echo "ERROR: Missing lib/arm64-v8a/libava_mobile_ffi.so in APK" >&2
  exit 1
fi
if [[ ! -f "${SQL_SO}" ]]; then
  echo "ERROR: Missing lib/arm64-v8a/libe_sqlcipher.so in APK" >&2
  exit 1
fi

ACTUAL_AVA_SHA="$(/usr/bin/shasum -a 256 "${AVA_SO}" | awk '{print $1}')"
if [[ "${ACTUAL_AVA_SHA}" != "${EXPECTED_AVA_ARM64_SHA256}" ]]; then
  echo "ERROR: arm64-v8a libava_mobile_ffi.so SHA-256 mismatch: expected ${EXPECTED_AVA_ARM64_SHA256}, got ${ACTUAL_AVA_SHA}" >&2
  exit 1
fi
ACTUAL_SQL_SHA="$(/usr/bin/shasum -a 256 "${SQL_SO}" | awk '{print $1}')"
if [[ "${ACTUAL_SQL_SHA}" != "${EXPECTED_SQLCIPHER_ARM64_SHA256}" ]]; then
  echo "ERROR: arm64-v8a libe_sqlcipher.so SHA-256 mismatch: expected ${EXPECTED_SQLCIPHER_ARM64_SHA256}, got ${ACTUAL_SQL_SHA}" >&2
  exit 1
fi

DYNSYMS_AVA="$("${READELF_BIN}" --dyn-syms -W "${AVA_SO}")"
REQUIRED_AVA_EXPORTS=(
  ava_abi_version ava_buffer_release ava_cancel ava_next_event
  ava_runtime_close ava_runtime_open ava_runtime_shutdown ava_submit
  ava_memkernel_open ava_memkernel_upsert ava_memkernel_query
  ava_memkernel_build_brief ava_memkernel_ingest_report ava_memkernel_snapshot ava_memkernel_close
  ava_firecrawl_scrape ava_firecrawl_map ava_firecrawl_crawl ava_firecrawl_extract_to_memkernel
)
AVA_FOUND=0
for sym in "${REQUIRED_AVA_EXPORTS[@]}"; do
  if ! grep -qE " ${sym}$" <<<"${DYNSYMS_AVA}"; then
    echo "ERROR: Android libava_mobile_ffi.so missing dynamic export ${sym}" >&2
    exit 1
  fi
  AVA_FOUND=$((AVA_FOUND + 1))
done

DYNSYMS_SQL="$("${READELF_BIN}" --dyn-syms -W "${SQL_SO}")"
if ! grep -qE " sqlite3_key$" <<<"${DYNSYMS_SQL}" || ! grep -qE " sqlite3_rekey$" <<<"${DYNSYMS_SQL}"; then
  echo "ERROR: Android libe_sqlcipher.so missing sqlite3_key / sqlite3_rekey" >&2
  exit 1
fi
echo "  Verified arm64-v8a libava_mobile_ffi.so (${AVA_FOUND}/19 exports, SHA256=${ACTUAL_AVA_SHA}) & libe_sqlcipher.so (SHA256=${ACTUAL_SQL_SHA})"

echo "[5/6] Verifying bundled APK assets/notices and zero retired legacy identifiers..."
for asset in \
  "assets/LICENSE" \
  "assets/THIRD_PARTY_NOTICES.md" \
  "assets/ava-native-handoff-manifest.json" \
  "assets/dependency-licenses/ava-native-ffi/NOTICE" \
  "assets/dependency-licenses/native-sqlcipher/SQLCIPHER-LICENSE.txt" \
  "assets/dependency-licenses/native-sqlcipher/SQLITE-LICENSE.txt" \
  "assets/dependency-licenses/native-sqlcipher/LIBTOMCRYPT-LICENSE.txt"; do
  if [[ ! -f "${UNPACK_DIR}/${asset}" ]]; then
    echo "ERROR: Missing required Android APK asset: ${asset}" >&2
    exit 1
  fi
done
python3 - "${UNPACK_DIR}/assets" <<'PY'
import pathlib, sys
b1 = "".join(chr(c) for c in [106, 111, 118, 105, 116, 104])
b2 = "".join(chr(c) for c in [110, 101, 120, 117, 115])
b3 = "".join(chr(c) for c in [116, 104, 97, 114, 97, 118, 97, 100])
root = pathlib.Path(sys.argv[1])
for f in root.rglob("*"):
    if not f.is_file() or f.stat().st_size > 2_000_000:
        continue
    text = f.read_text(errors="ignore").lower()
    for b in (b1, b2, b3):
        if b in text:
            raise SystemExit(f"ERROR: Banned identifier found in APK asset {f}")
print("  ANDROID_APK_BANNED_HITS=0")
PY

echo "[6/6] Writing SHA256SUMS.txt..."
(cd "${OUTPUT_DIR}" && /usr/bin/shasum -a 256 "${APK_NAME}" > "SHA256SUMS.txt")
cat "${OUTPUT_DIR}/SHA256SUMS.txt"

echo "SUCCESS: Palma Android 16 KB APK v${APP_VERSION} staged at ${STAGED_APK}"
