# ToolHub bootstrap: installs Git and Python 3.11+ for the CURRENT USER (no admin rights), clones the repo and runs setup.bat.
# Node.js is handled later by setup.bat (scripts\setup_teams.py downloads a portable copy when needed).
# Safe to run again: anything already installed is detected and skipped.
#
#   Easiest:            run ToolHubSetup.exe (repo root); it embeds this script.
#   Fresh PC (no git):  download the repo ZIP, run installer\bootstrap.bat
#   Inside the repo:    setup.bat calls this script itself when Python is missing.
#
# Switches: -CheckOnly (only report what is installed), -PrereqsOnly (install Git/Python, no clone, no setup.bat)
# -Action (used by ToolHubSetup.exe on an existing checkout):
#   Install (default)  full install / repair
#   Status             compare with origin/main and print machine-readable "@@KEY=value" lines, changes nothing
#   Update             git pull --ff-only, then setup.bat
#   Fix                like Update, but first stashes local changes, switches to main and removes .no-autoupdate
#   SignIn             git fetch with the Git Credential Manager allowed to open the GitHub sign-in (private repo)
# Status never opens a sign-in window (GCM_INTERACTIVE=never): it reports STATE=auth instead.
param(
    [string]$RepoUrl = 'https://github.com/SeidQ/ToolHub.git',
    [string]$Dir = '',
    [ValidateSet('Install', 'Status', 'Update', 'Fix', 'SignIn')][string]$Action = 'Install',
    [switch]$PrereqsOnly,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}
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

# ---------- repo actions (Status / Update / Fix) ----------
function Get-DefaultDir {
    $d = Join-Path $env:USERPROFILE 'Projects\toolhub'
    if ($d -match '\s') { $d = Join-Path $env:SystemDrive 'toolhub' }   # OCM agent needs a path without spaces
    return $d
}

function Kv([string]$k, $v) { Write-Output "@@$k=$v" }

function Test-Proxy {
    try {
        $c = New-Object Net.Sockets.TcpClient
        $ok = $c.ConnectAsync('10.0.139.95', 8080).Wait(1000)
        $c.Close()
        return $ok
    } catch { return $false }
}

# Local git call in the repo; output lines are returned, errors are ignored (check $LASTEXITCODE).
function G {
    $ErrorActionPreference = 'Continue'
    & (Get-GitExe) -C $script:RepoDir @args 2>$null
}

# GitHub refused us (private repo, no sign-in or no access) as opposed to a network problem.
function Test-AuthError([string]$text) {
    return $text -match 'Authentication failed|Repository not found|could not read Username|terminal prompts disabled|Invalid username or password|returned error: 40[13]|Permission denied|denied to'
}

# Network git call. Direct first, then through the corporate proxy (Windows login) when it answers.
function Invoke-GitNet([string[]]$gitArgs) {
    $ErrorActionPreference = 'Continue'
    $git = Get-GitExe
    $out = & $git -C $script:RepoDir -c http.lowSpeedLimit=1000 -c http.lowSpeedTime=20 @gitArgs 2>&1
    $script:GitOut = ($out | Out-String).Trim()
    if ($LASTEXITCODE -eq 0) { return $true }
    if (Test-Proxy) {
        $out = & $git -C $script:RepoDir -c http.proxy=http://:@10.0.139.95:8080 -c http.proxyAuthMethod=ntlm -c http.lowSpeedLimit=1000 -c http.lowSpeedTime=20 @gitArgs 2>&1
        $script:GitOut = ($out | Out-String).Trim()
        return ($LASTEXITCODE -eq 0)
    }
    return $false
}

function First($x) { return (@($x) | Select-Object -First 1) }

# Untracked, not ignored files that exist in origin/main but not in HEAD: git pull refuses to overwrite them.
function Get-UntrackedCollisions {
    $untracked = @(G -c core.quotepath=off ls-files --others --exclude-standard)
    if ($untracked.Count -eq 0) { return @() }
    $remote = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($f in @(G -c core.quotepath=off ls-tree -r --name-only origin/main)) { [void]$remote.Add($f) }
    return @($untracked | Where-Object { $remote.Contains($_) })
}

function Get-RepoStatus {
    if (-not (Test-Path (Join-Path $script:RepoDir '.git'))) { Kv 'STATE' 'missing'; return }
    $online = Invoke-GitNet @('fetch', 'origin', '--quiet')
    $branch  = First (G rev-parse --abbrev-ref HEAD)
    $local   = First (G rev-parse --short HEAD)
    $remote  = First (G rev-parse --short origin/main)
    $behind  = [int](First (G rev-list --count HEAD..origin/main))
    $ahead   = [int](First (G rev-list --count origin/main..HEAD))
    $date    = First (G log -1 '--format=%cd' '--date=format:%d.%m.%Y %H:%M' origin/main)
    $subject = First (G log -1 '--format=%s' origin/main)
    Kv 'BRANCH' $branch; Kv 'LOCAL' $local; Kv 'REMOTE' $remote; Kv 'BEHIND' $behind
    Kv 'DATE' $date; Kv 'SUBJECT' $subject
    $pin = Test-Path (Join-Path $script:RepoDir '.no-autoupdate')
    if ($pin) { Kv 'PIN' 1 }
    if (-not $online) {
        if (Test-AuthError $script:GitOut) { Kv 'STATE' 'auth' } else { Kv 'STATE' 'offline' }
        return
    }
    if ($behind -eq 0 -and $branch -eq 'main') { Kv 'STATE' 'uptodate'; return }

    $reasons = @()
    if ($branch -ne 'main') { $reasons += 'branch' }
    # only local edits that collide with incoming changes block a pull
    $dirty = @(G status --porcelain --untracked-files=no | ForEach-Object { $_.Substring(3).Trim('"') })
    $incoming = @(G diff --name-only HEAD origin/main)
    $overlap = @($dirty | Where-Object { $incoming -contains $_ })
    if ($overlap.Count -gt 0) { $reasons += 'dirty'; $overlap | ForEach-Object { Kv 'FILE' $_ } }
    # a personal (untracked) file with the same path as a file that arrives with the update also blocks a pull
    $clash = @(Get-UntrackedCollisions)
    if ($clash.Count -gt 0) { $reasons += 'untracked'; $clash | ForEach-Object { Kv 'UFILE' $_ } }
    if ($ahead -gt 0 -and $behind -gt 0 -and $branch -eq 'main') { $reasons += 'diverged' }
    if ($pin -and $behind -gt 0) { $reasons += 'pin' }
    $reasons | ForEach-Object { Kv 'REASON' $_ }
    if ($reasons.Count -gt 0) { Kv 'STATE' 'blocked' } else { Kv 'STATE' 'behind' }
}

