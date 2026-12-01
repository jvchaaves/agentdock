# Removes the AgentDock app, its shortcuts, the sign-in link handler and the start-with-Windows
# entry. Clone data (logins, chats) is kept unless -DeleteClones.
# Like install.ps1, it re-runs itself through Explorer when started inside a Store app sandbox,
# otherwise it would only clean that sandbox's private copy.
param([switch] $DeleteClones, [switch] $Staged)
. (Join-Path $PSScriptRoot 'outside.ps1')

if (-not $Staged -and (Test-InsidePackage)) {
    Invoke-Outside $MyInvocation.MyCommand.Path $(if ($DeleteClones) { '-DeleteClones' } else { '' }) @()
    return
}

$root = Join-Path $env:LOCALAPPDATA 'AgentDock'
$exe = Join-Path $root 'app\AgentDock.exe'
$startDir = Join-Path ([Environment]::GetFolderPath('Programs')) 'AgentDock'
$desktop = [Environment]::GetFolderPath('DesktopDirectory')

# Stop the tray app and clone watchers (the clones themselves keep running).
Get-CimInstance Win32_Process -Filter "Name='AgentDock.exe'" -ErrorAction SilentlyContinue |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

# Desktop shortcuts that point at our exe
$shell = New-Object -ComObject WScript.Shell
Get-ChildItem $desktop -Filter *.lnk -ErrorAction SilentlyContinue | ForEach-Object {
    if ($shell.CreateShortcut($_.FullName).TargetPath -like "*\AgentDock\app\AgentDock.exe") { Remove-Item $_.FullName -Force }
}
Remove-Item $startDir -Recurse -Force -ErrorAction SilentlyContinue

# Sign-in link handler (claude://, codex://, ...) and start-with-Windows entry.
# Windows forgets a default ("Always") that points at a handler that no longer exists.
Get-ChildItem 'HKCU:\Software\Classes' -ErrorAction SilentlyContinue |
    Where-Object { $_.PSChildName -like 'AgentDock.Link*' } | ForEach-Object { Remove-Item $_.PSPath -Recurse -Force -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\AgentDock' -Recurse -Force -ErrorAction SilentlyContinue
$ra = Get-Item 'HKCU:\Software\RegisteredApplications' -ErrorAction SilentlyContinue
if ($ra) { $ra.GetValueNames() | Where-Object { $_ -like 'AgentDock*' } | ForEach-Object { Remove-ItemProperty $ra.PSPath -Name $_ -ErrorAction SilentlyContinue } }
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'AgentDock' -ErrorAction SilentlyContinue

Remove-Item (Join-Path $root 'app') -Recurse -Force -ErrorAction SilentlyContinue
if ($DeleteClones) {
    Remove-Item (Join-Path $root 'Clones') -Recurse -Force -ErrorAction SilentlyContinue
    # Store apps (Claude, ChatGPT) keep part of a clone's data in their own virtualized copy.
    Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Packages') -Directory -ErrorAction SilentlyContinue | ForEach-Object {
        Remove-Item (Join-Path $_.FullName 'LocalCache\Local\AgentDock') -Recurse -Force -ErrorAction SilentlyContinue
    }
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $env:USERPROFILE '.agentdock\icons') -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host 'Removed AgentDock and all clone data.'
} else {
    Write-Host "Removed AgentDock. Clone data kept in $root\Clones"
}
