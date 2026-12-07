#!/usr/bin/env bash
# One standalone APK for direct install, plus one AAB per store.
# The APK is generalFdroid and contains only the F-Droid link.
# RuStore is generalRustore. Google Play is the minified generalGoogle play bundle.
# Huawei is chinaPiplPolicyHuawei and asks for the privacy policy and license.
# Each bundle contains only that store's listing link.
# The Play bundle is the only minified, obfuscated output.
# Required env: VERSION (date from CHANGELOG.md, for example 2026.10.08)
# Optional signing env:
#   ANDROID_KEYSTORE_FILE, ANDROID_KEYSTORE_PASSWORD, ANDROID_KEY_ALIAS, ANDROID_KEY_PASSWORD
set -euo pipefail

ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
ANDROID_ROOT="$ROOT/sources/android"
VERSION="${VERSION:?VERSION is required}"
VERSION="$(printf '%s' "$VERSION" | grep -oE '[0-9]{4}\.[0-9]{2}\.[0-9]{2}' | head -1)"
if [ -z "$VERSION" ]; then
  echo "VERSION must contain a date like 2026.10.08 (from CHANGELOG.md)."
  exit 1
fi
VERSION_CODE="${VERSION_CODE:-$(printf '%s' "$VERSION" | tr -d '.')}"
OUT_DIR="${OUT_DIR:-$ROOT/Output}"

if [ -z "${ANDROID_KEYSTORE_FILE:-}" ] || [ ! -f "$ANDROID_KEYSTORE_FILE" ]; then
  unset ANDROID_KEYSTORE_FILE ANDROID_KEYSTORE_PASSWORD ANDROID_KEY_ALIAS ANDROID_KEY_PASSWORD || true
  echo "No release keystore. Building unsigned."
else
  echo "Release keystore found. Building signed."
fi

chmod +x "$ANDROID_ROOT/gradlew"
sed -i 's/\r$//' "$ANDROID_ROOT/gradlew"

unset GRADLE_OPTS || true

(
  cd "$ANDROID_ROOT"
  sh ./gradlew --no-daemon \
    assembleGeneralFdroidRelease \
    bundleGeneralRustoreRelease \
    bundleChinaPiplPolicyHuaweiRelease \
    bundleGeneralGooglePlay \
    -PappVersionName="$VERSION" \
    -PappVersionCode="$VERSION_CODE"
)

first_existing() {
  for candidate in "$@"; do
    if [ -f "$candidate" ]; then
      printf '%s\n' "$candidate"
      return 0
    fi
  done
  return 1
}

copy_output() {
  local label="$1"
  local dest="$2"
  shift 2
  local src
  if ! src=$(first_existing "$@"); then
    echo "$label not found."
    find "$ANDROID_ROOT/app/build/outputs" -type f \( -name '*.apk' -o -name '*.aab' -o -name 'mapping.txt' \) || true
    exit 1
  fi
  cp "$src" "$dest"
  echo "$label: $dest"
  ls -lh "$dest"
}

mkdir -p "$OUT_DIR"
copy_output "Standalone APK" "$OUT_DIR/butil_${VERSION}_android.apk" \
  "$ANDROID_ROOT/app/build/outputs/apk/generalFdroid/release/app-general-fdroid-release.apk" \
  "$ANDROID_ROOT/app/build/outputs/apk/generalFdroid/release/app-general-fdroid-release-unsigned.apk"
copy_output "RuStore AAB" "$OUT_DIR/butil_${VERSION}_android_rustore.aab" \
  "$ANDROID_ROOT/app/build/outputs/bundle/generalRustoreRelease/app-general-rustore-release.aab" \
  "$ANDROID_ROOT/app/build/outputs/bundle/generalRustoreRelease/app-general-rustore-release-unsigned.aab"
copy_output "Huawei AAB" "$OUT_DIR/butil_${VERSION}_android_huawei.aab" \
  "$ANDROID_ROOT/app/build/outputs/bundle/chinaPiplPolicyHuaweiRelease/app-chinaPiplPolicy-huawei-release.aab" \
  "$ANDROID_ROOT/app/build/outputs/bundle/chinaPiplPolicyHuaweiRelease/app-chinaPiplPolicy-huawei-release-unsigned.aab"
copy_output "Google Play AAB" "$OUT_DIR/butil_${VERSION}_android_google.aab" \
  "$ANDROID_ROOT/app/build/outputs/bundle/generalGooglePlay/app-general-google-play.aab" \
  "$ANDROID_ROOT/app/build/outputs/bundle/generalGooglePlay/app-general-google-play-unsigned.aab"
copy_output "Google Play mapping" "$OUT_DIR/butil_${VERSION}_android_google.mapping.txt" \
  "$ANDROID_ROOT/app/build/outputs/mapping/generalGooglePlay/mapping.txt"
