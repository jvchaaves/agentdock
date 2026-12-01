# Builds dist\LotsOfAgents.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No Visual Studio, .NET SDK or NuGet needed.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw ".NET Framework 4 compiler not found ($csc)." }

$ico = Join-Path $repo 'assets\app.ico'
if (-not (Test-Path $ico)) {
    # Draw the app icon: three overlapping tinted tiles (= several clones of one app).
    Add-Type -AssemblyName System.Drawing
    New-Item -ItemType Directory -Force (Split-Path $ico) | Out-Null
    $sizes = 256, 64, 48, 32, 16
    $pngs = foreach ($s in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap $s, $s
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $tile = $s * 0.58; $step = $s * 0.18; $r = $tile * 0.24
        $colors = '#BF5AF2', '#34C759', '#5B8DEF'
        for ($i = 0; $i -lt 3; $i++) {
            $x = $s * 0.04 + $i * $step; $y = $s * 0.04 + $i * $step
            $p = New-Object System.Drawing.Drawing2D.GraphicsPath
            $p.AddArc($x, $y, 2*$r, 2*$r, 180, 90); $p.AddArc($x+$tile-2*$r, $y, 2*$r, 2*$r, 270, 90)
            $p.AddArc($x+$tile-2*$r, $y+$tile-2*$r, 2*$r, 2*$r, 0, 90); $p.AddArc($x, $y+$tile-2*$r, 2*$r, 2*$r, 90, 90)
            $p.CloseFigure()
            $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($colors[$i]))), $p)
            $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([Math]::Max(1, $s * 0.025))), $p)
        }
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        , $ms.ToArray()
    }
    $fs = [IO.File]::Create($ico); $w = New-Object IO.BinaryWriter $fs
    $w.Write([int16]0); $w.Write([int16]1); $w.Write([int16]$sizes.Count)
    $off = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $d = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
        $w.Write([byte]$d); $w.Write([byte]$d); $w.Write([byte]0); $w.Write([byte]0)
        $w.Write([int16]1); $w.Write([int16]32); $w.Write([int]$pngs[$i].Length); $w.Write([int]$off)
        $off += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $w.Write([byte[]]$p) }
    $w.Close()
}

$dist = Join-Path $repo 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$out  = Join-Path $dist 'AgentDock.exe'
# A running clone watcher may hold the previous build; Windows allows renaming it out of the way.
if (Test-Path $out) { try { Remove-Item $out -Force -ErrorAction Stop } catch { Rename-Item $out ("AgentDock.old-{0}.exe" -f [DateTime]::Now.Ticks) } }
$src  = Get-ChildItem (Join-Path $repo 'src') -Filter *.cs | ForEach-Object FullName

# WPF (ships with .NET Framework 4.x) for the onboarding, picker and animations
$fw  = Split-Path $csc
$wpf = Join-Path $fw 'WPF'
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Management.dll','System.Xaml.dll') | ForEach-Object { "/r:$_" }
$refs += @('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll') | ForEach-Object { "/r:" + (Join-Path $wpf $_) }

# mascot art compiled in as resources (AgentDock.<file>)
$imgDir = Join-Path $repo 'assets\mascot'   # full-resolution art (docs\img holds smaller web copies)
$res = @('face-blue','face-green','face-purple','spy-wave','spy-think','spy-celebrate','spy-walk','spy-icon') | ForEach-Object { "/resource:" + (Join-Path $imgDir "$_.png") + ",AgentDock.$_.png" }
$logoDir = Join-Path $repo 'assets\logos'
$res += @('vscode','kiro','trae','gemini','perplexity','antigravity','devin') | ForEach-Object { "/resource:" + (Join-Path $logoDir "$_.png") + ",AgentDock.logo-$_.png" }

& $csc /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu "/out:$out" "/win32icon:$ico" $refs $res $src
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
Write-Host "Built $out"
