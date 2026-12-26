#!/bin/sh
# Publishes Canopy with Native AOT and wraps it in Canopy.app. Usage: bundle.sh [OUTPUT_DIR]
set -e
project="$(cd "$(dirname "$0")/.." && pwd)"
app="${1:-$project/bin}/Canopy.app"
mkdir -p "$app/Contents/MacOS"
dotnet publish "$project" -c Release -r osx-arm64 -o "$app/Contents/MacOS" --nologo -v q
rm -rf "$app/Contents/MacOS/Canopy.dSYM"
rm -f "$app"/Contents/MacOS/*.pdb
cp "$project/MacOS/Info.plist" "$app/Contents/Info.plist"
codesign --force --deep -s - "$app"
echo "$app"
