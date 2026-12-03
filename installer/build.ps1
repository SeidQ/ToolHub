# Builds installer\ToolhubSetup.exe with the C# compiler that ships with Windows (no SDK needed).
# bootstrap.ps1 is embedded in the exe, so rebuild after every change to bootstrap.ps1.
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $PSScriptRoot 'ToolhubSetup.exe'
& $csc /nologo /target:winexe /codepage:65001 /platform:anycpu "/out:$out" `
    "/win32manifest:$PSScriptRoot\app.manifest" `
    "/resource:$root\bootstrap.ps1,bootstrap.ps1" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    "$PSScriptRoot\ToolhubSetup.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)" }
Write-Host "Built: $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
