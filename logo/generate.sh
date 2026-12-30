#!/bin/sh
set -e
folder="$(cd "$(dirname "$0")" && pwd)"
apps="$folder/../src/GroveGames.Canopy"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

round() {
  magick "$1" -resize "$2x$2" \( -size "$2x$2" xc:none -fill white -draw "roundrectangle 0,0,$(($2 - 1)),$(($2 - 1)),$3,$3" \) -compose DstIn -composite -compose Over -background none -gravity center -extent 1024x1024 "PNG32:$4"
}

icons() {
  round "$1" 824 185 "$work/mac.png"
  round "$1" 1024 205 "$work/full.png"

  mkdir "$work/$2.iconset"
  for size in 16 32 128 256 512; do
    magick "$work/mac.png" -resize "${size}x$size" "$work/$2.iconset/icon_${size}x$size.png"
    magick "$work/mac.png" -resize "$((size * 2))x$((size * 2))" "$work/$2.iconset/icon_${size}x$size@2x.png"
  done
  iconutil -c icns "$work/$2.iconset" -o "$apps.Desktop/MacOS/$2.icns"

  magick "$work/full.png" -define icon:auto-resize=256,64,48,32,24,16 "$apps.Desktop/Windows/$3.ico"
  magick "$work/full.png" -resize 256x256 -strip "$apps.Desktop/Linux/$4.png"

  magick "$1" -alpha off -strip "PNG24:$apps.iOS/Assets.xcassets/$5.appiconset/icon.png"
}

sips -s format png "$folder/canopy.svg" --out "$work/square.png" > /dev/null
sips -s format png "$folder/dev.svg" --out "$work/badge.png" > /dev/null
magick "$work/square.png" "$work/badge.png" -composite "$work/square-dev.png"

icons "$work/square.png" Canopy Canopy canopy AppIcon
icons "$work/square-dev.png" CanopyDev CanopyDev canopy-dev AppIconDev

round "$work/square.png" 1024 205 "$work/launch.png"
for scale in 1 2 3; do
  magick "$work/launch.png" -resize "$((112 * scale))x$((112 * scale))" -strip "PNG32:$apps.iOS/Assets.xcassets/LaunchIcon.imageset/icon@${scale}x.png"
done
