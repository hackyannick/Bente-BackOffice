@echo off
rem ------------------------------------------------------------------
rem  Bente Office - Setup erstellen (Windows)
rem
rem  Voraussetzungen:
rem    - .NET SDK 6 oder neuer  (https://dotnet.microsoft.com/download)
rem      oder Visual Studio 2019/2022 mit .NET-Desktopentwicklung
rem    - NSIS 3.x               (https://nsis.sourceforge.io/Download)
rem
rem  Aufruf: Doppelklick oder  installer\build-installer.cmd [Version]
rem  Ein Protokoll wird nach installer\build.log geschrieben.
rem ------------------------------------------------------------------
setlocal EnableExtensions
chcp 65001 >nul
cd /d "%~dp0.."
set "ROOT=%CD%"
set "LOG=%ROOT%\installer\build.log"
set "VERSION=%~1"
if "%VERSION%"=="" set "VERSION=1.0.11"

echo Bente Office %VERSION% - Setup wird erstellt
echo Protokoll: %LOG%
echo.
echo Bente Office %VERSION% - Build %DATE% %TIME% > "%LOG%"

rem ---------- .NET SDK pruefen ----------
where dotnet >nul 2>&1
if errorlevel 1 (
  echo FEHLER: "dotnet" wurde nicht gefunden.
  echo Bitte das .NET SDK installieren: https://dotnet.microsoft.com/download
  goto :error
)
dotnet --list-sdks >> "%LOG%" 2>&1
dotnet --list-sdks | findstr /r "^[0-9]" >nul
if errorlevel 1 (
  echo FEHLER: Es ist nur die .NET-Laufzeit installiert, kein .NET SDK.
  echo Bitte das .NET SDK installieren: https://dotnet.microsoft.com/download
  goto :error
)

rem ---------- NSIS suchen ----------
set "MAKENSIS="
for /f "delims=" %%i in ('where makensis 2^>nul') do if not defined MAKENSIS set "MAKENSIS=%%i"
if not defined MAKENSIS if exist "%ProgramFiles(x86)%\NSIS\makensis.exe" set "MAKENSIS=%ProgramFiles(x86)%\NSIS\makensis.exe"
if not defined MAKENSIS if exist "%ProgramFiles%\NSIS\makensis.exe" set "MAKENSIS=%ProgramFiles%\NSIS\makensis.exe"
if not defined MAKENSIS for /f "tokens=2,*" %%a in ('reg query "HKLM\SOFTWARE\WOW6432Node\NSIS" /ve 2^>nul ^| findstr /i "REG_SZ"') do if exist "%%b\makensis.exe" set "MAKENSIS=%%b\makensis.exe"
if not defined MAKENSIS for /f "tokens=2,*" %%a in ('reg query "HKLM\SOFTWARE\NSIS" /ve 2^>nul ^| findstr /i "REG_SZ"') do if exist "%%b\makensis.exe" set "MAKENSIS=%%b\makensis.exe"
if not defined MAKENSIS (
  echo FEHLER: NSIS ^(makensis.exe^) wurde nicht gefunden.
  echo Bitte NSIS 3 installieren: https://nsis.sourceforge.io/Download
  goto :error
)
echo NSIS: %MAKENSIS%
echo NSIS: %MAKENSIS% >> "%LOG%"
"%MAKENSIS%" -VERSION > "%TEMP%\bente_nsisver.txt" 2>&1
set /p NSISVER=<"%TEMP%\bente_nsisver.txt"
echo NSIS-Version: %NSISVER% >> "%LOG%"
echo %NSISVER% | findstr /b /c:"v3" >nul
if errorlevel 1 (
  echo FEHLER: NSIS %NSISVER% ist zu alt - benoetigt wird NSIS 3.x.
  goto :error
)

rem ---------- Programme bauen ----------
echo [1/3] Programme werden gebaut ...
dotnet build "%ROOT%\BenteOffice.sln" -c Release -p:Version=%VERSION% -nologo >> "%LOG%" 2>&1
if errorlevel 1 (
  echo FEHLER beim Bauen der Programme. Details siehe Protokoll:
  findstr /i /c:"error" "%LOG%"
  goto :error
)

rem ---------- Verteilungsordner ----------
echo [2/3] Verteilungsordner dist wird zusammengestellt ...
if exist "%ROOT%\dist" rmdir /s /q "%ROOT%\dist"
mkdir "%ROOT%\dist"
xcopy /e /i /y /q "%ROOT%\src\BenteOffice.Launcher\bin\Release\*"     "%ROOT%\dist\"               >> "%LOG%" 2>&1 || goto :copyerror
xcopy /e /i /y /q "%ROOT%\src\BenteOffice.Text\bin\Release\*"         "%ROOT%\dist\Text\"          >> "%LOG%" 2>&1 || goto :copyerror
xcopy /e /i /y /q "%ROOT%\src\BenteOffice.Calc\bin\Release\*"         "%ROOT%\dist\Tabelle\"       >> "%LOG%" 2>&1 || goto :copyerror
xcopy /e /i /y /q "%ROOT%\src\BenteOffice.Presentation\bin\Release\*" "%ROOT%\dist\Praesentation\" >> "%LOG%" 2>&1 || goto :copyerror
xcopy /e /i /y /q "%ROOT%\src\BenteOffice.Mail\bin\Release\*"         "%ROOT%\dist\Mail\"          >> "%LOG%" 2>&1 || goto :copyerror
del /s /q "%ROOT%\dist\*.pdb" "%ROOT%\dist\*.xml" >nul 2>&1

rem WebView2Loader.dll muss fuer jede Architektur im Unterordner liegen (sonst Fehler im Browser)
set "NUGETDIR=%NUGET_PACKAGES%"
if "%NUGETDIR%"=="" set "NUGETDIR=%USERPROFILE%\.nuget\packages"
for %%a in (x64 x86 arm64) do (
  if not exist "%ROOT%\dist\Mail\runtimes\win-%%a\native\WebView2Loader.dll" (
    echo Hinweis: WebView2Loader.dll ^(%%a^) fehlt im Build - wird aus dem NuGet-Cache ergaenzt.
    echo Hinweis: WebView2Loader %%a aus NuGet-Cache >> "%LOG%"
    if not exist "%ROOT%\dist\Mail\runtimes\win-%%a\native" mkdir "%ROOT%\dist\Mail\runtimes\win-%%a\native"
    copy /y "%NUGETDIR%\microsoft.web.webview2\1.0.2903.40\runtimes\win-%%a\native\WebView2Loader.dll" "%ROOT%\dist\Mail\runtimes\win-%%a\native\" >> "%LOG%" 2>&1
  )
)
del /q "%ROOT%\dist\Mail\WebView2Loader.dll" >nul 2>&1
for %%a in (x64 x86 arm64) do (
  if not exist "%ROOT%\dist\Mail\runtimes\win-%%a\native\WebView2Loader.dll" (
    echo FEHLER: WebView2Loader.dll ^(%%a^) fehlt in dist\Mail\runtimes\win-%%a\native.
    goto :error
  )
)

rem ---------- Setup erstellen ----------
echo [3/3] Setup wird erstellt ...
if not exist "%ROOT%\installer\output" mkdir "%ROOT%\installer\output"
"%MAKENSIS%" -V2 -INPUTCHARSET UTF8 -DVERSION=%VERSION% "%ROOT%\installer\BenteOffice.nsi" >> "%LOG%" 2>&1
if errorlevel 1 (
  echo FEHLER beim Erstellen des Setups. Ausgabe von NSIS:
  type "%LOG%"
  goto :error
)

echo.
echo Fertig: installer\output\BenteOffice-Setup-%VERSION%.exe
call :pause
exit /b 0

:copyerror
echo FEHLER beim Kopieren nach dist - wurde der Build vollstaendig ausgefuehrt?
:error
echo.
echo Das Setup konnte nicht erstellt werden. Protokoll: %LOG%
call :pause
exit /b 1

:pause
rem Fenster offen lassen, wenn per Doppelklick gestartet
echo %CMDCMDLINE% | findstr /i /c:"/c" >nul && pause
exit /b 0
