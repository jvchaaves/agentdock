# Writes the winget manifests for a release into winget\manifests\j\jvchaaves\AgentDock\<version>\
# (the same folder layout as the microsoft/winget-pkgs repository, ready for a pull request there).
#
#   .\scripts\winget-manifest.ps1 -Version 1.0.1          hash of the published release asset
#   .\scripts\winget-manifest.ps1 -Version 1.0.1 -Local   hash of dist\AgentDock-1.0.1.exe (to try it out)
#
# Then check it with:  winget validate --manifest winget\manifests\j\jvchaaves\AgentDock\1.0.1
param([Parameter(Mandatory)] [string] $Version, [switch] $Local, [string] $ReleaseDate = (Get-Date -Format 'yyyy-MM-dd'))
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$id = 'jvchaaves.AgentDock'
$url = "https://github.com/jvchaaves/agentdock/releases/download/v$Version/AgentDock-$Version.exe"

if ($Local) {
    $file = Join-Path $repo "dist\AgentDock-$Version.exe"
} else {
    $file = Join-Path ([IO.Path]::GetTempPath()) "AgentDock-$Version-$([Guid]::NewGuid().ToString('N')).exe"
    Invoke-WebRequest $url -OutFile $file -UseBasicParsing
}
$sha = (Get-FileHash $file -Algorithm SHA256).Hash
if (-not $Local) { Remove-Item $file -Force }

$out = Join-Path $repo "winget\manifests\j\jvchaaves\AgentDock\$Version"
# The \\?\ prefix lets .NET write past the old 260-character path limit (deep checkout folders).
$lp = '\\?\' + [IO.Path]::GetFullPath($out) + '\'
[IO.Directory]::CreateDirectory($lp) | Out-Null
$schema = '1.28.0'
$enc = New-Object Text.UTF8Encoding $false

[IO.File]::WriteAllText("$lp$id.yaml", @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schema
"@, $enc)

[IO.File]::WriteAllText("$lp$id.installer.yaml", @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $Version
MinimumOSVersion: 10.0.0.0
InstallerType: exe
Scope: user
InstallModes:
- interactive
- silent
- silentWithProgress
InstallerSwitches:
  Silent: --install --silent
  SilentWithProgress: --install --silent
  Interactive: --install
UpgradeBehavior: install
ProductCode: AgentDock
ReleaseDate: $ReleaseDate
AppsAndFeaturesEntries:
- DisplayName: AgentDock
  Publisher: jvchaaves
  DisplayVersion: $Version
  ProductCode: AgentDock
Installers:
- Architecture: neutral
  InstallerUrl: $url
  InstallerSha256: $sha
ManifestType: installer
ManifestVersion: $schema
"@, $enc)

[IO.File]::WriteAllText("$lp$id.locale.en-US.yaml", @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: en-US
Publisher: jvchaaves
PublisherUrl: https://github.com/jvchaaves
PublisherSupportUrl: https://github.com/jvchaaves/agentdock/issues
PackageName: AgentDock
PackageUrl: https://github.com/jvchaaves/agentdock
License: MIT
LicenseUrl: https://github.com/jvchaaves/agentdock/blob/main/LICENSE
Copyright: Copyright (c) 2026 AgentDock contributors; based on lots_of_agents by Carl Lippert
ShortDescription: Run several signed-in copies of your AI apps (Claude, ChatGPT, Cursor) side by side.
Description: |-
  AgentDock keeps several accounts of AI desktop apps signed in at the same time on one Windows PC:
  Claude Work and Claude Personal, two ChatGPTs, a Cursor per client. Each clone starts the same
  installed app with its own data folder and gets its own taskbar button, icon and name. Browser
  sign-ins go back to the clone that started them. Lives in the tray; open clones with a shortcut.
Moniker: agentdock
Tags:
- ai
- chatgpt
- claude
- cursor
- multi-account
- profiles
ReleaseNotesUrl: https://github.com/jvchaaves/agentdock/releases/tag/v$Version
ManifestType: defaultLocale
ManifestVersion: $schema
"@, $enc)

Write-Host "Manifests: $out"
Write-Host "SHA256:    $sha  ($(if ($Local) { 'local build' } else { $url }))"
