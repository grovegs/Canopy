#!/bin/sh
# Publishes Canopy with Native AOT and wraps it in Canopy.app, or in "Canopy Dev.app" when the version ends in -dev. Usage: [VERSION=1.2.3] [IDENTITY=certificate] bundle.sh [OUTPUT_DIR]
set -e
project="$(cd "$(dirname "$0")/.." && pwd)"
name=Canopy
id=com.grovegames.canopy
icon=Canopy
case "$VERSION" in
  *-dev) name="Canopy Dev" id=com.grovegames.canopy.dev icon=CanopyDev ;;
esac
app="${1:-$project/bin}/$name.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
dotnet publish "$project" -c Release -r osx-arm64 -o "$app/Contents/MacOS" --nologo -v q ${VERSION:+-p:Version="$VERSION"}
rm -rf "$app/Contents/MacOS/Canopy.dSYM"
rm -f "$app"/Contents/MacOS/*.pdb
cp "$project/MacOS/Info.plist" "$app/Contents/Info.plist"
cp "$project/MacOS/$icon.icns" "$app/Contents/Resources/Canopy.icns"
plutil -replace CFBundleIdentifier -string "$id" "$app/Contents/Info.plist"
plutil -replace CFBundleName -string "$name" "$app/Contents/Info.plist"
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
