@echo off
rem HDMI Viewer - kompilacja wbudowanym csc.exe z .NET Framework 4.x (C# 5)
rem Wynik: HdmiViewer_v<wersja>.exe w katalogu glownym projektu; wersja z pliku VERSION.
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Nie znaleziono csc.exe - wymagany .NET Framework 4.x
    exit /b 1
)

if not exist VERSION (
    echo Brak pliku VERSION
    exit /b 1
)
set "VER="
set /p VER=<VERSION
for /f "tokens=* delims= " %%a in ("%VER%") do set "VER=%%a"
if "%VER%"=="" (
    echo Plik VERSION jest pusty
    exit /b 1
)

if not exist obj mkdir obj
set "VI=obj\VersionInfo.g.cs"
> "%VI%" echo using System.Reflection;
>> "%VI%" echo [assembly: AssemblyTitle("HDMI Viewer")]
>> "%VI%" echo [assembly: AssemblyProduct("HDMI Viewer")]
>> "%VI%" echo [assembly: AssemblyVersion("%VER%.0")]
>> "%VI%" echo [assembly: AssemblyFileVersion("%VER%.0")]
>> "%VI%" echo [assembly: AssemblyInformationalVersion("%VER%")]

set "OUT=HdmiViewer_v%VER%.exe"
echo Kompilacja %OUT% ...
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu /win32manifest:app.manifest /win32icon:app.ico /resource:app.ico,HdmiViewer.app.ico /out:"%OUT%" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs "%VI%"
if errorlevel 1 (
    echo.
    echo BLAD KOMPILACJI
    exit /b 1
)
echo Zbudowano: %OUT%
endlocal
