#!/bin/sh
# Public download: Developer ID signed, notarized and stapled universal app inside a signed,
# notarized and stapled DMG. Requires:
#   CODESIGN_IDENTITY   e.g. "Developer ID Application: Your Name (TEAMID)"
#   NOTARY_PROFILE      notarytool keychain profile (xcrun notarytool store-credentials)
set -euo pipefail
cd "$(dirname "$0")/.."

if [ -z "${CODESIGN_IDENTITY:-}" ]; then
  echo "error: CODESIGN_IDENTITY is not set." >&2
  echo "List the Developer ID certificates in your keychain with:" >&2
  echo "  security find-identity -v -p codesigning" >&2
  echo "then:" >&2
  echo "  export CODESIGN_IDENTITY='Developer ID Application: Your Name (TEAMID)'" >&2
  echo "  export NOTARY_PROFILE='agentdock'" >&2
  echo "  xcrun notarytool store-credentials \"\$NOTARY_PROFILE\" --apple-id YOU --team-id TEAMID" >&2
  echo "  ./scripts/notarize.sh" >&2
  exit 1
fi
if [ -z "${NOTARY_PROFILE:-}" ]; then
  echo "error: NOTARY_PROFILE is not set (notarytool keychain profile name)." >&2
  exit 1
fi
# Name or SHA-1 hash. Use the hash when two certificates share the same name (codesign refuses an
# ambiguous name).
if ! security find-identity -v -p codesigning | grep -Fq -e "\"$CODESIGN_IDENTITY\"" -e " $CODESIGN_IDENTITY "; then
  echo "error: no valid signing identity named \"$CODESIGN_IDENTITY\" in the keychain." >&2
  exit 1
fi

# 1. Universal app, signed with hardened runtime (build-app.sh reads CODESIGN_IDENTITY).
./scripts/build-app.sh
APP="dist/AgentDock.app"
codesign --verify --deep --strict --verbose=2 "$APP"

# 2. Notarize the app and staple it, so a copy dragged out of the DMG also works offline.
ZIP="dist/AgentDock-notarize.zip"
rm -f "$ZIP"
ditto -c -k --keepParent "$APP" "$ZIP"
echo "Notarizing the app…"
xcrun notarytool submit "$ZIP" --keychain-profile "$NOTARY_PROFILE" --wait
xcrun stapler staple "$APP"
spctl --assess --type execute -v "$APP"
rm -f "$ZIP"

# 3. DMG around the stapled app; sign it, notarize it and staple it too.
./scripts/make-dmg.sh
VERSION="$(plutil -extract CFBundleShortVersionString raw "$APP/Contents/Info.plist")"
DMG="dist/AgentDock-${VERSION}.dmg"
codesign --force --timestamp --sign "$CODESIGN_IDENTITY" "$DMG"
echo "Notarizing the DMG…"
xcrun notarytool submit "$DMG" --keychain-profile "$NOTARY_PROFILE" --wait
xcrun stapler staple "$DMG"
spctl --assess --type open --context context:primary-signature -v "$DMG"
echo "Ready: $DMG — this is the public download."
