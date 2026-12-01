# Shared by install.ps1 and uninstall.ps1 (dot-sourced).
#
# A terminal opened from a Microsoft Store (MSIX) app — e.g. the Claude desktop app — can have
# its AppData and HKCU writes redirected into that app's private sandbox. An install done there
# exists only for that app: Explorer, the taskbar and browsers never see it. These helpers detect
# that and re-run the script through Explorer, which starts it as a normal desktop process.

function Test-InsidePackage {
    # Child processes of a Store app may have no package identity of their own and still be
    # redirected, so test it directly: write a marker and see where it lands.
    $name = 'AgentDock\.sandbox-probe-' + [Guid]::NewGuid().ToString('N')
    $probe = Join-Path $env:LOCALAPPDATA $name
    try {
        New-Item -ItemType Directory -Force (Split-Path $probe) | Out-Null
        Set-Content $probe 'probe'
        $redirected = @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Packages') -Directory -ErrorAction SilentlyContinue |
            Where-Object { Test-Path (Join-Path $_.FullName ("LocalCache\Local\" + $name)) }).Count -gt 0
        Remove-Item $probe -Force -ErrorAction SilentlyContinue
        return $redirected
    } catch { return $false }
}

<#
  Copies $Script (+ this helper + $Files) to %USERPROFILE%\.agentdock\setup — outside AppData,
  so it isn't redirected — writes a .cmd next to it and starts that through Explorer.
  Waits for it and prints its log. $Arguments are passed to the script plus -Staged.
#>
function Invoke-Outside([string] $Script, [string] $Arguments, [string[]] $Files) {
    $stage = Join-Path $env:USERPROFILE '.agentdock\setup'
    New-Item -ItemType Directory -Force $stage | Out-Null
    $leaf = Split-Path $Script -Leaf
    $base = [IO.Path]::GetFileNameWithoutExtension($leaf)
    Copy-Item $Script (Join-Path $stage $leaf) -Force
    Copy-Item (Join-Path (Split-Path $Script) 'outside.ps1') (Join-Path $stage 'outside.ps1') -Force
    foreach ($f in $Files) { if ($f -and (Test-Path $f)) { Copy-Item $f (Join-Path $stage (Split-Path $f -Leaf)) -Force } }
    $done = Join-Path $stage "$base.done"; $log = Join-Path $stage "$base.log"
    Remove-Item $done, $log -ErrorAction SilentlyContinue
    $cmd = "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"%~dp0$leaf`" -Staged $Arguments > `"%~dp0$base.log`" 2>&1`r`necho done> `"%~dp0$base.done`""
    $cmdPath = Join-Path $stage "$base.cmd"
    Set-Content $cmdPath $cmd -Encoding ASCII
    Write-Host "Running inside a Store app sandbox: running $leaf through Explorer so Windows sees the change..."
    Start-Process explorer.exe $cmdPath
    for ($i = 0; $i -lt 180 -and -not (Test-Path $done); $i++) { Start-Sleep -Milliseconds 500 }
    if (Test-Path $done) { Get-Content $log -ErrorAction SilentlyContinue }
    else { Write-Warning "It didn't finish yet. Double-click $cmdPath to run it yourself." }
}
