#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "${SCRIPT_DIR}/../../.." && pwd)"
BIN_DIR="${ROOT_DIR}/addons/FmodGD/Bin/Android"
FMOD_JAR="${BIN_DIR}/api/core/lib/fmod.jar"
if [ ! -f "${FMOD_JAR}" ]; then
    FMOD_JAR="${BIN_DIR}/core/lib/fmod.jar"
fi
OUT_AAR="${BIN_DIR}/fmodgd-android.aar"

BUILD_TMP="$(mktemp -d)"
trap 'rm -rf "${BUILD_TMP}"' EXIT

echo "=== Building FmodGD Android Plugin (v2) ==="

# 1. Locate android.jar
ANDROID_JAR=""
ANDROID_SDK="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-${HOME}/Android/Sdk}}"
if [ -d "${ANDROID_SDK}/platforms" ]; then
    ANDROID_JAR="$(find "${ANDROID_SDK}/platforms" -name "android.jar" 2>/dev/null | sort -V | tail -n 1 || true)"
fi
if [ -z "${ANDROID_JAR}" ] && [ -d "/opt/android-sdk/platforms" ]; then
    ANDROID_JAR="$(find "/opt/android-sdk/platforms" -name "android.jar" 2>/dev/null | sort -V | tail -n 1 || true)"
fi
if [ -z "${ANDROID_JAR}" ]; then
    # Fallback to search Gradle transform cache in user home
    ANDROID_JAR="$(find "${HOME}/.gradle" -name "android.jar" 2>/dev/null | head -n 1 || true)"
fi

if [ -z "${ANDROID_JAR}" ] || [ ! -f "${ANDROID_JAR}" ]; then
    echo "ERROR: Could not locate android.jar. Please set ANDROID_HOME or install Android SDK platforms." >&2
    exit 1
fi
echo "Using android.jar: ${ANDROID_JAR}"

# 2. Extract Godot classes from export template
GODOT_SRC_ZIP="${GODOT_ANDROID_SOURCE_ZIP:-}"
if [ -z "${GODOT_SRC_ZIP}" ]; then
    TEMPLATE_DIR="${XDG_DATA_HOME:-${HOME}/.local/share}/godot/export_templates"
    if [ -d "${TEMPLATE_DIR}" ]; then
        GODOT_SRC_ZIP="$(find "${TEMPLATE_DIR}" -name "android_source.zip" 2>/dev/null | sort -V | tail -n 1 || true)"
    fi
fi

if [ -z "${GODOT_SRC_ZIP}" ] || [ ! -f "${GODOT_SRC_ZIP}" ]; then
    echo "ERROR: Could not find Godot android_source.zip. Please install Godot export templates or set GODOT_ANDROID_SOURCE_ZIP." >&2
    exit 1
fi
echo "Using Godot source zip: ${GODOT_SRC_ZIP}"

unzip -q "${GODOT_SRC_ZIP}" "libs/debug/godot-lib.template_debug.aar" -d "${BUILD_TMP}"
unzip -q "${BUILD_TMP}/libs/debug/godot-lib.template_debug.aar" "classes.jar" -d "${BUILD_TMP}/godot_lib"
GODOT_JAR="${BUILD_TMP}/godot_lib/classes.jar"
echo "Extracted Godot classes: ${GODOT_JAR}"

# 3. Compile Java source
mkdir -p "${BUILD_TMP}/classes"
javac --release 17 \
    -cp "${ANDROID_JAR}:${GODOT_JAR}:${FMOD_JAR}" \
    -d "${BUILD_TMP}/classes" \
    "${SCRIPT_DIR}/src/org/godotengine/godot/plugin/fmodgd/FmodGDPlugin.java"
echo "Compiled FmodGDPlugin.java successfully."

# 4. Package plugin classes into classes.jar (keep fmod.jar standalone to avoid duplicate classes)
mkdir -p "${BUILD_TMP}/aar_root"
jar cf "${BUILD_TMP}/aar_root/classes.jar" -C "${BUILD_TMP}/classes" .

# 5. Add manifest & R.txt
cp "${SCRIPT_DIR}/AndroidManifest.xml" "${BUILD_TMP}/aar_root/"
touch "${BUILD_TMP}/aar_root/R.txt"

# 6. Create AAR
(cd "${BUILD_TMP}/aar_root" && jar cf "${OUT_AAR}" AndroidManifest.xml classes.jar R.txt)
echo "Generated AAR: ${OUT_AAR} ($(stat -c%s "${OUT_AAR}") bytes)"

echo "=== Build Complete ==="
