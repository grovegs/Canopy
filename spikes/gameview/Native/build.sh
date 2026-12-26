#!/bin/sh
set -e
cd "$(dirname "$0")"
unity="${UNITY_APP:-/Applications/Unity/Hub/Editor/6000.3.26f1/Unity.app}"
xcrun clang++ -std=c++17 -fobjc-arc -O2 -dynamiclib -arch arm64 -mmacosx-version-min=12.0 \
  -I "$unity/Contents/PluginAPI" CanopySurface.mm -framework AppKit -framework Metal -framework IOSurface \
  -o ../Unity/Assets/Canopy/Plugins/CanopySurface.dylib
xcrun clang -O2 -dynamiclib -arch arm64 -mmacosx-version-min=12.0 CanopyHost.c -framework IOSurface -o ../App/libCanopyHost.dylib