function Invoke-RepoUpdate([bool]$Fix) {
    Step 'Fetching changes'
    if (-not (Invoke-GitNet @('fetch', 'origin'))) {
        if (Test-AuthError $script:GitOut) { throw "GitHub sign-in needed or no access to the repository.`n$script:GitOut" }
        throw "Cannot reach GitHub (check VPN / internet).`n$script:GitOut"
    }
    if ($Fix) {
        $dirty = @(G status --porcelain --untracked-files=no)
        if ($dirty.Count -gt 0) {
            Say 'Local changes -> git stash'
            $null = G stash push -m "ToolHub auto-stash $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
            if ($LASTEXITCODE -ne 0) { throw 'git stash failed' }
            Kv 'STASHED' 1
        }
        # personal files in the way of incoming files are moved (never deleted) to local\_moved\<time>\
        $clash = @(Get-UntrackedCollisions)
        if ($clash.Count -gt 0) {
            $dest = Join-Path $script:RepoDir ("local\_moved\" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
            foreach ($f in $clash) {
                $src = Join-Path $script:RepoDir ($f -replace '/', '\')
                $to = Join-Path $dest ($f -replace '/', '\')
                New-Item -ItemType Directory -Force -Path (Split-Path $to) | Out-Null
                Move-Item -LiteralPath $src -Destination $to -Force
                Say "Moved personal file $f -> $to"
                Kv 'MOVED' $f
            }
            Kv 'MOVEDTO' $dest
        }
        if ((First (G rev-parse --abbrev-ref HEAD)) -ne 'main') {
            Say 'Switching to main'
            $null = G checkout main
            if ($LASTEXITCODE -ne 0) { throw 'git checkout main failed' }
        }
        $pinFile = Join-Path $script:RepoDir '.no-autoupdate'
        if (Test-Path $pinFile) { Remove-Item $pinFile -Force; Say 'Removed .no-autoupdate' }
    }
    Step 'Updating'
    if (-not (Invoke-GitNet @('pull', '--ff-only'))) { throw "git pull failed:`n$script:GitOut" }
    Kv 'NEW' (First (G rev-parse --short HEAD))
    Step 'Running setup.bat'
    $env:PYTHONUTF8 = '1'; $env:PYTHONIOENCODING = 'utf-8'
    Push-Location $script:RepoDir
    try { & cmd.exe /c 'setup.bat' } finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw "setup.bat failed (exit $LASTEXITCODE)" }
}

if ($Action -ne 'Install') {
    $script:RepoDir = if ($Dir) { $Dir } else { Get-DefaultDir }
    if (-not (Get-GitExe)) { Update-SessionPath }
    if (-not (Get-GitExe)) { throw 'Git not found. Run the full install first.' }
    $env:GIT_TERMINAL_PROMPT = '0'   # never wait for a typed password (no console here)
    if ($Action -eq 'Status') {
        $env:GCM_INTERACTIVE = 'never'   # a status check must not open a sign-in window
        Get-RepoStatus
    }
    elseif ($Action -eq 'SignIn') {
        $env:GCM_INTERACTIVE = 'auto'
        Step 'Signing in to GitHub (a browser window opens)'
        if (Invoke-GitNet @('fetch', 'origin')) { Kv 'SIGNIN' 'ok' }
        else {
            Kv 'SIGNIN' $(if (Test-AuthError $script:GitOut) { 'denied' } else { 'offline' })
            Say $script:GitOut
        }
    }
    elseif ($Action -eq 'Update') { Invoke-RepoUpdate $false }
    else { Invoke-RepoUpdate $true }
    return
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
$here = Split-Path $PSScriptRoot -Parent   # this script lives in <repo>\installer
if ($here -and (Test-Path (Join-Path $here 'setup.bat')) -and (Test-Path (Join-Path $here '.git'))) { $repo = $here }
if (-not $repo) {
    if (-not $Dir) { $Dir = Get-DefaultDir }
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
$env:PYTHONUTF8 = '1'; $env:PYTHONIOENCODING = 'utf-8'   # also for an old setup.bat that does not set them
Push-Location $repo
try { & cmd.exe /c 'setup.bat' } finally { Pop-Location }
if ($LASTEXITCODE -ne 0) { throw "setup.bat failed (exit $LASTEXITCODE)" }
