@echo off
setlocal
title scrcpy launcher
cd /d "%~dp0"

if exist "%~dp0MyPhone.exe" (
    start "" "%~dp0MyPhone.exe"
    exit /b 0
)

where powershell >nul 2>nul
if errorlevel 1 (
    echo [ERROR] PowerShell not found.
    pause
    exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scrcpy-menu.ps1"

rem If the menu exited abnormally, keep the window open so the user can read it.
if errorlevel 1 (
    echo.
    echo [ERROR] Launcher failed to start.
    echo.
    echo You can run scrcpy manually here, for example:
    echo     scrcpy --max-size=1280 --video-codec=h265 --keyboard=uhid --mouse=uhid
    echo.
    pause
)
endlocal
