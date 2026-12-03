@echo off
rem ------------------------------------------------------------------
rem  Bente Office - Setup erstellen
rem  Voraussetzungen: .NET SDK oder Visual Studio 2019/2022 und
rem  NSIS 3 (https://nsis.sourceforge.io) - makensis.exe im PATH oder
rem  im Standard-Installationsordner.
rem  Aufruf: installer\build-installer.cmd [Version]
rem ------------------------------------------------------------------
setlocal
cd /d "%~dp0.."
set VERSION=%1
if "%VERSION%"=="" set VERSION=1.0.4

dotnet build BenteOffice.sln -c Release -p:Version=%VERSION% -nologo -v q
if errorlevel 1 goto :error

if exist dist rmdir /s /q dist
mkdir dist
xcopy /e /i /y /q "src\BenteOffice.Launcher\bin\Release\*" "dist\" >nul
xcopy /e /i /y /q "src\BenteOffice.Text\bin\Release\*"     "dist\Text\" >nul
xcopy /e /i /y /q "src\BenteOffice.Calc\bin\Release\*"     "dist\Tabelle\" >nul
xcopy /e /i /y /q "src\BenteOffice.Mail\bin\Release\*"     "dist\Mail\" >nul
xcopy /e /i /y /q "src\BenteOffice.Presentation\bin\Release\*" "dist\Praesentation\" >nul
del /s /q dist\*.pdb dist\*.xml >nul 2>&1

set MAKENSIS=makensis
where makensis >nul 2>&1 || set MAKENSIS="%ProgramFiles(x86)%\NSIS\makensis.exe"
if not exist installer\output mkdir installer\output
%MAKENSIS% -V2 -DVERSION=%VERSION% installer\BenteOffice.nsi
if errorlevel 1 goto :error

echo.
echo Fertig: installer\output\BenteOffice-Setup-%VERSION%.exe
goto :eof

:error
echo.
echo Fehler beim Erstellen des Setups.
exit /b 1
