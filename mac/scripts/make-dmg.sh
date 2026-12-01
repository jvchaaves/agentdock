#!/bin/sh
# Wraps dist/AgentDock.app in a compressed DMG: the app, a link to /Applications, and the app's
# icon on the mounted volume. Run after build-app.sh (or notarize.sh, so the app is stapled).
# Writes dist/AgentDock-<version>.dmg (or -apple-silicon.dmg for an arm64-only build).
set -euo pipefail
cd "$(dirname "$0")/.."

APP="dist/AgentDock.app"
EXE="$APP/Contents/MacOS/AgentDock"
if [ ! -x "$EXE" ] || [ ! -x "$APP/Contents/MacOS/AgentDockLauncher" ]; then
  echo "error: $APP is missing or incomplete. Run ./scripts/build-app.sh first." >&2
  exit 1
fi

VERSION="$(plutil -extract CFBundleShortVersionString raw "$APP/Contents/Info.plist")"
ARCHS="$(lipo -archs "$EXE")"
case "$ARCHS" in
  *arm64*x86_64*|*x86_64*arm64*) SUFFIX="" ;;
  arm64) SUFFIX="-apple-silicon" ;;
  *) SUFFIX="-$(echo "$ARCHS" | tr ' ' '-')" ;;
esac
VOL="AgentDock"
DMG="dist/AgentDock-${VERSION}${SUFFIX}.dmg"

WORK="$(mktemp -d)"
MOUNT=""
cleanup() {
  if [ -n "$MOUNT" ]; then hdiutil detach "$MOUNT" -quiet -force >/dev/null 2>&1 || true; fi
  rm -rf "$WORK"
}
trap cleanup EXIT

mkdir -p "$WORK/$VOL"
ditto "$APP" "$WORK/$VOL/AgentDock.app"
ln -s /Applications "$WORK/$VOL/Applications"

# Build read-write first so the volume can get the app's icon, then compress.
hdiutil create -quiet -volname "$VOL" -srcfolder "$WORK/$VOL" -fs HFS+ -format UDRW -ov "$WORK/rw.dmg"
MOUNT="$(mktemp -d "$WORK/mnt.XXXX")"
hdiutil attach -quiet -nobrowse -noautoopen -mountpoint "$MOUNT" "$WORK/rw.dmg"
SETFILE="$(xcrun -f SetFile 2>/dev/null || command -v SetFile || true)"
if [ -n "$SETFILE" ] && [ -f "$APP/Contents/Resources/AppIcon.icns" ]; then
  cp "$APP/Contents/Resources/AppIcon.icns" "$MOUNT/.VolumeIcon.icns"
  "$SETFILE" -a C "$MOUNT"
else
  echo "note: SetFile not found; the DMG volume keeps the default icon." >&2
fi
hdiutil detach -quiet "$MOUNT"
MOUNT=""

rm -f "$DMG"
hdiutil convert -quiet "$WORK/rw.dmg" -format UDZO -imagekey zlib-level=9 -o "$DMG"
hdiutil verify -quiet "$DMG"

echo "Wrote $DMG ($ARCHS)"
echo "If the app was notarized, staple the DMG with:"
echo "  xcrun stapler staple \"$DMG\""
