@echo off
setlocal
cd /d "%~dp0"
rem Python output in UTF-8 regardless of the Windows code page (e.g. cp1251 cannot print Azerbaijani letters)
set "PYTHONUTF8=1"
set "PYTHONIOENCODING=utf-8"
echo.
echo === toolhub: first-time setup ===
echo.

set "PYCMD="
py -3 --version >nul 2>&1 && set "PYCMD=py -3"
if not defined PYCMD python --version >nul 2>&1 && set "PYCMD=python"
if not defined PYCMD (
  echo Python 3.11+ not found - installing it for the current user ^(no admin needed^) ...
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\bootstrap.ps1" -PrereqsOnly
  rem the new PATH is not visible in this window yet, so look in the per-user install folder
  for /d %%D in ("%LOCALAPPDATA%\Programs\Python\Python3*") do if exist "%%~D\python.exe" set "PYCMD=%%~D\python.exe"
)
if not defined PYCMD (
  echo ERROR: Python 3.11+ could not be installed. Close this window, open a new one and run setup.bat again,
  echo        or install Python from python.org ^(tick "Add to PATH"^).
  goto fail
)

if not exist ".venv\Scripts\python.exe" (
  echo [1/7] Creating .venv ...
  %PYCMD% -m venv .venv || goto fail
) else (
  echo [1/7] .venv already exists
)

echo [2/7] Installing packages - this can take a few minutes ...
".venv\Scripts\python.exe" -m pip install -q --upgrade pip
".venv\Scripts\python.exe" -m pip install -r requirements.txt -r requirements-desktop.txt || goto fail
copy /y requirements.txt ".venv\req.snapshot" >nul
copy /y requirements-desktop.txt ".venv\reqd.snapshot" >nul

echo [3/7] Installing Playwright Chromium ...
".venv\Scripts\python.exe" -m playwright install chromium || goto fail

echo [4/7] secrets.env ...
if not exist "src\secrets.env" (
  copy "src\secrets.env.example" "src\secrets.env" >nul
  echo     src\secrets.env created - fill in your credentials.
  rem ToolHubSetup.exe (TOOLHUB_NOPAUSE) asks for the credentials in its own window
  if not defined TOOLHUB_NOPAUSE start notepad "src\secrets.env"
) else (
  echo     src\secrets.env already exists - left untouched
)

echo [5/7] Installing the teams MCP server (Node.js; a portable copy is downloaded if you have none - no admin needed) ...
".venv\Scripts\python.exe" scripts\setup_teams.py
if errorlevel 1 echo     WARNING: teams server not installed - check access to nodejs.org and registry.npmjs.org (VPN/proxy), then run setup.bat again. Other servers are not affected.

echo [6/7] OCM server: agent + Java policy grant (only if OCM / JRE 6 is installed on this PC) ...
".venv\Scripts\python.exe" scripts\setup_ocm.py

echo [7/7] Registering servers in Kiro config (~/.kiro/settings/mcp.json) ...
".venv\Scripts\python.exe" scripts\register_mcp.py || goto fail

echo.
echo DONE. Now:
echo   1. Fill src\secrets.env ^(PORTAL_*, TFS_*, TESTRAIL_*, OCM_*^) and save it
echo   2. Open THIS folder in Kiro ^(File - Open Folder^) so the steering rules load
echo   3. Restart Kiro ^(or reconnect the MCP servers in the Kiro MCP panel^)
echo   4. teams: ask the assistant to call teams_login once ^(Edge sign-in^)
echo Updates are automatic: every time Kiro starts the servers, run.bat does a git pull.
echo.
rem ToolHubSetup.exe sets TOOLHUB_NOPAUSE so the window does not wait for a key
if not defined TOOLHUB_NOPAUSE pause
exit /b 0

:fail
echo.
echo SETUP FAILED. See the error above.
if not defined TOOLHUB_NOPAUSE pause
exit /b 1
