#!/bin/sh
# Universal (arm64 + x86_64) AgentDock.app
# Default: ad-hoc signed. Set CODESIGN_IDENTITY to a Developer ID for notarization.
set -euo pipefail
cd "$(dirname "$0")/.."

PRODUCT_NAME="AgentDock"
BUNDLE_ID="app.agentdock.mac"
APP="dist/${PRODUCT_NAME}.app"
IDENTITY="${CODESIGN_IDENTITY:--}"

echo "Building arm64 and x86_64 release binaries…"
# Combined --arch arm64 --arch x86_64 needs full Xcode xcbuild. CLT can
# cross-compile one arch at a time; we lipo afterward.
# ARM64_ONLY=1 skips the x86_64 slice for a quick local install on Apple Silicon.
# Newer SwiftPM writes every --arch build to the same folder, so copy each slice out before
# building the next one (otherwise lipo sees x86_64 twice and the app comes out empty).
SLICES="$(mktemp -d)"
trap 'rm -rf "$SLICES"' EXIT
build_slice() {
  swift build -c release --arch "$1"
  local bin
  bin="$(swift build -c release --arch "$1" --show-bin-path)"
  mkdir -p "$SLICES/$1"
  cp "$bin/AgentDock" "$bin/AgentDockLauncher" "$SLICES/$1/"
  if [ -d "$bin/AgentDock_AgentDock.bundle" ]; then
    rm -rf "$SLICES/AgentDock_AgentDock.bundle"
    cp -R "$bin/AgentDock_AgentDock.bundle" "$SLICES/"
  fi
}
build_slice arm64
BIN_ARM="$SLICES/arm64"
if [ "${ARM64_ONLY:-0}" = "1" ]; then
  BIN_X86="/nonexistent"
else
  build_slice x86_64
  BIN_X86="$SLICES/x86_64"
fi

lipo_or_copy() {
  local name="$1"
  local dest="$2"
  if [ -f "${BIN_ARM}/${name}" ] && [ -f "${BIN_X86}/${name}" ]; then
    lipo -create "${BIN_ARM}/${name}" "${BIN_X86}/${name}" -output "${dest}"
  elif [ -f "${BIN_ARM}/${name}" ]; then
    echo "warning: x86_64 ${name} missing; arm64-only" >&2
    cp "${BIN_ARM}/${name}" "${dest}"
  else
    echo "error: ${name} not built" >&2
    exit 1
  fi
}

rm -rf dist
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"

lipo_or_copy AgentDock "$APP/Contents/MacOS/AgentDock"
lipo_or_copy AgentDockLauncher "$APP/Contents/MacOS/AgentDockLauncher"
chmod +x "$APP/Contents/MacOS/AgentDock" "$APP/Contents/MacOS/AgentDockLauncher"

if [ -f Sources/AgentDock/Resources/AppIcon.icns ]; then
  cp Sources/AgentDock/Resources/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"
fi
if [ -f Sources/AgentDock/Resources/BrandMark.png ]; then
  cp Sources/AgentDock/Resources/BrandMark.png "$APP/Contents/Resources/BrandMark.png"
fi
# SwiftPM resource bundle (mascots, logos, menu bar icon) from this build, not an older one.
if [ -d "$SLICES/AgentDock_AgentDock.bundle" ]; then
  cp -R "$SLICES/AgentDock_AgentDock.bundle" "$APP/Contents/Resources/"
else
  echo "error: AgentDock_AgentDock.bundle not built" >&2
  exit 1
fi

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleExecutable</key>
  <string>AgentDock</string>
  <key>CFBundleIconFile</key>
  <string>AppIcon</string>
  <key>CFBundleIdentifier</key>
  <string>${BUNDLE_ID}</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>${PRODUCT_NAME}</string>
  <key>CFBundleDisplayName</key>
  <string>${PRODUCT_NAME}</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleShortVersionString</key>
  <string>1.1.0</string>
  <key>CFBundleVersion</key>
  <string>2</string>
  <key>LSMinimumSystemVersion</key>
  <string>14.0</string>
  <key>NSHighResolutionCapable</key>
  <true/>
  <key>LSUIElement</key>
  <true/>
  <key>CFBundleLocalizations</key>
  <array>
    <string>en</string>
    <string>pt-BR</string>
  </array>
  <key>NSAppleEventsUsageDescription</key>
  <string>AgentDock quits a clone so it can reopen it with its new icon or name.</string>
  <key>NSHumanReadableCopyright</key>
  <string>MIT License. Based on lots_of_agents by Carl Lippert.</string>
  <key>LSApplicationCategoryType</key>
  <string>public.app-category.developer-tools</string>
  <key>LSArchitecturePriority</key>
  <array>
    <string>arm64</string>
    <string>x86_64</string>
  </array>
</dict>
</plist>
PLIST

# Entitlements for the Developer ID build. Hardened runtime is required for notarization.
ENTITLEMENTS="$(mktemp)"
cat > "$ENTITLEMENTS" <<'ENT'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>com.apple.security.cs.allow-jit</key>
  <false/>
  <!-- "Apply now" quits an open clone with a quit Apple Event; hardened runtime blocks
       Apple Events without this. -->
  <key>com.apple.security.automation.apple-events</key>
  <true/>
  <!-- Every clone runs with this launcher's signature, so macOS checks it for the microphone and
       camera; under hardened runtime a missing entitlement denies them silently (no prompt). -->
  <key>com.apple.security.device.audio-input</key>
  <true/>
  <key>com.apple.security.device.camera</key>
  <true/>
</dict>
</plist>
ENT

if [ "$IDENTITY" = "-" ]; then
  codesign --force --sign - --deep "$APP" >/dev/null 2>&1 || true
  echo "Ad-hoc signed $APP (Gatekeeper will reject this for strangers)."
else
  codesign --force --options runtime --timestamp --sign "$IDENTITY" --entitlements "$ENTITLEMENTS" \
    "$APP/Contents/MacOS/AgentDockLauncher"
  codesign --force --options runtime --timestamp --sign "$IDENTITY" --entitlements "$ENTITLEMENTS" \
    "$APP/Contents/MacOS/AgentDock"
  codesign --force --options runtime --timestamp --sign "$IDENTITY" --entitlements "$ENTITLEMENTS" \
    "$APP"
  echo "Developer ID signed $APP with $IDENTITY"
fi
rm -f "$ENTITLEMENTS"

echo "Architectures:"
lipo -info "$APP/Contents/MacOS/AgentDock" || true
echo "Run: open \"$APP\""
