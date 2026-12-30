#!/usr/bin/env bash
# SPDX-License-Identifier: MIT
# Copyright 2026 Palma / Innvt contributors.
#
# Phase 4 (P4.02) Non-Destructive Mobile Host Smoke Script — FOR COORDINATOR HOST EXECUTION ONLY.
#
# IMPORTANT ZERO-PROMPT BOUNDARY:
#   - Palma Engineer NEVER executes this script with BypassSandbox: true.
#   - Project Coordinator (74bc05e8-4d0f-476a-818a-b42f076a1b29) runs this staged script on the
#     host when verifying booted iOS Simulators and/or connected Android emulators.
#   - STRICTLY NON-DESTRUCTIVE: uses ONLY `xcrun simctl install` / `launch` / `io screenshot`
#     and `adb install -r` / `am start` / `screencap` (NEVER uninstall, clear, erase, or delete).
#
# Usage (Coordinator host):
#   ./scripts/verify-mobile-host-smoke.sh [--ios-app <Palma.iOS.app>] [--android-apk <Palma.apk>]

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${APP_ROOT}/../.." && pwd)"

IOS_APP="${REPO_ROOT}/artifacts/packaging/ios/Palma.iOS.app"
ANDROID_APK="${REPO_ROOT}/artifacts/packaging/android/Palma-0.1.0-android.apk"
BUNDLE_ID="com.palma.app"
ANDROID_ACTIVITY="com.palma.app/crc64*/MainActivity"
ADB_BIN="${ADB_BIN:-$(command -v adb || echo "${ANDROID_HOME:-${ANDROID_SDK_ROOT:-${HOME}/Library/Android/sdk}}/platform-tools/adb")}"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --ios-app)
      IOS_APP="$2"
      shift 2
      ;;
    --android-apk)
      ANDROID_APK="$2"
      shift 2
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 2
      ;;
  esac
done

IOS_STATUS="SKIPPED"
ANDROID_STATUS="SKIPPED"

if [[ -d "${IOS_APP}" ]]; then
  BOOTED_UDID="$(xcrun simctl list devices booted -j 2>/dev/null | python3 -c 'import json,sys; d=json.load(sys.stdin).get("devices",{}); print(next((dev["udid"] for devs in d.values() for dev in devs if dev.get("state")=="Booted"), ""))' || true)"
  if [[ -n "${BOOTED_UDID}" ]]; then
    echo "[iOS Smoke] Installing ${IOS_APP} onto booted Simulator ${BOOTED_UDID} (non-destructive)..."
    xcrun simctl install "${BOOTED_UDID}" "${IOS_APP}"
    echo "[iOS Smoke] Launching ${BUNDLE_ID}..."
    LAUNCH_OUT="$(xcrun simctl launch "${BOOTED_UDID}" "${BUNDLE_ID}")"
    echo "  ${LAUNCH_OUT}"
    sleep 3
    IOS_SHOT="${REPO_ROOT}/artifacts/packaging/ios/palma-ios-sim-smoke.png"
    xcrun simctl io "${BOOTED_UDID}" screenshot "${IOS_SHOT}"
    echo "[iOS Smoke] Saved screenshot: ${IOS_SHOT}"
    IOS_STATUS="PASS (${BOOTED_UDID})"
  else
    echo "[iOS Smoke] No booted iOS Simulator detected; skipping simulator launch."
    IOS_STATUS="NO_BOOTED_SIMULATOR"
  fi
fi

if [[ -f "${ANDROID_APK}" && -x "${ADB_BIN}" ]]; then
  DEVICE_SERIAL="$("${ADB_BIN}" devices 2>/dev/null | awk 'NR>1 && $2 == "device" { print $1; exit }' || true)"
  if [[ -n "${DEVICE_SERIAL}" ]]; then
    echo "[Android Smoke] Installing ${ANDROID_APK} onto ${DEVICE_SERIAL} (non-destructive adb install -r)..."
    "${ADB_BIN}" -s "${DEVICE_SERIAL}" install -r "${ANDROID_APK}"
    echo "[Android Smoke] Launching ${BUNDLE_ID} via monkey launcher..."
    "${ADB_BIN}" -s "${DEVICE_SERIAL}" shell monkey -p "${BUNDLE_ID}" -c android.intent.category.LAUNCHER 1
    sleep 4
    PID="$("${ADB_BIN}" -s "${DEVICE_SERIAL}" shell pidof "${BUNDLE_ID}" | tr -d '\r\n' || true)"
    if [[ -z "${PID}" ]]; then
      echo "ERROR: ${BUNDLE_ID} process is not running after launch on ${DEVICE_SERIAL}" >&2
      "${ADB_BIN}" -s "${DEVICE_SERIAL}" logcat -d -t 80 AndroidRuntime:E '*:S' >&2 || true
      exit 1
    fi
    ANDROID_SHOT="${REPO_ROOT}/artifacts/packaging/android/palma-android-emu-smoke.png"
    "${ADB_BIN}" -s "${DEVICE_SERIAL}" exec-out screencap -p > "${ANDROID_SHOT}"
    echo "[Android Smoke] Running PID=${PID}, saved screenshot: ${ANDROID_SHOT}"
    ANDROID_STATUS="PASS (${DEVICE_SERIAL}, pid=${PID})"
  else
    echo "[Android Smoke] No connected Android emulator/device detected; skipping emulator launch."
    ANDROID_STATUS="NO_CONNECTED_DEVICE"
  fi
fi

echo "MOBILE_HOST_SMOKE_SUMMARY: ios=${IOS_STATUS} android=${ANDROID_STATUS}"
