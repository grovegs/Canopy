#!/bin/sh
# Builds TerminalSpike.app (macOS needs a bundle for normal focus, menus and keyboard input).
set -e
cd "$(dirname "$0")"
app="${1:-bin/TerminalSpike.app}"
mkdir -p "$app/Contents/MacOS"
dotnet publish App -c Release -r osx-arm64 --self-contained -o "$app/Contents/MacOS" -v q --nologo
cat > "$app/Contents/Info.plist" <<'P'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>gs.grove.canopy.terminalspike</string>
<key>CFBundleName</key><string>TerminalSpike</string>
<key>CFBundleExecutable</key><string>TerminalSpike</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
P
codesign --force --deep -s - "$app"
echo "$app"
