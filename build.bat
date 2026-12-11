@echo off
setlocal enabledelayedexpansion

set "SCRIPT_DIR=%~dp0"
if "%SCRIPT_DIR:~-1%"=="\" set "SCRIPT_DIR=%SCRIPT_DIR:~0,-1%"

set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF_DIR=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\WPF"
if not exist "%CSC%" (
    set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    set "WPF_DIR=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\WPF"
)
if not exist "%CSC%" (
    echo [HATA] .NET Framework 4.x C# derleyicisi ^(csc.exe^) bulunamadi.
    exit /b 1
)

set "OUT_DIR=%DESKLOAF_OUTPUT_DIR%"
if "%OUT_DIR%"=="" set "OUT_DIR=%SCRIPT_DIR%\.build"

set "EXE_NAME=DeskLoaf.exe"
if not "%DESKLOAF_CHARACTER_ID%"=="" set "EXE_NAME=DeskLoaf-%DESKLOAF_CHARACTER_ID%.exe"

set "RUNTIME_DIR=%DESKLOAF_RUNTIME_DIR%"
if "%RUNTIME_DIR%"=="" (
    if exist "%SCRIPT_DIR%\runtime\runtime.json" (
        set "RUNTIME_DIR=%SCRIPT_DIR%\runtime"
    ) else if exist "%SCRIPT_DIR%\..\characters\yoko\m1\runtime.json" (
        set "RUNTIME_DIR=%OUT_DIR%\yoko-runtime"
        if not exist "!RUNTIME_DIR!\sheets" mkdir "!RUNTIME_DIR!\sheets"
        copy /Y "%SCRIPT_DIR%\..\characters\yoko\m1\runtime.json" "!RUNTIME_DIR!\runtime.json" >nul
        copy /Y "%SCRIPT_DIR%\..\characters\yoko\m1\sheets\*.png" "!RUNTIME_DIR!\sheets\" >nul
        if exist "%SCRIPT_DIR%\..\app\Characters\yoko.json" (
            copy /Y "%SCRIPT_DIR%\..\app\Characters\yoko.json" "!RUNTIME_DIR!\behavior.json" >nul
        )
        where python >nul 2>nul
        if not errorlevel 1 (
            if exist "%SCRIPT_DIR%\..\tools\package_m31.py" (
                python "%SCRIPT_DIR%\..\tools\package_m31.py" "!RUNTIME_DIR!" "%SCRIPT_DIR%\.." >nul 2>nul
            )
        )
    )
)

if "%RUNTIME_DIR%"=="" (
    echo [HATA] Karakter runtime klasoru bulunamadi.
    echo   1^) Bu klasoru https://github.com/freakme83/deskloaf reposunun icine ^(orn. windows\^) koyun, veya
    echo   2^) DESKLOAF_RUNTIME_DIR degiskenini runtime.json iceren klasore ayarlayin, veya
    echo   3^) runtime.json ve sheets\ klasorunu .\runtime\ altina yerlestirin.
    exit /b 1
)

if not exist "%RUNTIME_DIR%\runtime.json" (
    echo [HATA] runtime.json bulunamadi: "%RUNTIME_DIR%\runtime.json"
    exit /b 1
)

if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"

set "RES_ARGS=/resource:"%RUNTIME_DIR%\runtime.json",DeskLoaf.runtime.runtime.json"
if exist "%RUNTIME_DIR%\behavior.json" (
    set "RES_ARGS=!RES_ARGS! /resource:"%RUNTIME_DIR%\behavior.json",DeskLoaf.runtime.behavior.json"
)
for %%F in ("%RUNTIME_DIR%\sheets\*.png") do (
    set "RES_ARGS=!RES_ARGS! /resource:"%%~fF",DeskLoaf.runtime.sheets/%%~nxF"
)

echo Derleniyor: "%OUT_DIR%\%EXE_NAME%" ...
"%CSC%" /nologo /optimize+ /target:winexe /platform:anycpu ^
    /win32manifest:"%SCRIPT_DIR%\app.manifest" ^
    /out:"%OUT_DIR%\%EXE_NAME%" ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Web.Extensions.dll ^
    /r:System.Xaml.dll ^
    /r:"%WPF_DIR%\WindowsBase.dll" ^
    /r:"%WPF_DIR%\PresentationCore.dll" ^
    /r:"%WPF_DIR%\PresentationFramework.dll" ^
    !RES_ARGS! ^
    "%SCRIPT_DIR%\Sources\*.cs"

if errorlevel 1 (
    echo [HATA] Derleme basarisiz oldu.
    exit /b 1
)

echo Basarili: "%OUT_DIR%\%EXE_NAME%"
exit /b 0
