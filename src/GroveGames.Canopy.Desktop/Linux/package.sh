#!/bin/sh
# Publishes Canopy with Native AOT and builds a package for Debian and Ubuntu, and an archive for the rest. Needs clang and zlib1g-dev. Usage: VERSION=1.2.3 package.sh OUTPUT_DIR
set -e
: "${VERSION:?}"
output="${1:?}"
mkdir -p "$output"
folder="$(dirname "$0")"
app=canopy
title=Canopy
case "$VERSION" in
  *-dev) app=canopy-dev title="Canopy Dev" ;;
esac
architecture="$(dpkg --print-architecture)"
runtime="linux-$(echo "$architecture" | sed 's/amd64/x64/')"
root="$(mktemp -d)"
chmod 755 "$root"
trap 'rm -rf "$root"' EXIT
name="Canopy-$VERSION-$runtime"

dotnet publish "$folder/.." -c Release -r "$runtime" -o "$root/$name" --nologo -v q "-p:Version=$VERSION"
rm -f "$root/$name"/*.dbg "$root/$name"/*.pdb
cp "$folder/$app.png" "$root/$name"
sed -e "s/^Name=.*/Name=$title/" -e "s/^Exec=canopy/Exec=$app/" -e "s/^Icon=.*/Icon=$app/" "$folder/canopy.desktop" > "$root/$name/$app.desktop"
tar -czf "$output/$name.tar.gz" -C "$root" "$name"

package="$root/package"
mkdir -p "$package/DEBIAN" "$package/usr/lib" "$package/usr/bin" "$package/usr/share/applications" "$package/usr/share/icons/hicolor/256x256/apps"
mv "$root/$name" "$package/usr/lib/$app"
mv "$package/usr/lib/$app/$app.desktop" "$package/usr/share/applications"
mv "$package/usr/lib/$app/$app.png" "$package/usr/share/icons/hicolor/256x256/apps"
ln -s "../lib/$app/Canopy" "$package/usr/bin/$app"

# Debian sorts a version with ~ before the one without it.
cat > "$package/DEBIAN/control" <<EOF
Package: $app
Version: $(echo "$VERSION" | sed 's/-/~/')
Architecture: $architecture
Maintainer: Grove Games
Section: devel
Depends: libc6, libfontconfig1, libice6, libsm6, libx11-6, libssl3 | libssl3t64
Description: Develop a game with an AI agent next to the running game
EOF
dpkg-deb --root-owner-group --build "$package" "$output/$name.deb"
