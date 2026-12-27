#!/bin/bash
# Builds Canopy for an iPhone or iPad, signed for the devices of a provisioning profile. Usage: VERSION=1.2.3-dev [BUILD=1] ipa.sh OUTPUT_DIR
# Needs the iOS workload, and CERTIFICATE (.p12) and PROFILE (.mobileprovision) in base64, and CERTIFICATE_PASSWORD. Without PROFILE it builds only the app, unsigned.
set -euo pipefail
: "${VERSION:?}"
mkdir -p "${1:?}"
output="$(cd "$1" && pwd)"
project="$(cd "$(dirname "$0")" && pwd)"
build="$project/bin/Device"
rm -rf "$build"

# With an Xcode older than the workload wants, only the dynamic registrar builds (docs/design.md §8).
dotnet build "$project" -c Release -r ios-arm64 -o "$build" --nologo -v q -p:Version="$VERSION" -p:ApplicationVersion="${BUILD:-1}" -p:EnableCodeSigning=false \
  -p:ValidateXcodeVersion=false -p:MtouchLink=SdkOnly -p:Registrar=dynamic -p:MtouchExtraArgs=--registrar:dynamic
app="$build/Canopy.app"
id="$(plutil -extract CFBundleIdentifier raw "$app/Info.plist")"

if [ -z "${PROFILE:-}" ]; then
  echo "$app"
  exit
fi

: "${CERTIFICATE:?}" "${CERTIFICATE_PASSWORD:?}"
umask 077
secrets="$(mktemp -d)"
keychain="$secrets/canopy.keychain-db"
keychains=()

while IFS= read -r line; do
  keychains+=("$line")
done < <(security list-keychains -d user | sed -e 's/^ *"//' -e 's/"$//')

# The Mac also builds other apps, so it gets its own list of keychains back.
clean_up() {
  security list-keychains -d user -s ${keychains[@]+"${keychains[@]}"} || true
  security delete-keychain "$keychain" 2> /dev/null || true
  rm -rf "$secrets"
}
trap clean_up EXIT

printf '%s' "$PROFILE" | base64 -d > "$secrets/profile"
security cms -D -i "$secrets/profile" -o "$secrets/profile.plist"
plutil -extract Entitlements xml1 -o "$secrets/entitlements.plist" "$secrets/profile.plist"
allowed="$(plutil -extract application-identifier raw "$secrets/entitlements.plist")"

if [ "${allowed#*.}" != "$id" ]; then
  echo "The provisioning profile is for ${allowed#*.}, and this app is $id." >&2
  exit 1
fi

if [ "$(plutil -extract ExpirationDate raw "$secrets/profile.plist")" \< "$(date -u +%Y-%m-%dT%H:%M:%SZ)" ]; then
  echo "The provisioning profile has expired." >&2
  exit 1
fi

password="$(openssl rand -hex 32)"
security create-keychain -p "$password" "$keychain"
security set-keychain-settings -lut 3600 "$keychain"
security unlock-keychain -p "$password" "$keychain"
security list-keychains -d user -s "$keychain" ${keychains[@]+"${keychains[@]}"}
printf '%s' "$CERTIFICATE" | base64 -d > "$secrets/certificate.p12"
security import "$secrets/certificate.p12" -k "$keychain" -P "$CERTIFICATE_PASSWORD" -T /usr/bin/codesign > /dev/null
security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" > /dev/null

# An exported certificate comes without the one of Apple that vouches for it.
curl -fsSL https://www.apple.com/certificateauthority/AppleWWDRCAG3.cer -o "$secrets/authority.cer"
security import "$secrets/authority.cer" -k "$keychain" > /dev/null
identity="$(security find-identity -v -p codesigning "$keychain" | awk '/"(Apple|iPhone) Distribution: / { print $2; exit }')"

if [ -z "$identity" ]; then
  echo "The certificate is not a valid Apple Distribution certificate with its key." >&2
  exit 1
fi

cp "$secrets/profile" "$app/embedded.mobileprovision"
chmod 644 "$app/embedded.mobileprovision"
find "$app" \( -name '*.dylib' -o -name '*.framework' \) -prune -exec codesign --force -s "$identity" {} \;
codesign --force -s "$identity" --entitlements "$secrets/entitlements.plist" --generate-entitlement-der "$app"
codesign --verify --deep --strict "$app"

umask 022
mkdir "$secrets/Payload"
mv "$app" "$secrets/Payload"
ipa="$output/Canopy-$VERSION-ios.ipa"
rm -f "$ipa"
(cd "$secrets" && zip -qry "$ipa" Payload)
echo "$ipa"
