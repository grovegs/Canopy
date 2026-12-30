#!/bin/sh
set -e
cd "$(dirname "$0")"
headers="${NODE_HEADERS:-$(dirname "$(dirname "$(command -v node)")")/include/node}"
output=../Runner/pictures.node
xcrun clang++ -std=c++17 -fobjc-arc -O2 -Wall -bundle -undefined dynamic_lookup -arch arm64 -arch x86_64 -mmacosx-version-min=12.0 \
  -isystem "$headers" CanopyPictures.mm -framework Foundation -framework Metal -framework IOSurface -o "$output"
strip -x "$output"
codesign --force -s - "$output"
