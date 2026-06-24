#!/bin/bash
# =============================================
# Pack UPM package (.tgz) for macOS (UNITY_STANDALONE_OSX)
# =============================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE}")" && pwd)"
WORKSPACE="$(cd "${SCRIPT_DIR}/.." && pwd)"
SDK_SOURCE="${WORKSPACE}/Src"
DEFAULT_OUTPUT_DIR="${WORKSPACE}/dist/mac"
OUTPUT_DIR="${1:-${DEFAULT_OUTPUT_DIR}}"

log() {
    echo "[$(date '+%Y-%m-%d %H:%M:%S')] $*"
}

PACKAGE_JSON="${SDK_SOURCE}/package.json"
if [ ! -f "${PACKAGE_JSON}" ]; then
    echo "ERROR: package.json not found at ${PACKAGE_JSON}"
    exit 1
fi

PACKAGE_VERSION="$(node -pe "require('${PACKAGE_JSON}').version" 2>/dev/null || grep '"version"' "${PACKAGE_JSON}" | sed 's/.*"version": *"\([^"]*\)".*/\1/')"
PACKAGE_NAME="$(node -pe "require('${PACKAGE_JSON}').name" 2>/dev/null || grep '"name"' "${PACKAGE_JSON}" | sed 's/.*"name": *"\([^"]*\)".*/\1/')"
TARBALL_NAME="${PACKAGE_NAME}-${PACKAGE_VERSION}.tgz"

log "Package  : ${PACKAGE_NAME}"
log "Version  : ${PACKAGE_VERSION}"
log "Output   : ${OUTPUT_DIR}/${TARBALL_NAME}"

PACK_SOURCE="${SDK_SOURCE}"
MAOS_FRAMEWORK_DIR="${PACK_SOURCE}/Runtime/Internal/Core/MacOS/EmotivCortexLib.framework"

if [ ! -d "${MAOS_FRAMEWORK_DIR}" ]; then
    echo "ERROR: Framework source directory missing at: ${MAOS_FRAMEWORK_DIR}"
    exit 1
fi

log "Gaining executable permissions across framework internals..."
# Cấp quyền thực thi an toàn cho toàn bộ file nhị phân bên trong framework
find "${MAOS_FRAMEWORK_DIR}" -type f | while read -r file_path; do
    if file "${file_path}" | grep -qE "Mach-O|executable"; then
        chmod +x "${file_path}"
    fi
done

mkdir -p "${OUTPUT_DIR}"
STAGING_DIR="$(mktemp -d)"
trap 'rm -rf "${STAGING_DIR}"' EXIT

STAGING_PACKAGE="${STAGING_DIR}/package"
mkdir -p "${STAGING_PACKAGE}"

log "Copying sources to staging area..."
rsync -a --exclude '.DS_Store' --exclude '._*' "${PACK_SOURCE}/" "${STAGING_PACKAGE}/"
find "${STAGING_PACKAGE}" -name '._*' -delete

log "Creating tarball..."
TARBALL_PATH="${OUTPUT_DIR}/${TARBALL_NAME}"
COPYFILE_DISABLE=1 tar -czf "${TARBALL_PATH}" -C "${STAGING_DIR}" package

log "Package created successfully: ${TARBALL_PATH}"
