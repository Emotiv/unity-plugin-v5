#!/bin/bash

# Usage:
#   1. Run `npm pack` from the Src directory.
#   2. Run this script with the generated tarball path:
#      `bash scripts/restore_symlinks.sh Src/com.emotiv.cortex-x.x.x.tgz [source-folder]`
#   The script restores macOS framework symlinks and rebuilds the tarball.

set -e

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PACKAGE_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
SRC_FOLDER="${PACKAGE_ROOT}/Src"
TARBALL_PATH="${1:-${SRC_FOLDER}/${npm_package_name}-${npm_package_version}.tgz}"
SRC_FOLDER="${2:-${SRC_FOLDER}}"

if [ ! -f "${TARBALL_PATH}" ]; then
    echo "Tarball not found: ${TARBALL_PATH}" >&2
    exit 1
fi

if [ ! -d "${SRC_FOLDER}" ]; then
    echo "Source folder not found: ${SRC_FOLDER}" >&2
    exit 1
fi

echo "=== Restoring macOS framework symlinks ===" >&2
export COPYFILE_DISABLE=1
EXTRACT_DIR="$(mktemp -d)"
trap 'rm -rf "${EXTRACT_DIR}"' EXIT

tar -xzf "${TARBALL_PATH}" -C "${EXTRACT_DIR}"
find "${EXTRACT_DIR}/package" -name '._*' -delete

while IFS= read -r -d '' link; do
    rel_path="${link#${SRC_FOLDER}/}"
    target="$(readlink "${link}")"
    extracted_path="${EXTRACT_DIR}/package/${rel_path}"

    mkdir -p "$(dirname "${extracted_path}")"
    rm -rf "${extracted_path}"
    ln -s "${target}" "${extracted_path}"
done < <(find "${SRC_FOLDER}" -type l -print0)

rm -f "${TARBALL_PATH}"
tar -czf "${TARBALL_PATH}" -C "${EXTRACT_DIR}" package