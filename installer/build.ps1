# Builds ToolHubSetup.exe (repo root) with the C# compiler that ships with Windows (no SDK needed).
# installer\bootstrap.ps1 is embedded in the exe, so rebuild after every change to bootstrap.ps1.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'ToolHubSetup.exe'
$icoPath = Join-Path $PSScriptRoot 'app.ico'

# --- app icon: blue gradient rounded square with "TH" (single 256x256 PNG-compressed entry) ---
$size = 256
$bmp = New-Object System.Drawing.Bitmap $size, $size
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$g.TextRenderingHint = 'AntiAliasGridFit'
$g.Clear([System.Drawing.Color]::Transparent)
$r = New-Object System.Drawing.Rectangle 8, 8, ($size - 16), ($size - 16)
$d = 72
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$path.AddArc($r.X, $r.Y, $d, $d, 180, 90)
$path.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
$path.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
$path.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
$path.CloseFigure()
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, ([System.Drawing.Color]::FromArgb(15, 23, 42)), ([System.Drawing.Color]::FromArgb(37, 99, 235)), 45
$g.FillPath($brush, $path)
$font = New-Object System.Drawing.Font 'Segoe UI Semibold', 112, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
$fmt = New-Object System.Drawing.StringFormat
$fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
$g.DrawString('TH', $font, [System.Drawing.Brushes]::White, (New-Object System.Drawing.RectangleF 0, 6, $size, $size), $fmt)
$g.Dispose()
$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()
$fs = [System.IO.File]::Create($icoPath)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1)            # ICONDIR: reserved, type=icon, count=1
$w.Write([byte]0); $w.Write([byte]0); $w.Write([byte]0); $w.Write([byte]0) # 256x256, no palette
$w.Write([uint16]1); $w.Write([uint16]32)                                  # planes, bit depth
$w.Write([uint32]$png.Length); $w.Write([uint32]22)                        # data size, data offset
$w.Write($png)
$w.Close(); $fs.Close()

& $csc /nologo /target:winexe /codepage:65001 /platform:anycpu "/out:$out" `
    "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$icoPath" `
    "/resource:$PSScriptRoot\bootstrap.ps1,bootstrap.ps1" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    "$PSScriptRoot\ToolHubSetup.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)" }
Write-Host "Built: $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
