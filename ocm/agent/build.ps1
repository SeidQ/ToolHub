# Builds ocm/agent/ocm-agent.jar (Java 6 bytecode; OCM runs on JRE 6). No admin rights needed.
# JDK lookup: $env:OCM_JDK, $env:JAVA_HOME, <repo>\tools\jdk8 (portable Temurin 8 downloaded here if missing).
# The built jar is committed, so teammates only need this when ocm/agent/src changes.
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
$a = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $a)
$log = Join-Path $a 'build.log'
"build $(Get-Date)" | Out-File $log -Encoding utf8

function Find-Jdk {
  foreach ($h in @($env:OCM_JDK, $env:JAVA_HOME)) {
    if ($h -and (Test-Path (Join-Path $h 'bin\javac.exe'))) { return $h }
  }
  $local = Join-Path $root 'tools\jdk8'
  if (Test-Path $local) {
    $d = Get-ChildItem $local -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'bin\javac.exe') } | Select-Object -First 1
    if ($d) { return $d.FullName }
  }
  return $null
}

$jdk = Find-Jdk
if (-not $jdk) {
  "JDK not found, downloading portable Temurin 8 to tools\jdk8 (turn VPN off if the download fails)" | Tee-Object -FilePath $log -Append
  New-Item -ItemType Directory -Force (Join-Path $root 'tools') | Out-Null
  $zip = Join-Path $root 'tools\jdk8.zip'
  curl.exe -sS -L -m 900 -o $zip 'https://api.adoptium.net/v3/binary/latest/8/ga/windows/x64/jdk/hotspot/normal/eclipse' 2>&1 | Out-File $log -Append -Encoding utf8
  if (-not (Test-Path $zip) -or (Get-Item $zip).Length -lt 10MB) { "ERROR: JDK download failed" | Tee-Object -FilePath $log -Append; exit 1 }
  Expand-Archive $zip (Join-Path $root 'tools\jdk8') -Force
  Remove-Item $zip -Force
  $jdk = Find-Jdk
}
if (-not $jdk) { "ERROR: no javac" | Tee-Object -FilePath $log -Append; exit 1 }
"jdk: $jdk" | Out-File $log -Append -Encoding utf8

$classes = Join-Path $a 'classes'
if (Test-Path $classes) { Remove-Item $classes -Recurse -Force }
New-Item -ItemType Directory $classes | Out-Null
$srcs = Get-ChildItem (Join-Path $a 'src') -Recurse -Filter *.java | ForEach-Object FullName
$opts = @('-source', '1.6', '-target', '1.6', '-encoding', 'UTF-8', '-Xlint:-options', '-d', $classes)
$rt = 'C:\Program Files (x86)\Java\jre6\lib\rt.jar'
if (Test-Path $rt) { $opts += @('-bootclasspath', $rt) }  # compile against the real JRE 6 API
& (Join-Path $jdk 'bin\javac.exe') @opts $srcs 2>&1 | Out-File $log -Append -Encoding utf8
"javac exit: $LASTEXITCODE" | Tee-Object -FilePath $log -Append
if ($LASTEXITCODE -ne 0) { exit 1 }

# Staging jar; scripts/setup_ocm.py (run by run.bat) installs it when OCM is not running.
$staged = Join-Path $a 'ocm-agent.new.jar'
& (Join-Path $jdk 'bin\jar.exe') cfm $staged (Join-Path $a 'MANIFEST.MF') -C $classes . 2>&1 | Out-File $log -Append -Encoding utf8
"jar exit: $LASTEXITCODE size: $((Get-Item $staged).Length)" | Tee-Object -FilePath $log -Append
try { Move-Item $staged (Join-Path $a 'ocm-agent.jar') -Force -ErrorAction Stop; "installed ocm\agent\ocm-agent.jar" | Tee-Object -FilePath $log -Append }
catch { "ocm-agent.jar is locked (OCM running); staged as ocm-agent.new.jar" | Tee-Object -FilePath $log -Append }
