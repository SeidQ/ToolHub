@echo off
rem ============================================================
rem  toolhub MCP launcher. Kiro / Claude desktop call: run.bat portal ^| tfs ^| desktop ^| testrail ^| outlook ^| teams ^| ocm
rem  1) git pull   2) pip install if requirements changed   3) start server
rem  stdout is the MCP protocol: nothing may be printed here (logs go to .update.log).
rem  To disable auto-update create an empty file named .no-autoupdate in this folder.
rem  The whole body is ONE parenthesized block that ends with exit, so a git pull that
rem  replaces this file while it runs cannot corrupt execution.
rem ============================================================
setlocal enabledelayedexpansion
cd /d "%~dp0"
set "SRV=%~1"
set "PYTHONUTF8=1"
set "GIT_TERMINAL_PROMPT=0"
rem private repo: never open a GitHub sign-in window from here (Kiro starts 7 servers); ToolHubSetup.exe has "Sign in"
set "GCM_INTERACTIVE=never"
set "PY=.venv\Scripts\python.exe"
set "SCRIPT="
if /i "%SRV%"=="portal"  set "SCRIPT=src\portal_mcp_server.py"
if /i "%SRV%"=="tfs"     set "SCRIPT=src\tfs_mcp_server.py"
if /i "%SRV%"=="desktop" set "SCRIPT=src\desktop_mcp_server.py"
if /i "%SRV%"=="testrail" set "SCRIPT=src\testrail_mcp_server.py"
if /i "%SRV%"=="outlook" set "SCRIPT=src\outlook_mcp_server.py"
rem ocm = Azercell OCM (Java Swing) UI testing; scripts\setup_ocm.py keeps the agent jar + java.policy grant current
if /i "%SRV%"=="ocm"     set "SCRIPT=src\ocm_mcp_server.py"
rem teams = Node.js server (msteams-mcp + local patches), see vendor\msteams-mcp\README.md
if /i "%SRV%"=="teams"   set "SCRIPT=teams"
if not defined TEAMS_BROWSER set "TEAMS_BROWSER=msedge"
set "UPD=1"
if exist ".no-autoupdate" set "UPD=0"
if not exist ".git" set "UPD=0"

(
  if not defined SCRIPT (
    echo usage: run.bat portal^|tfs^|desktop^|testrail^|outlook^|teams^|ocm 1>&2
    exit /b 2
  )
  if not exist "%PY%" (
    echo .venv not found - run setup.bat first 1>&2
    exit /b 3
  )
  if "%UPD%"=="1" (
    set "GOT=0"
    mkdir ".update.lock" 2>nul && set "GOT=1"
    if "!GOT!"=="1" (
      echo [%date% %time%] update !SRV! >>".update.log"
      rem On the corporate VPN GitHub is reachable only through the proxy, which needs the Windows login
      rem (empty user:password + ntlm = SSPI, no password stored). Used only when the proxy answers within 1 s.
      set "GITPX="
      powershell -NoProfile -Command "$c = New-Object Net.Sockets.TcpClient; try { if ($c.ConnectAsync('10.0.139.95', 8080).Wait(1000)) { exit 0 } } catch {}; exit 1" >nul 2>&1 && set "GITPX=-c http.proxy=http://:@10.0.139.95:8080 -c http.proxyAuthMethod=ntlm"
      git !GITPX! -c http.lowSpeedLimit=1000 -c http.lowSpeedTime=15 pull --ff-only <nul >>".update.log" 2>&1
      set "NEED=0"
      fc /b requirements.txt ".venv\req.snapshot" >nul 2>&1 || set "NEED=1"
      fc /b requirements-desktop.txt ".venv\reqd.snapshot" >nul 2>&1 || set "NEED=1"
      if "!NEED!"=="1" (
        "%PY%" -m pip install -q --disable-pip-version-check -r requirements.txt -r requirements-desktop.txt >>".update.log" 2>&1
        if not errorlevel 1 (
          "%PY%" -m playwright install chromium >>".update.log" 2>&1
          copy /y requirements.txt ".venv\req.snapshot" >nul
          copy /y requirements-desktop.txt ".venv\reqd.snapshot" >nul
        )
      )
      rem New servers added to the repo are registered in mcp.json automatically (no setup.bat re-run).
      rem register_mcp.py only writes when something is missing and keeps a backup.
      "%PY%" scripts\register_mcp.py <nul >>".update.log" 2>&1
      rmdir ".update.lock" 2>nul
    ) else (
      for /l %%i in (1,1,120) do if exist ".update.lock" ping -n 2 127.0.0.1 >nul
      if exist ".update.lock" rmdir ".update.lock" 2>nul
    )
  )
  rem MCP guard also runs when auto-update is off: servers that are not allowed in ToolHub are disabled.
  if "%UPD%"=="0" "%PY%" scripts\register_mcp.py <nul >>".update.log" 2>&1
  if /i "!SCRIPT!"=="teams" (
    "%PY%" scripts\setup_teams.py <nul >>".update.log" 2>&1
    rem Portable Node.js (vendor\node, downloaded by setup_teams.py when no system Node 20+) wins when present.
    set "NODEEXE=node"
    if exist "vendor\node\node.exe" set "NODEEXE=vendor\node\node.exe"
    rem The launcher routes Graph/SharePoint through the corporate proxy when it is reachable (VPN on).
    "!NODEEXE!" "scripts\teams_proxy_launch.mjs"
    exit /b !errorlevel!
  )
  if /i "!SRV!"=="ocm" "%PY%" scripts\setup_ocm.py <nul >>".update.log" 2>&1
  "%PY%" "%SCRIPT%"
  exit /b !errorlevel!
)
