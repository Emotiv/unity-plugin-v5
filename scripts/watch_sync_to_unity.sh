#!/bin/bash

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORKSPACE="$(cd "${SCRIPT_DIR}/.." && pwd)"
SDK_SOURCE="${WORKSPACE}/Src"
TMP_PACKAGE="${WORKSPACE}/TmpBuild/Packages/com.emotiv.cortex"

# Usage:
#   ./watch_sync_to_unity.sh /path/to/HeartAndHealProject [poll_interval_seconds]
#
# Optional env vars:
#   AUTO_GENERATE_META=1  -> auto-run generate_meta.sh when .meta validation fails
#   FORCE_META_EVERY_SYNC=1 -> always run generate_meta.sh before each sync (slow)
#   USE_POLLING=1 -> force polling mode even if fswatch is available

DEFAULT_TARGET_UNITY_PROJECT="/Users/ntt/Emotiv/Games/hearts-and-heal/src"
TARGET_UNITY_PROJECT="${1:-${DEFAULT_TARGET_UNITY_PROJECT}}"
POLL_INTERVAL="${2:-2}"
AUTO_GENERATE_META="${AUTO_GENERATE_META:-0}"
FORCE_META_EVERY_SYNC="${FORCE_META_EVERY_SYNC:-0}"
USE_POLLING="${USE_POLLING:-0}"

if [[ -z "${TARGET_UNITY_PROJECT}" ]]; then
  echo "Usage: $0 /path/to/HeartAndHealProject [poll_interval_seconds]"
  exit 1
fi

if [[ ! -d "${TARGET_UNITY_PROJECT}" ]]; then
  echo "ERROR: Unity project not found: ${TARGET_UNITY_PROJECT}"
  exit 1
fi

TARGET_PACKAGE_DIR="${TARGET_UNITY_PROJECT}/Packages/com.emotiv.cortex"
mkdir -p "${TARGET_PACKAGE_DIR}"

log() {
  echo "[$(date '+%Y-%m-%d %H:%M:%S')] $*"
}

copy_from_src() {
  rsync -a --delete --exclude '.DS_Store' "${SDK_SOURCE}/" "${TARGET_PACKAGE_DIR}/"
}

copy_from_tmp_package() {
  if [[ ! -d "${TMP_PACKAGE}" ]]; then
    log "Tmp package not found at ${TMP_PACKAGE}"
    log "Running generate_meta.sh to build tmp package..."
    bash "${SCRIPT_DIR}/generate_meta.sh"
  fi

  rsync -a --delete --exclude '.DS_Store' "${TMP_PACKAGE}/" "${TARGET_PACKAGE_DIR}/"
}

refresh_unity_package_db() {
  if [[ -f "${TARGET_UNITY_PROJECT}/Packages/manifest.json" ]]; then
    touch "${TARGET_UNITY_PROJECT}/Packages/manifest.json"
  fi
}

sync_once() {
  log "Sync started"

  if [[ "${FORCE_META_EVERY_SYNC}" == "1" ]]; then
    log "FORCE_META_EVERY_SYNC=1 -> run generate_meta.sh"
    bash "${SCRIPT_DIR}/generate_meta.sh"
    copy_from_tmp_package
    refresh_unity_package_db
    log "Sync completed (from TmpBuild package)"
    return
  fi

  if bash "${SCRIPT_DIR}/validate_meta.sh" >/dev/null 2>&1; then
    copy_from_src
    refresh_unity_package_db
    log "Sync completed (from Src)"
    return
  fi

  if [[ "${AUTO_GENERATE_META}" == "1" ]]; then
    log "Missing/orphan .meta detected -> run generate_meta.sh"
    bash "${SCRIPT_DIR}/generate_meta.sh"
    copy_from_tmp_package
    refresh_unity_package_db
    log "Sync completed (from TmpBuild package after meta generation)"
    return
  fi

  log "Meta validation failed."
  log "Run: bash ${SCRIPT_DIR}/validate_meta.sh"
  log "Or enable AUTO_GENERATE_META=1 to auto-generate before syncing."
  return 1
}

compute_fingerprint() {
  find "${SDK_SOURCE}" -type f -not -name '.DS_Store' -print0 \
    | xargs -0 stat -f '%m %N' 2>/dev/null \
    | shasum \
    | awk '{print $1}'
}

watch_with_fswatch() {
  log "Watching ${SDK_SOURCE} with fswatch"
  fswatch -or "${SDK_SOURCE}" | while read -r _; do
    if ! sync_once; then
      log "Sync failed. Waiting for next change..."
    fi
  done
}

watch_with_polling() {
  log "Watching ${SDK_SOURCE} with polling every ${POLL_INTERVAL}s"
  local last_fp
  last_fp="$(compute_fingerprint)"

  while true; do
    sleep "${POLL_INTERVAL}"
    local current_fp
    current_fp="$(compute_fingerprint)"

    if [[ "${current_fp}" != "${last_fp}" ]]; then
      last_fp="${current_fp}"
      if ! sync_once; then
        log "Sync failed. Watching for next change..."
      fi
    fi
  done
}

log "Target Unity project: ${TARGET_UNITY_PROJECT}"
log "Target package path: ${TARGET_PACKAGE_DIR}"
log "Initial sync..."
sync_once

if [[ "${USE_POLLING}" == "1" ]]; then
  watch_with_polling
elif command -v fswatch >/dev/null 2>&1; then
  watch_with_fswatch
else
  log "fswatch not found -> fallback to polling mode"
  watch_with_polling
fi
