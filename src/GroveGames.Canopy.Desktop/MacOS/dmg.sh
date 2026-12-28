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
attempt=1
until hdiutil create -ov -volname "$(basename "$app" .app)" -srcfolder "$contents" -format UDZO "$dmg" >&2; do
  [ "$attempt" -lt 4 ] || exit 1
  sleep $((attempt * 5))
  attempt=$((attempt + 1))
done
echo "$dmg"
