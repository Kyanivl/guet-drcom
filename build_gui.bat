@echo off
setlocal EnableExtensions

rem ==========================================================================
rem  GUET Dr.COM GUI Builder (Zero External Dependencies)
rem  Uses Windows built-in .NET Framework 4.x csc.exe to compile modular C#
rem  sources with Win11 PerMonitorV2 manifest and multi-size app.ico.
rem ==========================================================================

set "SCRIPT_DIR=%~dp0"
set "GUI_DIR=%SCRIPT_DIR%gui"
set "ICO=%GUI_DIR%\app.ico"
set "MANIFEST=%GUI_DIR%\app.manifest"
set "OUT=%SCRIPT_DIR%guet_drcom_gui.exe"

set "FW_DIR=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW_DIR%\csc.exe" set "FW_DIR=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"

if not exist "%FW_DIR%\csc.exe" (
    echo [ERROR] Built-in .NET Framework 4.x csc.exe was not found.
    exit /b 1
)

if not exist "%GUI_DIR%\MainWindow.cs" (
    echo [ERROR] GUI source files were not found under "%GUI_DIR%".
    exit /b 1
)

set "ICON_ARG="
if exist "%ICO%" set "ICON_ARG=/win32icon:%ICO%"

set "MANIFEST_ARG="
if exist "%MANIFEST%" set "MANIFEST_ARG=/win32manifest:%MANIFEST%"

echo Building lightweight native Windows 11 WPF GUI...
"%FW_DIR%\csc.exe" /nologo /target:winexe /optimize+ /utf8output %ICON_ARG% %MANIFEST_ARG% ^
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
    "%GUI_DIR%\NativeInterop.cs" ^
    "%GUI_DIR%\DrcomCore.cs" ^
    "%GUI_DIR%\HeadlessChecker.cs" ^
    "%GUI_DIR%\MainWindow.cs"

if errorlevel 1 (
    echo.
    echo [ERROR] Build failed.
    exit /b 1
)

for %%A in ("%OUT%") do set "EXE_SIZE=%%~zA"
echo.
echo [OK] Built successfully: "%OUT%" (%EXE_SIZE% bytes)
exit /b 0
