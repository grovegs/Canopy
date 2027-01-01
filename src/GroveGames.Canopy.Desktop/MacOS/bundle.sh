#!/bin/sh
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
for library in "$app"/Contents/MacOS/*.dylib; do
  lipo "$library" -thin arm64 -output "$library"
done
cp "$project/MacOS/Info.plist" "$app/Contents/Info.plist"
cp "$project/MacOS/$icon.icns" "$app/Contents/Resources/Canopy.icns"
plutil -replace CFBundleIdentifier -string "$id" "$app/Contents/Info.plist"
plutil -replace CFBundleName -string "$name" "$app/Contents/Info.plist"
mv "$app/Contents/MacOS/Licenses" "$app/Contents/Resources"
if [ -n "$VERSION" ]; then
  plutil -replace CFBundleShortVersionString -string "${VERSION%%-*}" "$app/Contents/Info.plist"
fi
if [ -n "$IDENTITY" ]; then
  codesign --force --options runtime --timestamp -s "$IDENTITY" "$app"/Contents/MacOS/*.dylib
  codesign --force --options runtime --timestamp -s "$IDENTITY" "$app"
else
  codesign --force --deep -s - "$app"
fi
echo "$app"
