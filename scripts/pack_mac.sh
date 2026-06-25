#!/bin/bash
# =============================================
# Pack UPM package (.tgz) for macOS (UNITY_STANDALONE_OSX)
# =============================================
# This script creates a redistributable UPM (Unity Package Manager) package for all macOS architectures.
# The package is compatible with Intel Macs, Apple Silicon (M1/M2/M3/M4), and any future macOS variants.
# It ensures all Mach-O binaries within the framework have executable permissions for proper loading.
set -euo pipefail

# Resolve workspace paths dynamically.
# This ensures the script works from any location and supports various project structures.
WORKSPACE="$(cd "$(dirname "${BASH_SOURCE}")"/.. && pwd)"
SDK_SOURCE="${WORKSPACE}/Src"
# Allow custom output directory via first argument, default to dist/mac.
OUTPUT_DIR="${1:-${WORKSPACE}/dist/mac}"

# Log helper function (named log_message to avoid conflict with macOS log command)
log_message() {
    echo "[$(date '+%Y-%m-%d %H:%M:%S')] $*"
}

# Extract package metadata from package.json for proper versioning and naming.
# This ensures the UPM package has the correct version number from the source configuration.
PACKAGE_JSON="${SDK_SOURCE}/package.json"
if [ ! -f "${PACKAGE_JSON}" ]; then
    echo "ERROR: package.json not found at ${PACKAGE_JSON}"
    exit 1
fi

# Try using Node.js for JSON parsing first, fallback to grep/sed if Node.js is unavailable.
PACKAGE_VERSION="$(node -pe "require('${PACKAGE_JSON}').version" 2>/dev/null || grep '"version"' "${PACKAGE_JSON}" | sed 's/.*"version": *"\([^"]*\)".*/\1/')"
PACKAGE_NAME="$(node -pe "require('${PACKAGE_JSON}').name" 2>/dev/null || grep '"name"' "${PACKAGE_JSON}" | sed 's/.*"name": *"\([^"]*\)".*/\1/')"

# Generate the final tarball filename following UPM naming conventions.
TARBALL_NAME="${PACKAGE_NAME}-${PACKAGE_VERSION}.tgz"

# Display packaging information for verification before processing.
log_message "Package  : ${PACKAGE_NAME}"
log_message "Version  : ${PACKAGE_VERSION}"
log_message "Output   : ${OUTPUT_DIR}/${TARBALL_NAME}"

# Define the framework source directory within the SDK.
# The framework path is architecture-agnostic and works on all macOS variants (Intel, M1, M2, M3, M4, etc.).
MAOS_FRAMEWORK_DIR="${SDK_SOURCE}/Runtime/Internal/Core/MacOS/EmotivCortexLib.framework"

# Validate that the framework directory exists before proceeding.
# This prevents silent failures and ensures proper error reporting.
if [ ! -d "${MAOS_FRAMEWORK_DIR}" ]; then
    echo "ERROR: Framework source directory missing at: ${MAOS_FRAMEWORK_DIR}"
    exit 1
fi

# Step 1: Grant executable permissions to all Mach-O binaries within the framework.
# This is required because macOS needs the execute bit set to load dynamic libraries and plugins.
# The 'file' command identifies Mach-O and executable files to avoid setting permissions on data files.
# This step ensures the packaged framework can be executed on any macOS system without runtime permission errors.
log_message "Step 1: Granting executable permissions to Mach-O binaries in framework..."
find "${MAOS_FRAMEWORK_DIR}" -type f | while read -r file_path; do
    if file "${file_path}" | grep -qE "Mach-O|executable"; then
        chmod +x "${file_path}"
    fi
done

# Step 2: Set up staging environment and cleanup trap.
# The staging directory is a temporary workspace used to organize files before packaging.
# The trap ensures the staging directory is cleaned up automatically when the script exits,
# preventing disk space waste from temporary files.
mkdir -p "${OUTPUT_DIR}"
STAGING_DIR="$(mktemp -d)"
trap 'rm -rf "${STAGING_DIR}"' EXIT

# Step 3: Prepare the package directory structure within staging.
# Create a 'package' directory to match UPM package structure standards.
STAGING_PACKAGE="${STAGING_DIR}/package"
mkdir -p "${STAGING_PACKAGE}"

# Step 4: Copy source files to staging directory with macOS-specific exclusions.
# rsync is used for reliable directory copying with fine-grained control over exclusions.
# Exclude '.DS_Store' (macOS system files) and '._*' (resource forks/extended attributes)
# to keep the package clean and portable across different systems and file systems.
# Additional cleanup with find removes any remaining resource fork files.
log_message "Step 2: Copying sources to staging area (excluding macOS metadata)..."
rsync -a --exclude '.DS_Store' --exclude '._*' "${SDK_SOURCE}/" "${STAGING_PACKAGE}/"
find "${STAGING_PACKAGE}" -name '._*' -delete

# Step 5: Create the compressed tarball package.
# COPYFILE_DISABLE=1 prevents tar from including extended attributes and resource forks,
# ensuring the package remains clean and compatible across all macOS systems.
# The tarball is gzip-compressed (-z) for efficient distribution and storage.
# Using '-C' changes directory before creating the archive, ensuring the 'package' folder
# becomes the root of the tarball (standard UPM package structure).
log_message "Step 3: Creating compressed tarball package..."
TARBALL_PATH="${OUTPUT_DIR}/${TARBALL_NAME}"
COPYFILE_DISABLE=1 tar -czf "${TARBALL_PATH}" -C "${STAGING_DIR}" package


# Final output confirmation.
log_message "SUCCESS: UPM package created successfully at: ${TARBALL_PATH}"
log_message "Package is compatible with all macOS versions and architectures (Intel, M1, M2, M3, M4, etc.)"
