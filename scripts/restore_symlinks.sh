#!/bin/bash

# Usage:
#   1. Run `npm pack` from the Src directory.
#   2. Run this script with the generated tarball path:
#      `bash scripts/restore_symlinks.sh Src/com.emotiv.cortex-x.x.x.tgz`
#   The script restores macOS framework symlinks and rebuilds the tarball.

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PACKAGE_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
SRC_FOLDER="${PACKAGE_ROOT}/Src"
TARBALL_PATH="${1:-${SRC_FOLDER}/${npm_package_name}-${npm_package_version}.tgz}"

if [ ! -f "${TARBALL_PATH}" ]; then
    echo "Tarball not found: ${TARBALL_PATH}" >&2
    exit 1
fi

echo "=== Restoring macOS framework symlinks ===" >&2
export COPYFILE_DISABLE=1
EXTRACT_DIR="$(mktemp -d)"
trap 'rm -rf "${EXTRACT_DIR}"' EXIT

tar -xzf "${TARBALL_PATH}" -C "${EXTRACT_DIR}"
find "${EXTRACT_DIR}/package" -name '._*' -delete

SYMLINK_PAIRS=(
    "${EXTRACT_DIR}/package/Runtime/Internal/Core/MacOS/EmotivCortexLib.framework/Versions/Current|A"
)

for pair in "${SYMLINK_PAIRS[@]}"; do
    IFS='|' read -r link_path target_path <<< "${pair}"
    target_dir="$(dirname "${link_path}")/${target_path}"

    if [ ! -d "${target_dir}" ]; then
        echo "Symlink target directory not found: ${target_dir}" >&2
        exit 1
    fi

    rm -rf "${link_path}"
    ln -s "${target_path}" "${link_path}"
done

rm -f "${TARBALL_PATH}"
tar -czf "${TARBALL_PATH}" -C "${EXTRACT_DIR}" package