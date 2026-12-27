#!/bin/sh
# Makes the icons of all apps from canopy.svg. Needs macOS and ImageMagick. The Android icon is a vector of its own in its Resources.
set -e
folder="$(cd "$(dirname "$0")" && pwd)"
apps="$folder/../src/GroveGames.Canopy"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

sips -s format png "$folder/canopy.svg" --out "$work/square.png" > /dev/null

# round SIZE RADIUS FILE: macOS leaves a border around an icon, the others do not.
round() {
  magick "$work/square.png" -resize "$1x$1" \( -size "$1x$1" xc:none -fill white -draw "roundrectangle 0,0,$(($1 - 1)),$(($1 - 1)),$2,$2" \) -compose DstIn -composite -compose Over -background none -gravity center -extent 1024x1024 "PNG32:$3"
}

round 824 185 "$work/mac.png"
round 1024 205 "$work/full.png"

mkdir "$work/Canopy.iconset"
for size in 16 32 128 256 512; do
  magick "$work/mac.png" -resize "${size}x$size" "$work/Canopy.iconset/icon_${size}x$size.png"
  magick "$work/mac.png" -resize "$((size * 2))x$((size * 2))" "$work/Canopy.iconset/icon_${size}x$size@2x.png"
done
iconutil -c icns "$work/Canopy.iconset" -o "$apps.Desktop/MacOS/Canopy.icns"

magick "$work/full.png" -define icon:auto-resize=256,64,48,32,24,16 "$apps.Desktop/Windows/Canopy.ico"
magick "$work/full.png" -resize 256x256 -strip "$apps.Desktop/Linux/canopy.png"

# iOS rounds the corners itself and refuses an icon with transparency.
magick "$work/square.png" -alpha off -strip "PNG24:$apps.iOS/Assets.xcassets/AppIcon.appiconset/icon.png"
