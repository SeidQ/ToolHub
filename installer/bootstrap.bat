@echo off
rem ToolHub bootstrap for a fresh PC: installs Git + Python (current user, no admin), clones the repo, runs setup.bat.
rem Keep this file next to bootstrap.ps1 and double-click it. Easier: ToolHubSetup.exe in the repo root.
setlocal
cd /d "%~dp0"
if not exist "%~dp0bootstrap.ps1" (
  echo ERROR: bootstrap.ps1 must be in the same folder as bootstrap.bat.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bootstrap.ps1" %*
if errorlevel 1 (
  echo.
  echo BOOTSTRAP FAILED. See the error above.
  pause
  exit /b 1
)
exit /b 0
