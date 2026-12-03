@echo off
rem ------------------------------------------------------------------
rem  Bente Office – Release-Build und Verteilungsordner "dist" erstellen
rem  Voraussetzung: .NET SDK (6 oder neuer) oder Visual Studio 2019/2022
rem  mit .NET-Framework-4.8-Entwicklungstools.
rem ------------------------------------------------------------------
setlocal
cd /d "%~dp0"

dotnet build BenteOffice.sln -c Release
if errorlevel 1 goto :error

if exist dist rmdir /s /q dist
mkdir dist
xcopy /e /i /y /q "src\BenteOffice.Launcher\bin\Release\*" "dist\" >nul
xcopy /e /i /y /q "src\BenteOffice.Text\bin\Release\*"     "dist\Text\" >nul
xcopy /e /i /y /q "src\BenteOffice.Calc\bin\Release\*"     "dist\Tabelle\" >nul
xcopy /e /i /y /q "src\BenteOffice.Mail\bin\Release\*"     "dist\Mail\" >nul
xcopy /e /i /y /q "src\BenteOffice.Presentation\bin\Release\*" "dist\Praesentation\" >nul

echo.
echo Fertig. Starten Sie dist\BenteOffice.exe
goto :eof

:error
echo.
echo Der Build ist fehlgeschlagen.
exit /b 1
