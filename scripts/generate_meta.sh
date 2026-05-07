#!/bin/bash

set -e

# =========================================================
# CONFIG
# =========================================================

UNITY_PATH="/c/Program Files/Unity/Hub/Editor/6000.0.49f1/Editor/Unity.exe" # replace with your Unity Editor path

# =========================================================
# VALIDATE UNITY_PATH
# =========================================================

if [ ! -f "$UNITY_PATH" ]; then
    echo "ERROR: Unity executable not found at:"
    echo "  $UNITY_PATH"
    echo ""
    echo "Please replace UNITY_PATH in this script with your actual Unity Editor path."
    echo "Example: /c/Program Files/Unity/Hub/Editor/YOUR_VERSION/Editor/Unity.exe"
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORKSPACE="$(cd "${SCRIPT_DIR}/.." && pwd)"
TMP_PROJECT="${WORKSPACE}/TmpBuild"

SDK_SOURCE="${WORKSPACE}/Src"

# =========================================================
# CLEAN TMP PROJECT
# =========================================================

echo "========================================="
echo "Cleaning temporary Unity project..."
echo "========================================="

rm -rf "${TMP_PROJECT}"

mkdir -p "${TMP_PROJECT}/Assets/Emotiv/Cortex"
mkdir -p "${TMP_PROJECT}/Packages"
mkdir -p "${TMP_PROJECT}/Packages/com.emotiv.cortex"
mkdir -p "${TMP_PROJECT}/ProjectSettings"

# =========================================================
# COPY SDK SOURCE
# =========================================================

echo "========================================="
echo "Copying SDK source..."
echo "========================================="

cp -aRv \
  "${SDK_SOURCE}/." \
  "${TMP_PROJECT}/Packages/com.emotiv.cortex/"

# =========================================================
# OPEN UNITY IN BATCHMODE
# Unity will auto generate .meta files
# =========================================================

echo "========================================="
echo "Generating .meta files..."
echo "========================================="

LOG_FILE="${TMP_PROJECT}/Unity.log"

"${UNITY_PATH}" \
  -batchmode \
  -quit \
  -createProject "${TMP_PROJECT}" \
  -logFile "${LOG_FILE}"

echo ""
echo "========================================="
echo "Unity output:"
echo "========================================="
cat "${LOG_FILE}"

echo ""
echo "========================================="
echo "Generate completed!"
echo "========================================="
