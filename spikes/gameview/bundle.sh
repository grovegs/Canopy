#!/bin/sh
# Builds GameViewSpike.app.
set -e
cd "$(dirname "$0")"
app="bin/GameViewSpike.app"
mkdir -p "$app/Contents/MacOS"
dotnet publish App -c Release -r osx-arm64 --self-contained -o "$app/Contents/MacOS" -v q --nologo
cat > "$app/Contents/Info.plist" <<'P'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>gs.grove.canopy.gameviewspike</string>
<key>CFBundleName</key><string>GameViewSpike</string>
<key>CFBundleExecutable</key><string>GameViewSpike</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
P
codesign --force --deep -s - "$app"
echo "$app"
