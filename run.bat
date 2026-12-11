@echo off
setlocal
set "SCRIPT_DIR=%~dp0"
if "%SCRIPT_DIR:~-1%"=="\" set "SCRIPT_DIR=%SCRIPT_DIR:~0,-1%"

if not exist "%SCRIPT_DIR%\.build\DeskLoaf.exe" (
    call "%SCRIPT_DIR%\build.bat"
    if errorlevel 1 (
        pause
        exit /b 1
    )
)

start "" "%SCRIPT_DIR%\.build\DeskLoaf.exe" %*
