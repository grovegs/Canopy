#!/bin/sh
# Builds the plugin into the package. UNITY_APP points to the Unity.app whose plugin headers are used.
set -e
cd "$(dirname "$0")"
unity="${UNITY_APP:-$(ls -d /Applications/Unity/Hub/Editor/*/Unity.app | tail -1)}"
output=../Packages/com.grovegames.canopy/Plugins/macOS/CanopySurface.dylib
xcrun clang++ -std=c++17 -fobjc-arc -O2 -Wall -dynamiclib -arch arm64 -arch x86_64 -mmacosx-version-min=12.0 \
  -I "$unity/Contents/Resources/PluginAPI" -I "$unity/Contents/PluginAPI" CanopySurface.mm -framework AppKit -framework Metal -framework IOSurface \
  -install_name @rpath/CanopySurface.dylib -o "$output"
codesign --force -s - "$output"
