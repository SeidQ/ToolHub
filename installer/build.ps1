# Builds ToolHubSetup.exe (repo root) with the C# compiler that ships with Windows (no SDK needed).
# installer\bootstrap.ps1 is embedded in the exe, so rebuild after every change to bootstrap.ps1.
# The app icon (installer\app.ico) is drawn by the exe itself (--write-icon), the same mark as in its header:
# pass 1 builds without an icon, writes app.ico, pass 2 builds the final exe with it.
$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found: $csc" }
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'ToolHubSetup.exe'
$icoPath = Join-Path $PSScriptRoot 'app.ico'
$tmpExe = Join-Path $env:TEMP 'ToolHubSetup.iconpass.exe'

function Invoke-Csc([string]$target, [string[]]$extra) {
    & $csc /nologo /target:winexe /codepage:65001 /platform:anycpu "/out:$target" `
        "/win32manifest:$PSScriptRoot\app.manifest" @extra `
        "/resource:$PSScriptRoot\bootstrap.ps1,bootstrap.ps1" `
        /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
        "$PSScriptRoot\ToolHubSetup.cs"
    if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)" }
}

Invoke-Csc $tmpExe @()
$p = Start-Process $tmpExe -ArgumentList "--write-icon=$icoPath" -Wait -PassThru
if ($p.ExitCode -ne 0 -or -not (Test-Path $icoPath)) { throw 'Icon pass failed' }
Remove-Item $tmpExe -Force -ErrorAction SilentlyContinue

Invoke-Csc $out @("/win32icon:$icoPath")
Write-Host "Built: $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
