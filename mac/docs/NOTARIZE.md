# Notarize AgentDock

Public downloads must be a **Developer ID signed, notarized, stapled universal DMG**. Ad-hoc `codesign --sign -` is rejected by Gatekeeper.

Until a Developer ID Application certificate is in the keychain, `./scripts/notarize.sh` exits with instructions instead of producing a fake “signed” build. Use your own team's certificate: `security find-identity -v -p codesigning` lists every identity on the Mac, including other people's.

## One-time Apple setup

1. Enroll in the Apple Developer Program.
2. Create a **Developer ID Application** certificate and install it in Keychain. Easiest: Xcode › Settings › Accounts › your team › Manage Certificates › + › Developer ID Application. Only the team's Account Holder can create it.
3. Create an [app-specific password](https://appleid.apple.com).
4. Store notary credentials:

```bash
xcrun notarytool store-credentials "agentdock" \
  --apple-id "you@example.com" \
  --team-id "TEAMID"
```

It asks for the app-specific password and keeps it in the keychain (it never goes into a file or the shell history).

## Build, notarize, staple

```bash
export CODESIGN_IDENTITY="Developer ID Application: Your Name (TEAMID)"
export NOTARY_PROFILE="agentdock"
./scripts/notarize.sh
```

That builds the universal app signed with hardened runtime, notarizes and staples it, builds `dist/AgentDock-<version>.dmg` around it, then signs, notarizes and staples the DMG too (two submissions, a few minutes each).

Confirm:

```bash
spctl --assess --type execute -v "dist/AgentDock.app"
spctl --assess --type open --context context:primary-signature -v "dist/AgentDock-<version>.dmg"
```

Attach the stapled DMG to the GitHub Release for that version. That is the only artifact strangers should download.

## What not to ship

- Unsigned or ad-hoc zip as the public download
- Grok Bot.app or Cursor.app inside the DMG
- A Mac App Store build (not in scope)
