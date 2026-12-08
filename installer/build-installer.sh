#!/bin/bash
# Baut alle Programme (Release), stellt den Ordner dist/ zusammen und erzeugt das Setup mit NSIS.
# Voraussetzungen: .NET SDK, makensis (Paket "nsis").
set -e
cd "$(dirname "$0")/.."
VERSION="${1:-1.0.8}"

dotnet build BenteOffice.sln -c Release -p:Version="$VERSION" -nologo -v q

rm -rf dist
mkdir -p dist/Text dist/Tabelle dist/Mail
cp -r src/BenteOffice.Launcher/bin/Release/. dist/
cp -r src/BenteOffice.Text/bin/Release/.     dist/Text/
cp -r src/BenteOffice.Calc/bin/Release/.     dist/Tabelle/
cp -r src/BenteOffice.Mail/bin/Release/.     dist/Mail/
mkdir -p dist/Praesentation
cp -r src/BenteOffice.Presentation/bin/Release/. dist/Praesentation/
# Debug-Symbole und XML-Dokumentation der Bibliotheken werden nicht ausgeliefert
find dist \( -name '*.pdb' -o -name '*.xml' \) -delete

mkdir -p installer/output
makensis -V2 -INPUTCHARSET UTF8 -DVERSION="$VERSION" installer/BenteOffice.nsi
ls -l installer/output/
