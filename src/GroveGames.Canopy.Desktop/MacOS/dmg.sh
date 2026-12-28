#!/bin/sh
set -e
: "${VERSION:?}"
output="${1:?}"
mkdir -p "$output"
contents="$(mktemp -d)"
chmod 755 "$contents"
trap 'rm -rf "$contents"' EXIT
"$(dirname "$0")/bundle.sh" "$contents"
app="$(echo "$contents"/*.app)"
ln -s /Applications "$contents/Applications"
dmg="$output/Canopy-$VERSION-macos-arm64.dmg"
hdiutil create -quiet -ov -volname "$(basename "$app" .app)" -srcfolder "$contents" -format UDZO "$dmg"
echo "$dmg"
