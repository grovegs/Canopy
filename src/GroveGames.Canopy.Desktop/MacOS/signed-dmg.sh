#!/bin/bash
# Builds the macOS installer, signed with our Developer ID and notarized by Apple. Usage: VERSION=1.2.3 signed-dmg.sh OUTPUT_DIR
# Needs CERTIFICATE (.p12) and API_KEY (.p8), both in base64, CERTIFICATE_PASSWORD, API_KEY_ID and API_ISSUER_ID.
set -euo pipefail
: "${VERSION:?}" "${CERTIFICATE:?}" "${CERTIFICATE_PASSWORD:?}" "${API_KEY:?}" "${API_KEY_ID:?}" "${API_ISSUER_ID:?}"
output="${1:?}"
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

password="$(openssl rand -hex 32)"
security create-keychain -p "$password" "$keychain"
security set-keychain-settings -lut 3600 "$keychain"
security unlock-keychain -p "$password" "$keychain"
security list-keychains -d user -s "$keychain" ${keychains[@]+"${keychains[@]}"}

printf '%s' "$CERTIFICATE" | base64 -d > "$secrets/certificate.p12"
printf '%s' "$API_KEY" | base64 -d > "$secrets/key.p8"
security import "$secrets/certificate.p12" -k "$keychain" -P "$CERTIFICATE_PASSWORD" -T /usr/bin/codesign > /dev/null
security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" > /dev/null

# An exported certificate comes without the one of Apple that vouches for it.
curl -fsSL https://www.apple.com/certificateauthority/DeveloperIDG2CA.cer -o "$secrets/authority.cer"
security import "$secrets/authority.cer" -k "$keychain" > /dev/null

identity="$(security find-identity -v -p codesigning "$keychain" | awk '/"Developer ID Application: / { print $2; exit }')"

if [ -z "$identity" ]; then
  echo "The certificate is not a valid Developer ID Application certificate with its key. It holds:" >&2
  security find-identity "$keychain" | grep -o '".*' | sort -u >&2 || true
  exit 1
fi

umask 022
unset CERTIFICATE CERTIFICATE_PASSWORD API_KEY
IDENTITY="$identity" "$(dirname "$0")/dmg.sh" "$output"
dmg="$output/Canopy-$VERSION-macos-arm64.dmg"
codesign --force --timestamp -s "$identity" "$dmg"

notary=(--key "$secrets/key.p8" --key-id "$API_KEY_ID" --issuer "$API_ISSUER_ID")
answer="$(xcrun notarytool submit "$dmg" "${notary[@]}" --wait --timeout 20m --output-format json)" || true
echo "$answer"

if [ "$(printf '%s' "$answer" | plutil -extract status raw -o - - 2> /dev/null)" != Accepted ]; then
  id="$(printf '%s' "$answer" | plutil -extract id raw -o - - 2> /dev/null)" && xcrun notarytool log "$id" "${notary[@]}" >&2
  exit 1
fi

xcrun stapler staple -q "$dmg"
