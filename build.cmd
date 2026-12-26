@echo off
setlocal
rem Runs the PowerShell build script without changing the machine's execution policy.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\build.ps1" %*
exit /b %ERRORLEVEL%
