#!/bin/bash

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORKSPACE="$(cd "${SCRIPT_DIR}/.." && pwd)"
SDK_SOURCE="${WORKSPACE}/Src"
TARGET_PACKAGE_DIR="/Users/ntt/Emotiv/Games/hearts-and-heal/src/Packages/com.emotiv.cortex"

log() {
  echo "[$(date '+%Y-%m-%d %H:%M:%S')] $*"
}

mkdir -p "${TARGET_PACKAGE_DIR}"

log "Syncing ${SDK_SOURCE}"
log "  -> ${TARGET_PACKAGE_DIR}"

rsync -a --delete --exclude '.DS_Store' "${SDK_SOURCE}/" "${TARGET_PACKAGE_DIR}/"

touch "/Users/ntt/Emotiv/Games/hearts-and-heal/src/Packages/manifest.json"

log "Done."
