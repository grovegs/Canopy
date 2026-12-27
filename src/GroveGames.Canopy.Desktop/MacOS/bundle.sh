#!/bin/sh
# Publishes Canopy with Native AOT and wraps it in Canopy.app. Usage: [VERSION=1.2.3] [IDENTITY=certificate] bundle.sh [OUTPUT_DIR]
set -e
project="$(cd "$(dirname "$0")/.." && pwd)"
app="${1:-$project/bin}/Canopy.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish "$project" -c Release -r osx-arm64 -o "$app/Contents/MacOS" --nologo -v q ${VERSION:+-p:Version="$VERSION"}
rm -rf "$app/Contents/MacOS/Canopy.dSYM"
rm -f "$app"/Contents/MacOS/*.pdb
cp "$project/MacOS/Info.plist" "$app/Contents/Info.plist"
cp "$project/MacOS/Canopy.icns" "$app/Contents/Resources"
mv "$app/Contents/MacOS/Licenses" "$app/Contents/Resources"
if [ -n "$VERSION" ]; then
  # macOS accepts only numbers here, so 1.2.3-dev becomes 1.2.3.
  plutil -replace CFBundleShortVersionString -string "${VERSION%%-*}" "$app/Contents/Info.plist"
fi
if [ -n "$IDENTITY" ]; then
  # Apple notarizes only with the hardened runtime and a time stamp, and wants the inside signed first.
  codesign --force --options runtime --timestamp -s "$IDENTITY" "$app"/Contents/MacOS/*.dylib
  codesign --force --options runtime --timestamp -s "$IDENTITY" "$app"
else
  codesign --force --deep -s - "$app"
fi
echo "$app"
