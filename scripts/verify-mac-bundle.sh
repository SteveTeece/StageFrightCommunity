#!/usr/bin/env bash
# Checks a built Mac Catalyst app for the QuestPDF files every PDF needs. The Mac bundler
# leaves files out with at most a warning, so a green build doesn't prove they are there
# (see the _BundleQuestPdfForMacCatalyst target in src/StageFright.App/StageFright.App.csproj).
#
# Usage: scripts/verify-mac-bundle.sh <path to .app or .pkg> [architectures]
#   architectures: the slices each native library must contain, default "x86_64 arm64"
#   (the CI builds are universal).
#
# Runs on macOS only (pkgutil, lipo). Used by the Mac jobs of debug-pre-release.yml and
# beta-pre-release.yml.
set -euo pipefail

INPUT="${1:?usage: verify-mac-bundle.sh <path to .app or .pkg> [architectures]}"
EXPECTED_ARCHS="${2:-x86_64 arm64}"

if [[ "$INPUT" == *.pkg ]]; then
  WORK_DIR=$(mktemp -d)
  trap 'rm -rf "$WORK_DIR"' EXIT
  pkgutil --expand-full "$INPUT" "$WORK_DIR/expanded"
  APP=$(find "$WORK_DIR/expanded" -maxdepth 4 -type d -name "*.app" -print -quit)
else
  APP="$INPUT"
fi

if [ -z "$APP" ] || [ ! -d "$APP" ]; then
  echo "::error::No .app bundle found in $INPUT."
  exit 1
fi

BUNDLE="$APP/Contents/MonoBundle"
FAILED=0

# QuestPDF's default font and its licence. QuestPDF scans the app's base directory for fonts.
for FILE in LatoFont/Lato-Regular.ttf LatoFont/Lato-Bold.ttf LatoFont/OFL.txt; do
  if [ -f "$BUNDLE/$FILE" ]; then
    echo "Found $FILE"
  else
    echo "::error::$FILE is missing from $BUNDLE."
    FAILED=1
  fi
done

# QuestPDF's native engine, with one slice per architecture the app runs on.
for LIB in libQuestPdfSkia.dylib libqpdf.dylib; do
  if [ ! -f "$BUNDLE/$LIB" ]; then
    echo "::error::$LIB is missing from $BUNDLE."
    FAILED=1
    continue
  fi
  ARCHS=$(lipo -archs "$BUNDLE/$LIB")
  echo "Found $LIB ($ARCHS)"
  for ARCH in $EXPECTED_ARCHS; do
    if [[ " $ARCHS " != *" $ARCH "* ]]; then
      echo "::error::$LIB has no $ARCH slice (has: $ARCHS)."
      FAILED=1
    fi
  done
done

if [ "$FAILED" -ne 0 ]; then
  echo "::error::The Mac app is missing files QuestPDF needs, so PDF output would fail."
  exit 1
fi
echo "QuestPDF fonts and native libraries are present in $APP."
