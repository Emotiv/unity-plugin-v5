#!/bin/bash
# =============================================
# Unity UPM Meta Files Checker - Src Folder Only
# =============================================

set -u

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PACKAGE_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
SRC_FOLDER="${PACKAGE_ROOT}/Src"

echo "Unity Meta Check - Folder: Src (recursive)"
echo "==========================================="

if [ ! -d "$SRC_FOLDER" ]; then
    echo "Src folder not found at: $SRC_FOLDER"
    exit 1
fi

missing_count=0
orphan_count=0

# 1. Check for Missing .meta files (for all files/folders under Src)
echo "=== Missing .meta files ==="
while IFS= read -r -d '' asset; do
    meta_file="$asset.meta"
    if [ ! -e "$meta_file" ]; then
        echo "Missing -> $meta_file"
        missing_count=$((missing_count + 1))
    fi
done < <(
    find "$SRC_FOLDER" \
        -mindepth 1 \
        \( -type f -o -type d \) \
        ! -name "*.meta" \
        ! -name ".DS_Store" \
        ! -path "*/.*" \
        ! -path "*/EmotivCortexLib.xcframework/*" \
        ! -path "*/uniwebview/*" \
		! -path "*/Images~" \
		! -path "*/Images~/*" \
        ! -path "*/*.bundle/*" \
        ! -path "*/*.framework/*" \
        ! -path "*/QtFrameworks/*" \
        -print0
)

if [ "$missing_count" -eq 0 ]; then
    echo "No missing .meta files found for files/folders."
fi

# 2. Check for Orphan .meta files (extra .meta without original file)
echo
echo "=== Orphan .meta files (extra) ==="
while IFS= read -r -d '' meta; do
    original="${meta%.meta}"
    if [ ! -e "$original" ]; then
        echo "Orphan -> $meta"
        orphan_count=$((orphan_count + 1))
    fi
done < <(
    find "$SRC_FOLDER" \
        -name "*.meta" \
        ! -path "*/EmotivCortexLib.xcframework/*" \
        ! -path "*/uniwebview/*" \
		! -path "*/Images~" \
		! -path "*/Images~/*" \
        -print0
)

if [ "$orphan_count" -eq 0 ]; then
    echo "No orphan .meta files found."
fi

echo
echo "Summary: missing=$missing_count, orphan=$orphan_count"

if [ "$missing_count" -gt 0 ] || [ "$orphan_count" -gt 0 ]; then
    exit 2
fi

echo "Meta check completed for Src folder."
