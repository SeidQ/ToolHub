@echo off
rem Runs Node.js with the repo's portable copy (vendor\node) when it exists, otherwise the system node.
rem Usage: scripts\node_run.cmd scripts\teams_card_submit.mjs <args>
setlocal
set "REPO=%~dp0.."
if exist "%REPO%\vendor\node\node.exe" goto portable
node %*
exit /b %errorlevel%
:portable
"%REPO%\vendor\node\node.exe" %*
exit /b %errorlevel%
