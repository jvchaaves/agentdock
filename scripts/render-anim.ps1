# Renders docs/anim/how-it-works.html into docs/img/how-it-works.gif (for the README).
# Each frame is captured by headless Microsoft Edge at ?t=<seconds>; ffmpeg builds the GIF.
#   -Fps 10 -Seconds 25      frame rate and loop length (must match T in the HTML)
#   -At 2.5,5,8              only capture these moments to frames\ (quick check, no GIF)
param([int] $Fps = 10, [double] $Seconds = 25, [double[]] $At)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$html = (Resolve-Path (Join-Path $repo 'docs\anim\how-it-works.html')).Path
$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Microsoft Edge not found.' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('agentdock-anim-' + [Guid]::NewGuid().ToString('N'))
$frames = Join-Path $work 'frames'; New-Item -ItemType Directory -Force $frames | Out-Null
$profile = Join-Path $work 'edge'

function Capture([double] $t, [string] $out) {
    $url = 'file:///' + ($html -replace '\\', '/') + '?t=' + $t.ToString([Globalization.CultureInfo]::InvariantCulture)
    Start-Process $edge -Wait -WindowStyle Hidden -ArgumentList @('--headless=new', '--disable-gpu', '--hide-scrollbars', "--user-data-dir=`"$profile`"",
        '--window-size=960,540', '--force-device-scale-factor=1', "--screenshot=`"$out`"", "`"$url`"")
}

if ($At) {
    $dir = Join-Path $repo 'docs\anim\frames'; New-Item -ItemType Directory -Force $dir | Out-Null
    foreach ($t in $At) { Capture $t (Join-Path $dir ("t" + $t.ToString("00.00", [Globalization.CultureInfo]::InvariantCulture) + ".png")) }
    Write-Host "Frames in $dir"
    return
}

$n = [int]($Fps * $Seconds)
for ($i = 0; $i -lt $n; $i++) {
    Capture ($i / $Fps) (Join-Path $frames ("f{0:0000}.png" -f $i))
    if ($i % 24 -eq 0) { Write-Host "frame $i / $n" }
}
$gif = Join-Path $repo 'docs\img\how-it-works.gif'
$palette = Join-Path $work 'palette.png'
& ffmpeg -y -loglevel error -framerate $Fps -i (Join-Path $frames 'f%04d.png') -vf 'scale=800:-1:flags=lanczos,palettegen=stats_mode=diff' $palette
& ffmpeg -y -loglevel error -framerate $Fps -i (Join-Path $frames 'f%04d.png') -i $palette -lavfi 'scale=800:-1:flags=lanczos [x]; [x][1:v] paletteuse=dither=sierra2_4a:diff_mode=rectangle' -loop 0 $gif
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ("GIF: {0} ({1:N0} KB)" -f $gif, ((Get-Item $gif).Length / 1KB))
