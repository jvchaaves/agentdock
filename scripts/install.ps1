# Installs AgentDock for the current user (no admin rights):
#   %LOCALAPPDATA%\AgentDock\app\AgentDock.exe  + Start menu shortcut + sign-in link handler
# Existing clones keep working; their shortcuts are rebuilt to point at the installed exe.
#
# If this runs inside a Microsoft Store (MSIX) app — e.g. a terminal opened from the Claude
# desktop app — Windows virtualizes AppData and HKCU writes: the install would only exist inside
# that app's sandbox and Explorer, the taskbar and browsers would never see it. In that case the
# script stages itself in %USERPROFILE%\.agentdock\setup and re-runs through Explorer, outside it.
param([switch] $NoLaunch, [switch] $Staged)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'outside.ps1')

$here = $PSScriptRoot
# Use a ready-built exe next to this script (download package or staged copy), else the repo's dist build.
$besideMe = Join-Path $here 'AgentDock.exe'
$built = if (Test-Path $besideMe) { $besideMe } else { Join-Path (Split-Path -Parent $here) 'dist\AgentDock.exe' }
if (-not $Staged -and -not (Test-Path $built)) { & (Join-Path $here 'build.ps1') }

if (-not $Staged -and (Test-InsidePackage)) {
    Invoke-Outside $MyInvocation.MyCommand.Path $(if ($NoLaunch) { '-NoLaunch' } else { '' }) @($built)
    return
}

$appDir = Join-Path $env:LOCALAPPDATA 'AgentDock\app'
New-Item -ItemType Directory -Force $appDir | Out-Null
$exe = Join-Path $appDir 'AgentDock.exe'
# Stop the running tray app so it restarts on the new version (clone watchers keep running).
Get-CimInstance Win32_Process -Filter "Name='AgentDock.exe'" | Where-Object { $_.ExecutablePath -eq $exe -and $_.CommandLine -notmatch '--launch|--url' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
# Running clones keep a small AgentDock.exe watcher alive. Windows lets us rename a running
# exe (not overwrite it), so move the old one aside and clean up leftovers from earlier updates.
Get-ChildItem $appDir -Filter 'AgentDock.old-*.exe' -ErrorAction SilentlyContinue | ForEach-Object { try { Remove-Item $_.FullName -Force -ErrorAction Stop } catch { } }
if (Test-Path $exe) {
    try { Remove-Item $exe -Force -ErrorAction Stop }
    catch { Rename-Item $exe ("AgentDock.old-{0}.exe" -f [DateTime]::Now.Ticks) }
}
Copy-Item $built $exe -Force
# Clone icons, shortcuts and the sign-in link handler are rebuilt for this version.
Start-Process $exe -ArgumentList '--refresh' -Wait -WindowStyle Hidden

$startDir = Join-Path ([Environment]::GetFolderPath('Programs')) 'AgentDock'
New-Item -ItemType Directory -Force $startDir | Out-Null
$shell = New-Object -ComObject WScript.Shell
$s = $shell.CreateShortcut((Join-Path $startDir 'AgentDock.lnk'))
$s.TargetPath = $exe; $s.WorkingDirectory = $appDir; $s.IconLocation = "$exe,0"
$s.Description = 'Run several signed-in copies of your AI apps'
$s.Save()

Write-Host "Installed: $exe"
Write-Host "Start menu: AgentDock"
if (-not $NoLaunch) { Start-Process $exe -ArgumentList '--background' }
