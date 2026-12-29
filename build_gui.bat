@echo off
setlocal EnableExtensions

rem ==========================================================================
rem  GUET Dr.COM GUI Builder (Zero External Dependencies)
rem  Uses Windows built-in .NET Framework 4.x csc.exe to compile a lightweight
rem  native WPF executable (~40-60 KB).
rem ==========================================================================

set "SCRIPT_DIR=%~dp0"
set "SRC=%SCRIPT_DIR%gui\GuetDrcomGui.cs"
set "ICO=%SCRIPT_DIR%gui\app.ico"
set "OUT=%SCRIPT_DIR%guet_drcom_gui.exe"

set "FW_DIR=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW_DIR%\csc.exe" set "FW_DIR=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"

if not exist "%FW_DIR%\csc.exe" (
    echo [ERROR] Built-in .NET Framework 4.x csc.exe was not found.
    exit /b 1
)

if not exist "%SRC%" (
    echo [ERROR] Source file not found: "%SRC%"
    exit /b 1
)

set "ICON_ARG="
if exist "%ICO%" set "ICON_ARG=/win32icon:%ICO%"

echo Building lightweight native WPF GUI...
"%FW_DIR%\csc.exe" /nologo /target:winexe /optimize+ /utf8output %ICON_ARG% ^
    /out:"%OUT%" ^
    /r:"%FW_DIR%\WPF\PresentationCore.dll" ^
    /r:"%FW_DIR%\WPF\PresentationFramework.dll" ^
    /r:"%FW_DIR%\WPF\WindowsBase.dll" ^
    /r:"%FW_DIR%\System.Xaml.dll" ^
    /r:"%FW_DIR%\System.Net.Http.dll" ^
    /r:"%FW_DIR%\System.Security.dll" ^
    /r:"%FW_DIR%\System.Web.Extensions.dll" ^
    /r:"%FW_DIR%\System.Drawing.dll" ^
    /r:"%FW_DIR%\System.Windows.Forms.dll" ^
    "%SRC%"

if errorlevel 1 (
    echo.
    echo [ERROR] Build failed.
    exit /b 1
)

for %%A in ("%OUT%") do set "EXE_SIZE=%%~zA"
echo.
echo [OK] Built successfully: "%OUT%" (%EXE_SIZE% bytes)
exit /b 0
