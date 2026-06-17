#!/bin/bash
# =============================================
# Pack UPM package (.tgz) for macOS (UNITY_STANDALONE_OSX)
#
# Usage:
#   ./scripts/pack_mac.sh [output_dir]
#
# Optional env vars:
#   UNITY_PATH         -> path to Unity executable (used to generate .meta if needed)
#   SKIP_META_CHECK=1  -> skip .meta validation (use with care)
#
# Output: <output_dir>/com.emotiv.cortex-<version>.tgz
# =============================================

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORKSPACE="$(cd "${SCRIPT_DIR}/.." && pwd)"
SDK_SOURCE="${WORKSPACE}/Src"
TMP_PROJECT="${WORKSPACE}/TmpBuild"
TMP_PACKAGE="${TMP_PROJECT}/Packages/com.emotiv.cortex"
DEFAULT_OUTPUT_DIR="${WORKSPACE}/dist/mac"
OUTPUT_DIR="${1:-${DEFAULT_OUTPUT_DIR}}"
SKIP_META_CHECK="${SKIP_META_CHECK:-0}"
UNITY_PATH="${UNITY_PATH:-/Applications/Unity/Hub/Editor/6000.0.57f1/Unity.app/Contents/MacOS/Unity}"

log() {
    echo "[$(date '+%Y-%m-%d %H:%M:%S')] $*"
}

# =============================================
# Resolve package version from package.json
# =============================================
PACKAGE_JSON="${SDK_SOURCE}/package.json"
if [ ! -f "${PACKAGE_JSON}" ]; then
    echo "ERROR: package.json not found at ${PACKAGE_JSON}"
    exit 1
fi

if command -v node >/dev/null 2>&1; then
    PACKAGE_VERSION="$(node -pe "require('${PACKAGE_JSON}').version")"
    PACKAGE_NAME="$(node -pe "require('${PACKAGE_JSON}').name")"
else
    PACKAGE_VERSION="$(grep '"version"' "${PACKAGE_JSON}" | sed 's/.*"version": *"\([^"]*\)".*/\1/')"
    PACKAGE_NAME="$(grep '"name"' "${PACKAGE_JSON}" | sed 's/.*"name": *"\([^"]*\)".*/\1/')"
fi

TARBALL_NAME="${PACKAGE_NAME}-${PACKAGE_VERSION}.tgz"

log "Package : ${PACKAGE_NAME}"
log "Version : ${PACKAGE_VERSION}"
log "Output  : ${OUTPUT_DIR}/${TARBALL_NAME}"

# =============================================
# Step 1: Validate / generate .meta files
# =============================================
if [[ "${SKIP_META_CHECK}" == "1" ]]; then
    log "SKIP_META_CHECK=1 -> skipping meta validation"
    PACK_SOURCE="${SDK_SOURCE}"
else
    log "Validating .meta files..."
    if bash "${SCRIPT_DIR}/validate_meta.sh" >/dev/null 2>&1; then
        log ".meta files OK -> packing from Src directly"
        PACK_SOURCE="${SDK_SOURCE}"
    else
        log "Missing/orphan .meta files detected -> generating via Unity batchmode"
        if [ ! -f "${UNITY_PATH}" ]; then
            echo "ERROR: Unity executable not found at:"
            echo "  ${UNITY_PATH}"
            echo ""
            echo "Set UNITY_PATH env var to your Unity Editor, or run generate_meta.sh first."
            exit 1
        fi
        bash "${SCRIPT_DIR}/generate_meta.sh"
        PACK_SOURCE="${TMP_PACKAGE}"
        log "Using generated package from TmpBuild"
    fi
fi

# =============================================
# Step 2: Verify & Fix MacOS native library permissions
# =============================================
# Giữ nguyên cấu trúc thư mục tùy chỉnh của bạn
MACOS_FRAMEWORK="${PACK_SOURCE}/Runtime/Internal/Core/MacOS/EmotivCortexLib.framework"
MACOS_BINARY="${MACOS_FRAMEWORK}/EmotivCortexLib"

if [ ! -d "${MACOS_FRAMEWORK}" ]; then
    echo "WARNING: macOS framework folder not found at:"
    echo "  ${MACOS_FRAMEWORK}"
    echo "The package will be created but may fail to load on macOS if paths are wrong."
else
    if [ ! -f "${MACOS_BINARY}" ]; then
        echo "WARNING: macOS native binary file not found inside framework:"
        echo "  ${MACOS_BINARY}"
    else
        # Tự động phân quyền chạy (+x) cho file nhị phân của Mac để tránh lỗi bảo mật Gatekeeper
        chmod +x "${MACOS_BINARY}"
        log "Permissions verified and fixed (+x) for macOS binary."
    fi
fi

# =============================================
# Step 3: Create tarball
# =============================================
mkdir -p "${OUTPUT_DIR}"
STAGING_DIR="$(mktemp -d)"
trap 'rm -rf "${STAGING_DIR}"' EXIT

# UPM tarballs require content under a "package/" root directory
STAGING_PACKAGE="${STAGING_DIR}/package"
mkdir -p "${STAGING_PACKAGE}"

log "Copying sources to staging area..."
rsync -a --exclude '.DS_Store' --exclude '._*' "${PACK_SOURCE}/" "${STAGING_PACKAGE}/"

# Remove any residual macOS resource fork (AppleDouble) files
find "${STAGING_PACKAGE}" -name '._*' -delete

log "Creating tarball..."
TARBALL_PATH="${OUTPUT_DIR}/${TARBALL_NAME}"

# COPYFILE_DISABLE=1 prevents tar from embedding macOS extended attributes / resource forks
COPYFILE_DISABLE=1 tar -czf "${TARBALL_PATH}" -C "${STAGING_DIR}" package

log ""
log "========================================="
log "Package created successfully!"
log "  ${TARBALL_PATH}"
log "  Size: $(du -sh "${TARBALL_PATH}" | cut -f1)"
log "========================================="
