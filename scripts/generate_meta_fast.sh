#!/bin/bash
# =============================================
# Fast .meta file generator (no Unity needed)
# Generates missing .meta files for: folders, .cs, .asmdef, .json, .png, .dll
# =============================================

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORKSPACE="$(cd "${SCRIPT_DIR}/.." && pwd)"
SRC_FOLDER="${WORKSPACE}/Src"

log() {
  echo "[$(date '+%Y-%m-%d %H:%M:%S')] $*"
}

gen_guid() {
  uuidgen | tr '[:upper:]' '[:lower:]' | tr -d '-'
}

created=0
skipped=0

write_folder_meta() {
  local meta="$1"
  cat > "${meta}" <<EOF
fileFormatVersion: 2
guid: $(gen_guid)
folderAsset: yes
DefaultImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
EOF
}

write_framework_plugin_meta() {
  local meta="$1"
  local cpu="${2:-AnyCPU}"
  cat > "${meta}" <<EOF
fileFormatVersion: 2
guid: $(gen_guid)
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
  - first:
      Any:
    second:
      enabled: 0
      settings: {}
  - first:
      Editor: Editor
    second:
      enabled: 0
      settings:
        DefaultValueInitialized: true
  - first:
      Standalone: OSXUniversal
    second:
      enabled: 1
      settings:
        CPU: ${cpu}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
EOF
}

# Detect CPU từ path xcframework slice (macos-arm64 -> ARM64, macos-x86_64 -> x86_64)
detect_macos_cpu() {
  local path="$1"
  if [[ "${path}" == */macos-arm64/* ]]; then
    echo "ARM64"
  elif [[ "${path}" == */macos-x86_64/* ]]; then
    echo "x86_64"
  else
    echo "AnyCPU"
  fi
}

write_cs_meta() {
  local meta="$1"
  cat > "${meta}" <<EOF
fileFormatVersion: 2
guid: $(gen_guid)
MonoImporter:
  externalObjects: {}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {instanceID: 0}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
EOF
}

write_asmdef_meta() {
  local meta="$1"
  cat > "${meta}" <<EOF
fileFormatVersion: 2
guid: $(gen_guid)
AssemblyDefinitionImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
EOF
}

write_json_meta() {
  local meta="$1"
  cat > "${meta}" <<EOF
fileFormatVersion: 2
guid: $(gen_guid)
TextScriptImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
EOF
}

write_png_meta() {
  local meta="$1"
  cat > "${meta}" <<EOF
fileFormatVersion: 2
guid: $(gen_guid)
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 0
    wrapV: 0
    wrapW: 0
  nPOTScale: 1
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {x: 0.5, y: 0.5}
  spritePixelsToUnits: 100
  spriteBorder: {x: 0, y: 0, z: 0, w: 0}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 0
  spriteTessellationDetail: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  cookieLightType: 0
  platformSettings: []
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: 
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
EOF
}

write_default_meta() {
  local meta="$1"
  cat > "${meta}" <<EOF
fileFormatVersion: 2
guid: $(gen_guid)
DefaultImporter:
  externalObjects: {}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
EOF
}

log "Generating missing .meta files in: ${SRC_FOLDER}"

# --- Folders ---
while IFS= read -r -d '' dir; do
  meta="${dir}.meta"
  # Skip generating meta for anything INSIDE a .bundle (content managed by native team + code signed)
  # Skip generating meta for anything INSIDE QtFrameworks (internal Qt content Unity doesn't need)
  # Skip content INSIDE .bundle or .framework (native/Qt internals Unity doesn't manage)
  if [[ "${dir}" == *".bundle/"* ]] || [[ "${dir}" == *".framework/"* ]]; then
    continue
  fi
  if [ ! -f "${meta}" ]; then
    # .framework and .bundle directories need PluginImporter, not DefaultImporter
    if [[ "${dir}" == *.framework ]] || [[ "${dir}" == *.bundle ]]; then
      cpu="$(detect_macos_cpu "${dir}")"
      write_framework_plugin_meta "${meta}" "${cpu}"
      log "  [plugin] $(basename "${dir}").meta (CPU: ${cpu})"
    else
      write_folder_meta "${meta}"
      log "  [folder] $(basename "${dir}").meta"
    fi
    created=$((created + 1))
  else
    skipped=$((skipped + 1))
  fi
done < <(find "${SRC_FOLDER}" -type d -print0)

# --- Files ---
while IFS= read -r -d '' file; do
  meta="${file}.meta"
  # Skip generating meta for anything INSIDE a .bundle or QtFrameworks
  # Skip content INSIDE .bundle or .framework
  if [[ "${file}" == *".bundle/"* ]] || [[ "${file}" == *".framework/"* ]]; then
    continue
  fi
  if [ ! -f "${meta}" ]; then
    ext="${file##*.}"
    case "${ext}" in
      cs)   write_cs_meta     "${meta}" ;;
      asmdef) write_asmdef_meta "${meta}" ;;
      json) write_json_meta   "${meta}" ;;
      png)  write_png_meta    "${meta}" ;;
      dylib) write_default_meta "${meta}" ;;  # dylib: DefaultImporter only (PluginImporter set manually)
      *)    write_default_meta "${meta}" ;;
    esac
    log "  [${ext}] $(basename "${file}").meta"
    created=$((created + 1))
  else
    skipped=$((skipped + 1))
  fi
done < <(find "${SRC_FOLDER}" -type f -not -name '*.meta' -not -name '.DS_Store' -print0)

log ""
log "========================================="
log "Done! created=${created}, skipped=${skipped}"
log "========================================="
