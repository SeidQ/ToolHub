# toolhub bootstrap: installs Git and Python 3.11+ for the CURRENT USER (no admin rights), clones the repo and runs setup.bat.
# Node.js is handled later by setup.bat (scripts\setup_teams.py downloads a portable copy when needed).
# Safe to run again: anything already installed is detected and skipped.
#
#   Fresh PC (no git):  put bootstrap.bat + bootstrap.ps1 in one folder and run bootstrap.bat
#   Inside the repo:    setup.bat calls this script itself when Python is missing.
#
# Switches: -CheckOnly (only report what is installed), -PrereqsOnly (install Git/Python, no clone, no setup.bat)
param(
    [string]$RepoUrl = 'https://github.com/SeidQ/toolhub.git',
    [string]$Dir = '',
    [switch]$PrereqsOnly,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch {}
try { [Net.WebRequest]::DefaultWebProxy.Credentials = [Net.CredentialCache]::DefaultCredentials } catch {}

$GitDir      = Join-Path $env:USERPROFILE 'tools\git'
$PyVersion   = '3.12.10'   # last 3.12 release that ships a Windows installer
$PyUrl       = "https://www.python.org/ftp/python/$PyVersion/python-$PyVersion-amd64.exe"
$PyMin       = [version]'3.11'
$GitFallback = 'https://github.com/git-for-windows/git/releases/download/v2.47.1.windows.1/PortableGit-2.47.1-64-bit.7z.exe'

function Say($m)  { Write-Host $m }
function Step($m) { Write-Host ''; Write-Host "== $m" -ForegroundColor Cyan }

function Update-SessionPath {
    $m = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $u = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = (@($m, $u) | Where-Object { $_ }) -join ';'
}

function Add-UserPath([string]$p) {
    $u = [Environment]::GetEnvironmentVariable('Path', 'User')
    $parts = @(); if ($u) { $parts = $u.Split(';') | Where-Object { $_ } }
    if ($parts -notcontains $p) {
        [Environment]::SetEnvironmentVariable('Path', (($parts + $p) -join ';'), 'User')
    }
    if (($env:Path.Split(';')) -notcontains $p) { $env:Path = "$p;$env:Path" }
}

function Get-Download([string]$url, [string]$out) {
    for ($i = 1; $i -le 3; $i++) {
        try { Invoke-WebRequest -Uri $url -OutFile $out -UseBasicParsing; return }
        catch { if ($i -eq 3) { throw "Download failed: $url`n$($_.Exception.Message)" }; Start-Sleep -Seconds 3 }
    }
}

# ---------- Git ----------
function Get-GitExe {
    $c = Get-Command git -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    $p = Join-Path $GitDir 'cmd\git.exe'
    if (Test-Path $p) { return $p }
    return $null
}

function Install-Git {
    Step 'Installing portable Git (current user, no admin)'
    $url = $null
    try {
        $rel = Invoke-RestMethod 'https://api.github.com/repos/git-for-windows/git/releases/latest' -UseBasicParsing
        $a = $rel.assets | Where-Object { $_.name -match '^PortableGit-.*-64-bit\.7z\.exe$' } | Select-Object -First 1
        if ($a) { $url = $a.browser_download_url }
    } catch { Say "GitHub API not reachable, using pinned version." }
    if (-not $url) { $url = $GitFallback }
    $exe = Join-Path $env:TEMP 'PortableGit.7z.exe'
    Say "Downloading $url"
    Get-Download $url $exe
    New-Item -ItemType Directory -Force -Path $GitDir | Out-Null
    $p = Start-Process -FilePath $exe -ArgumentList @("-o`"$GitDir`"", '-y') -Wait -PassThru
    Remove-Item $exe -Force -ErrorAction SilentlyContinue
    if (-not (Test-Path (Join-Path $GitDir 'cmd\git.exe'))) { throw "Git extraction failed (exit $($p.ExitCode))." }
    Add-UserPath (Join-Path $GitDir 'cmd')
    Say "Git installed: $GitDir"
}

# ---------- Python ----------
function Test-Py([string]$exe, [string[]]$pyArgs) {
    try {
        $out = & $exe @pyArgs -c "import sys;print('%d.%d' % sys.version_info[:2])" 2>$null
        if ($LASTEXITCODE -eq 0 -and $out -match '^\d+\.\d+$') {
            if ([version]$out -ge $PyMin) { return [string]$out }
        }
    } catch {}
    return $null
}

function Find-Python {
    $user = Join-Path $env:LOCALAPPDATA 'Programs\Python'
    $cands = @()
    $py = Get-Command py -ErrorAction SilentlyContinue
    if ($py) { $cands += , @($py.Source, @('-3')) }
    foreach ($c in @(Get-Command python -All -ErrorAction SilentlyContinue)) {
        if ($c.Source -notmatch 'WindowsApps') { $cands += , @($c.Source, @()) }   # skip the Microsoft Store stub
    }
    if (Test-Path $user) {
        Get-ChildItem $user -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending | ForEach-Object {
            $e = Join-Path $_.FullName 'python.exe'
            if (Test-Path $e) { $cands += , @($e, @()) }
        }
    }
    foreach ($c in $cands) {
        $v = Test-Py $c[0] $c[1]
        if ($v) { return [pscustomobject]@{ Exe = $c[0]; Version = $v } }
    }
    return $null
}

function Install-Python {
    Step "Installing Python $PyVersion (current user, no admin)"
    $exe = Join-Path $env:TEMP "python-$PyVersion-amd64.exe"
    Say "Downloading $PyUrl"
    Get-Download $PyUrl $exe
    $pyArgs = @('/quiet', 'InstallAllUsers=0', 'PrependPath=1', 'Include_launcher=0', 'Include_test=0', 'Include_doc=0', 'Shortcuts=0', 'AssociateFiles=0')
    $p = Start-Process -FilePath $exe -ArgumentList $pyArgs -Wait -PassThru
    Remove-Item $exe -Force -ErrorAction SilentlyContinue
    if ($p.ExitCode -ne 0) { throw "Python installer failed (exit $($p.ExitCode))." }
    Update-SessionPath
    $found = Find-Python
    if (-not $found) { throw 'Python was installed but cannot be found. Close this window and run the script again.' }
    Say "Python installed: $($found.Exe) ($($found.Version))"
}

# ---------- main ----------
Step 'Checking prerequisites'
Update-SessionPath
$git = Get-GitExe
$pyf = Find-Python
if ($git) { Say "Git:    $git" } else { Say 'Git:    missing' }
if ($pyf) { Say "Python: $($pyf.Exe) ($($pyf.Version))" } else { Say "Python: missing (need $PyMin or newer)" }
Say 'Node.js: installed later by setup.bat (portable, only if you have no Node 20+)'
if ($CheckOnly) { return }

if (-not $git) { Install-Git; $git = Get-GitExe }
if (-not $pyf) { Install-Python }
if ($PrereqsOnly) { Say ''; Say 'Prerequisites are ready.'; return }

# Find or create the repo folder
$repo = $null
# Only a real git checkout counts. A downloaded ZIP has no .git (auto-update would not work), so it is cloned properly below.
if ((Test-Path (Join-Path $PSScriptRoot 'setup.bat')) -and (Test-Path (Join-Path $PSScriptRoot '.git'))) { $repo = $PSScriptRoot }
if (-not $repo) {
    if (-not $Dir) {
        $Dir = Join-Path $env:USERPROFILE 'Projects\toolhub'
        if ($Dir -match '\s') { $Dir = Join-Path $env:SystemDrive 'toolhub' }   # OCM agent needs a path without spaces
    }
    if (Test-Path (Join-Path $Dir '.git')) {
        Step "Repo already cloned: $Dir"
    } else {
        Step "Cloning $RepoUrl -> $Dir (GitHub sign-in may open in the browser)"
        New-Item -ItemType Directory -Force -Path (Split-Path $Dir) | Out-Null
        & $git clone $RepoUrl $Dir
        if ($LASTEXITCODE -ne 0) {
            Say 'Retrying through the corporate proxy ...'
            & $git -c http.proxy=http://:@10.0.139.95:8080 -c http.proxyAuthMethod=ntlm clone $RepoUrl $Dir
        }
        if ($LASTEXITCODE -ne 0) { throw 'git clone failed. Check VPN and that you have access to the private repo.' }
    }
    $repo = $Dir
}
if ($repo -match '\s') { Write-Warning "Repo path contains spaces: $repo (OCM agent may not work). Prefer a path without spaces." }

Step "Running setup.bat in $repo"
Push-Location $repo
try { & cmd.exe /c 'setup.bat' } finally { Pop-Location }
if ($LASTEXITCODE -ne 0) { throw "setup.bat failed (exit $LASTEXITCODE)" }
