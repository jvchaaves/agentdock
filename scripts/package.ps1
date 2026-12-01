# Builds the download for GitHub Releases: dist\AgentDock-Setup-<version>.zip
#   AgentDock.exe          ready-built app
#   Install AgentDock.cmd  double-click to install (no admin)
#   Uninstall AgentDock.cmd
#   install.ps1 / uninstall.ps1 / outside.ps1
#   README.txt             short instructions (EN + PT-BR), incl. the SmartScreen note
#   -NoBuild: zip the existing dist\AgentDock.exe (e.g. after it was code-signed)
param([switch] $NoBuild)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $NoBuild) { & (Join-Path $PSScriptRoot 'build.ps1') }
$exe = Join-Path $repo 'dist\AgentDock.exe'
$version = (Get-Item $exe).VersionInfo.FileVersion -replace '\.0$', ''

$stage = Join-Path $repo 'dist\AgentDock-Setup'
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item $exe $stage
foreach ($f in 'install.ps1', 'uninstall.ps1', 'outside.ps1') { Copy-Item (Join-Path $PSScriptRoot $f) $stage }

Set-Content (Join-Path $stage 'Install AgentDock.cmd') -Encoding ASCII -Value @'
@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1"
if errorlevel 1 pause
'@
Set-Content (Join-Path $stage 'Uninstall AgentDock.cmd') -Encoding ASCII -Value @'
@echo off
echo Removes AgentDock. Your clones' logins and chats are kept.
echo Remove o AgentDock. Os logins e conversas dos clones ficam guardados.
pause
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0uninstall.ps1"
pause
'@
Set-Content (Join-Path $stage 'README.txt') -Encoding UTF8 -Value @"
AgentDock $version
Run several signed-in copies of your AI apps (Claude, ChatGPT, Cursor...) on one Windows PC.

INSTALL
1. Extract this zip (right-click > Extract All). Don't run it from inside the zip.
2. Double-click "Install AgentDock.cmd". No admin rights needed.
3. Windows may show "Windows protected your PC" (SmartScreen). AgentDock isn't code-signed yet,
   so Windows doesn't know it. Click "More info" > "Run anyway". The source code is public:
   https://github.com/jvchaaves/agentdock

UNINSTALL
Double-click "Uninstall AgentDock.cmd". Your clones' logins and chats are kept.

------------------------------------------------------------------

AgentDock $version
Use várias contas dos seus apps de IA (Claude, ChatGPT, Cursor...) ao mesmo tempo no Windows.

INSTALAR
1. Extraia o zip (botão direito > Extrair tudo). Não rode de dentro do zip.
2. Dê dois cliques em "Install AgentDock.cmd". Não precisa de administrador.
3. O Windows pode mostrar "O Windows protegeu o computador" (SmartScreen). O AgentDock ainda
   não tem assinatura digital, então o Windows não o conhece. Clique em "Mais informações" >
   "Executar assim mesmo". O código é aberto: https://github.com/jvchaaves/agentdock

DESINSTALAR
Dê dois cliques em "Uninstall AgentDock.cmd". Os logins e conversas dos clones ficam guardados.
"@

$zip = Join-Path $repo "dist\AgentDock-Setup-$version.zip"
Remove-Item $zip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
# The bare exe is also a release asset: it installs itself (double-click, or winget runs
# "AgentDock-<version>.exe --install --silent").
$bare = Join-Path $repo "dist\AgentDock-$version.exe"
Copy-Item $exe $bare -Force
Write-Host "Package: $zip"
Write-Host "Installer: $bare"
