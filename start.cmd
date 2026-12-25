@echo off
setlocal
cd /d "%~dp0"
if not exist "ADBPlay.exe" goto build
if not exist "runtime\scrcpy-server" goto build
goto run
:build
call build.cmd
if errorlevel 1 (
  pause
  exit /b 1
)
:run
start "" "%~dp0ADBPlay.exe"
