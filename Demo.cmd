@echo off
rem One-click demo for live presentations: starts a fresh demo with the stored password and opens it (see scripts\demo\demo.ps1).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\demo\demo.ps1" %*
exit /b %ERRORLEVEL%
