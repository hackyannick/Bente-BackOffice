; ---------------------------------------------------------------------------
;  Bente Office – Setup
;  Erstellen:  makensis installer\BenteOffice.nsi   (vorher den Ordner dist\ bauen,
;              am einfachsten mit installer\build-installer.cmd bzw. .sh)
; ---------------------------------------------------------------------------

Unicode true
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "Sections.nsh"
!include "FileFunc.nsh"

!ifndef VERSION
  !define VERSION "1.0.13"
!endif
!define APPNAME     "Bente Office"
!define PUBLISHER   "Hack-DV"
!define DIST        "..\dist"
!define REGKEY      "Software\Bente\BenteOffice"
!define UNINSTKEY   "Software\Microsoft\Windows\CurrentVersion\Uninstall\BenteOffice"
!define NET48       528040

Name "${APPNAME}"
Caption "${APPNAME} ${VERSION} – Setup"
OutFile "output\BenteOffice-Setup-${VERSION}.exe"
InstallDir "$PROGRAMFILES64\Bente Office"
InstallDirRegKey HKLM "${REGKEY}" "InstallDir"
RequestExecutionLevel admin
BrandingText "${APPNAME} ${VERSION}"
ShowInstDetails show
ShowUninstDetails show

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1031 "ProductName"     "${APPNAME}"
VIAddVersionKey /LANG=1031 "CompanyName"     "${PUBLISHER}"
VIAddVersionKey /LANG=1031 "FileDescription" "${APPNAME} Setup"
VIAddVersionKey /LANG=1031 "FileVersion"     "${VERSION}"
VIAddVersionKey /LANG=1031 "ProductVersion"  "${VERSION}"
VIAddVersionKey /LANG=1031 "LegalCopyright"  "© ${PUBLISHER}"

; ---------------- Oberfläche ----------------
!define MUI_ICON   "..\src\BenteOffice.Launcher\app_office.ico"
!define MUI_UNICON "..\src\BenteOffice.Launcher\app_office.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP   "wizard.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "wizard.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "header.bmp"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC

!define MUI_WELCOMEPAGE_TITLE "Willkommen beim Setup von ${APPNAME}"
!define MUI_WELCOMEPAGE_TEXT "Dieser Assistent installiert ${APPNAME} ${VERSION} auf Ihrem Computer:$\r$\n$\r$\n  • Bente Text – Textverarbeitung$\r$\n  • Bente Tabelle – Tabellenkalkulation$\r$\n  • Bente Präsentation – Folien und Bildschirmpräsentation$\r$\n  • Bente Mail – E-Mail und Kalender für Exchange 2010$\r$\n$\r$\nVoraussetzung ist das Microsoft .NET Framework 4.8.$\r$\n$\r$\nKlicken Sie auf „Weiter“, um fortzufahren."

!define MUI_FINISHPAGE_RUN "$INSTDIR\BenteOffice.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Bente Office jetzt starten"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\LIESMICH.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Hinweise anzeigen"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED

Var StartMenuFolder
!define MUI_STARTMENUPAGE_REGISTRY_ROOT      "HKLM"
!define MUI_STARTMENUPAGE_REGISTRY_KEY       "${REGKEY}"
!define MUI_STARTMENUPAGE_REGISTRY_VALUENAME "StartMenuFolder"
!define MUI_STARTMENUPAGE_DEFAULTFOLDER      "Bente Office"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_STARTMENU App $StartMenuFolder
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_WELCOME
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "German"

; ---------------- Prüfungen ----------------

Function .onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}

  ; .NET Framework 4.8 vorhanden? (Release-Schlüssel >= 528040)
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < ${NET48}
    MessageBox MB_YESNO|MB_ICONEXCLAMATION "${APPNAME} benötigt das Microsoft .NET Framework 4.8, das auf diesem Computer nicht gefunden wurde.$\r$\n$\r$\nSoll die Download-Seite von Microsoft geöffnet werden? (Das Setup wird dann beendet.)$\r$\n$\r$\n„Nein“ setzt die Installation trotzdem fort." /SD IDNO IDNO continue
      ExecShell "open" "https://dotnet.microsoft.com/download/dotnet-framework/net48"
      Abort
    continue:
  ${EndIf}

  ; Läuft bereits ein Setup?
  System::Call 'kernel32::CreateMutex(p 0, i 0, t "BenteOfficeSetupMutex") p .r1 ?e'
  Pop $0
  ${If} $0 == 183
    MessageBox MB_OK|MB_ICONINFORMATION "Das Setup von ${APPNAME} läuft bereits." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

; Der integrierte Browser (Portal-Anmeldung) benötigt die Microsoft Edge WebView2-Runtime
!define WV2KEY "Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
Function CheckWebView2
  ReadRegStr $0 HKLM "SOFTWARE\WOW6432Node\${WV2KEY}" "pv"
  ${If} $0 == ""
    ReadRegStr $0 HKLM "SOFTWARE\${WV2KEY}" "pv"
  ${EndIf}
  ${If} $0 == ""
    ReadRegStr $0 HKCU "Software\${WV2KEY}" "pv"
  ${EndIf}
  ${If} $0 == ""
  ${OrIf} $0 == "0.0.0.0"
    MessageBox MB_YESNO|MB_ICONINFORMATION "Hinweis: Die „Microsoft Edge WebView2-Runtime“ wurde nicht gefunden.$\r$\n$\r$\nSie wird nur für den integrierten Browser von Bente Mail (Anmeldung an einem Webportal) benötigt. Alle anderen Funktionen arbeiten auch ohne.$\r$\n$\r$\nDownload-Seite jetzt öffnen?" /SD IDNO IDNO wv2done
      ExecShell "open" "https://go.microsoft.com/fwlink/p/?LinkId=2124703"
    wv2done:
  ${EndIf}
FunctionEnd

Function un.onInit
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
FunctionEnd

; Laufende Programme vor dem Überschreiben schließen lassen
!macro CheckRunning EXE TITLE
  check_${EXE}:
  nsExec::ExecToStack 'cmd /c tasklist /FI "IMAGENAME eq ${EXE}.exe" /NH | find /I "${EXE}.exe"'
  Pop $0
  ${If} $0 == 0
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "${TITLE} ist noch geöffnet. Bitte schließen Sie das Programm und klicken Sie auf „Wiederholen“." /SD IDCANCEL IDRETRY check_${EXE}
    Abort
  ${EndIf}
!macroend

; ---------------- Komponenten ----------------

Section "-Grundinstallation" SecCore
  SectionIn RO
  !insertmacro CheckRunning "BenteOffice" "Bente Office"
  !insertmacro CheckRunning "BenteText" "Bente Text"
  !insertmacro CheckRunning "BenteTabelle" "Bente Tabelle"
  !insertmacro CheckRunning "BenteMail" "Bente Mail"
  !insertmacro CheckRunning "BentePraesentation" "Bente Präsentation"

  SetOutPath "$INSTDIR"
  File "${DIST}\BenteOffice.exe"
  File "${DIST}\BenteOffice.exe.config"
  File "${DIST}\BenteOffice.Common.dll"
  File "LIESMICH.txt"

  WriteUninstaller "$INSTDIR\Deinstallieren.exe"
  WriteRegStr HKLM "${REGKEY}" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "${REGKEY}" "Version" "${VERSION}"

  ; Eintrag unter "Apps & Features" / "Programme und Features"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayName"          "${APPNAME}"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayVersion"       "${VERSION}"
  WriteRegStr   HKLM "${UNINSTKEY}" "Publisher"            "${PUBLISHER}"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayIcon"          "$INSTDIR\BenteOffice.exe"
  WriteRegStr   HKLM "${UNINSTKEY}" "InstallLocation"      "$INSTDIR"
  WriteRegStr   HKLM "${UNINSTKEY}" "UninstallString"      '"$INSTDIR\Deinstallieren.exe"'
  WriteRegStr   HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Deinstallieren.exe" /S'
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1

  !insertmacro MUI_STARTMENU_WRITE_BEGIN App
    CreateDirectory "$SMPROGRAMS\$StartMenuFolder"
    CreateShortcut "$SMPROGRAMS\$StartMenuFolder\Bente Office.lnk" "$INSTDIR\BenteOffice.exe" "" "$INSTDIR\BenteOffice.exe" 0
    CreateShortcut "$SMPROGRAMS\$StartMenuFolder\Bente Office deinstallieren.lnk" "$INSTDIR\Deinstallieren.exe"
  !insertmacro MUI_STARTMENU_WRITE_END
SectionEnd

Section "Bente Text" SecText
  ; Unterordner ausdrücklich anlegen (File /r erzeugt beim Bauen unter Linux keine Unterordner)
  SetOutPath "$INSTDIR\Text"
  ; von älteren Setups versehentlich in den Programmordner entpackte Wörterbücher entfernen
  Delete "$INSTDIR\Text\de_*.aff"
  Delete "$INSTDIR\Text\de_*.dic"
  Delete "$INSTDIR\Text\LIZENZ.txt"
  File "${DIST}\Text\*.*"
  SetOutPath "$INSTDIR\Text\Woerterbuecher"
  File "${DIST}\Text\Woerterbuecher\*.*"
  !insertmacro MUI_STARTMENU_WRITE_BEGIN App
    CreateShortcut "$SMPROGRAMS\$StartMenuFolder\Bente Text.lnk" "$INSTDIR\Text\BenteText.exe" "" "$INSTDIR\Text\BenteText.exe" 0
  !insertmacro MUI_STARTMENU_WRITE_END
SectionEnd

Section "Bente Tabelle" SecCalc
  SetOutPath "$INSTDIR\Tabelle"
  File "${DIST}\Tabelle\*.*"
  !insertmacro MUI_STARTMENU_WRITE_BEGIN App
    CreateShortcut "$SMPROGRAMS\$StartMenuFolder\Bente Tabelle.lnk" "$INSTDIR\Tabelle\BenteTabelle.exe" "" "$INSTDIR\Tabelle\BenteTabelle.exe" 0
  !insertmacro MUI_STARTMENU_WRITE_END
SectionEnd

Section "Bente Präsentation" SecPres
  SetOutPath "$INSTDIR\Praesentation"
  File "${DIST}\Praesentation\*.*"
  !insertmacro MUI_STARTMENU_WRITE_BEGIN App
    CreateShortcut "$SMPROGRAMS\$StartMenuFolder\Bente Präsentation.lnk" "$INSTDIR\Praesentation\BentePraesentation.exe" "" "$INSTDIR\Praesentation\BentePraesentation.exe" 0
  !insertmacro MUI_STARTMENU_WRITE_END
SectionEnd

Section "Bente Mail (Exchange 2010)" SecMail
  SetOutPath "$INSTDIR\Mail"
  ; ältere Setups haben WebView2Loader.dll (32 Bit) fälschlich hierher entpackt -> BadImageFormatException
  Delete "$INSTDIR\Mail\WebView2Loader.dll"
  File "${DIST}\Mail\*.*"
  ; WebView2Loader.dll je Prozessorarchitektur (Unterordner ausdrücklich, siehe oben)
  SetOutPath "$INSTDIR\Mail\runtimes\win-x64\native"
  File "${DIST}\Mail\runtimes\win-x64\native\WebView2Loader.dll"
  SetOutPath "$INSTDIR\Mail\runtimes\win-x86\native"
  File "${DIST}\Mail\runtimes\win-x86\native\WebView2Loader.dll"
  SetOutPath "$INSTDIR\Mail\runtimes\win-arm64\native"
  File "${DIST}\Mail\runtimes\win-arm64\native\WebView2Loader.dll"
  SetOutPath "$INSTDIR\Mail"
  Call CheckWebView2
  !insertmacro MUI_STARTMENU_WRITE_BEGIN App
    CreateShortcut "$SMPROGRAMS\$StartMenuFolder\Bente Mail.lnk" "$INSTDIR\Mail\BenteMail.exe" "" "$INSTDIR\Mail\BenteMail.exe" 0
  !insertmacro MUI_STARTMENU_WRITE_END
SectionEnd

Section "Verknüpfungen auf dem Desktop" SecDesktop
  SetShellVarContext all
  CreateShortcut "$DESKTOP\Bente Office.lnk" "$INSTDIR\BenteOffice.exe" "" "$INSTDIR\BenteOffice.exe" 0
  ${If} ${SectionIsSelected} ${SecText}
    CreateShortcut "$DESKTOP\Bente Text.lnk" "$INSTDIR\Text\BenteText.exe" "" "$INSTDIR\Text\BenteText.exe" 0
  ${EndIf}
  ${If} ${SectionIsSelected} ${SecCalc}
    CreateShortcut "$DESKTOP\Bente Tabelle.lnk" "$INSTDIR\Tabelle\BenteTabelle.exe" "" "$INSTDIR\Tabelle\BenteTabelle.exe" 0
  ${EndIf}
  ${If} ${SectionIsSelected} ${SecPres}
    CreateShortcut "$DESKTOP\Bente Präsentation.lnk" "$INSTDIR\Praesentation\BentePraesentation.exe" "" "$INSTDIR\Praesentation\BentePraesentation.exe" 0
  ${EndIf}
  ${If} ${SectionIsSelected} ${SecMail}
    CreateShortcut "$DESKTOP\Bente Mail.lnk" "$INSTDIR\Mail\BenteMail.exe" "" "$INSTDIR\Mail\BenteMail.exe" 0
  ${EndIf}
  SetShellVarContext current
SectionEnd

; Fügt die Programme unter "Öffnen mit" hinzu, ohne bestehende Standardprogramme zu ändern.
Section "Im Menü „Öffnen mit“ anbieten" SecAssoc
  ${If} ${SectionIsSelected} ${SecText}
    WriteRegStr HKCR "BenteOffice.Text.Dokument" "" "Bente Text-Dokument"
    WriteRegStr HKCR "BenteOffice.Text.Dokument\DefaultIcon" "" "$INSTDIR\Text\BenteText.exe,0"
    WriteRegStr HKCR "BenteOffice.Text.Dokument\shell\open\command" "" '"$INSTDIR\Text\BenteText.exe" "%1"'
    WriteRegStr HKCR ".rtf\OpenWithProgids"  "BenteOffice.Text.Dokument" ""
    WriteRegStr HKCR ".docx\OpenWithProgids" "BenteOffice.Text.Dokument" ""
    WriteRegStr HKCR ".txt\OpenWithProgids"  "BenteOffice.Text.Dokument" ""
  ${EndIf}
  ${If} ${SectionIsSelected} ${SecCalc}
    WriteRegStr HKCR "BenteOffice.Tabelle.Mappe" "" "Bente Tabelle-Arbeitsmappe"
    WriteRegStr HKCR "BenteOffice.Tabelle.Mappe\DefaultIcon" "" "$INSTDIR\Tabelle\BenteTabelle.exe,0"
    WriteRegStr HKCR "BenteOffice.Tabelle.Mappe\shell\open\command" "" '"$INSTDIR\Tabelle\BenteTabelle.exe" "%1"'
    WriteRegStr HKCR ".xlsx\OpenWithProgids" "BenteOffice.Tabelle.Mappe" ""
    WriteRegStr HKCR ".csv\OpenWithProgids"  "BenteOffice.Tabelle.Mappe" ""
  ${EndIf}
  ${If} ${SectionIsSelected} ${SecPres}
    WriteRegStr HKCR "BenteOffice.Praesentation" "" "Bente Präsentation"
    WriteRegStr HKCR "BenteOffice.Praesentation\DefaultIcon" "" "$INSTDIR\Praesentation\BentePraesentation.exe,0"
    WriteRegStr HKCR "BenteOffice.Praesentation\shell\open\command" "" '"$INSTDIR\Praesentation\BentePraesentation.exe" "%1"'
    WriteRegStr HKCR ".pptx\OpenWithProgids" "BenteOffice.Praesentation" ""
    ; eigenes Format .bpx: hier darf Bente Präsentation Standardprogramm sein
    WriteRegStr HKCR ".bpx" "" "BenteOffice.Praesentation"
  ${EndIf}
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section "-Abschluss"
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" "$0"
SectionEnd

LangString DESC_Text    ${LANG_GERMAN} "Textverarbeitung für RTF-, Text- und Word-Dokumente (DOCX)."
LangString DESC_Calc    ${LANG_GERMAN} "Tabellenkalkulation mit Formeln und Diagrammen für XLSX- und CSV-Dateien."
LangString DESC_Pres    ${LANG_GERMAN} "Präsentationen mit Folien, Designs und Bildschirmpräsentation (BPX, PPTX)."
LangString DESC_Mail    ${LANG_GERMAN} "E-Mail, Kalender, Kontakte und Aufgaben für Microsoft Exchange Server 2010 (EWS)."
LangString DESC_Desktop ${LANG_GERMAN} "Legt Verknüpfungen auf dem Desktop aller Benutzer an."
LangString DESC_Assoc   ${LANG_GERMAN} "Bietet die Programme unter „Öffnen mit“ an (Ihre Standardprogramme bleiben unverändert) und öffnet .bpx-Dateien mit Bente Präsentation."

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecText}    $(DESC_Text)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecCalc}    $(DESC_Calc)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecPres}    $(DESC_Pres)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMail}    $(DESC_Mail)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_Desktop)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAssoc}   $(DESC_Assoc)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ---------------- Deinstallation ----------------

Section "Uninstall"
  !insertmacro CheckRunning "BenteOffice" "Bente Office"
  !insertmacro CheckRunning "BenteText" "Bente Text"
  !insertmacro CheckRunning "BenteTabelle" "Bente Tabelle"
  !insertmacro CheckRunning "BenteMail" "Bente Mail"
  !insertmacro CheckRunning "BentePraesentation" "Bente Präsentation"

  RMDir /r "$INSTDIR\Text"
  RMDir /r "$INSTDIR\Praesentation"
  RMDir /r "$INSTDIR\Tabelle"
  RMDir /r "$INSTDIR\Mail"
  Delete "$INSTDIR\BenteOffice.exe"
  Delete "$INSTDIR\BenteOffice.exe.config"
  Delete "$INSTDIR\BenteOffice.Common.dll"
  Delete "$INSTDIR\LIESMICH.txt"
  Delete "$INSTDIR\Deinstallieren.exe"
  RMDir "$INSTDIR"

  !insertmacro MUI_STARTMENU_GETFOLDER App $StartMenuFolder
  Delete "$SMPROGRAMS\$StartMenuFolder\Bente Office.lnk"
  Delete "$SMPROGRAMS\$StartMenuFolder\Bente Office deinstallieren.lnk"
  Delete "$SMPROGRAMS\$StartMenuFolder\Bente Text.lnk"
  Delete "$SMPROGRAMS\$StartMenuFolder\Bente Tabelle.lnk"
  Delete "$SMPROGRAMS\$StartMenuFolder\Bente Mail.lnk"
  Delete "$SMPROGRAMS\$StartMenuFolder\Bente Präsentation.lnk"
  RMDir "$SMPROGRAMS\$StartMenuFolder"

  SetShellVarContext all
  Delete "$DESKTOP\Bente Office.lnk"
  Delete "$DESKTOP\Bente Text.lnk"
  Delete "$DESKTOP\Bente Tabelle.lnk"
  Delete "$DESKTOP\Bente Mail.lnk"
  Delete "$DESKTOP\Bente Präsentation.lnk"
  SetShellVarContext current

  DeleteRegKey HKCR "BenteOffice.Text.Dokument"
  DeleteRegKey HKCR "BenteOffice.Tabelle.Mappe"
  DeleteRegKey HKCR "BenteOffice.Praesentation"
  DeleteRegValue HKCR ".pptx\OpenWithProgids" "BenteOffice.Praesentation"
  ReadRegStr $0 HKCR ".bpx" ""
  ${If} $0 == "BenteOffice.Praesentation"
    DeleteRegKey HKCR ".bpx"
  ${EndIf}
  DeleteRegValue HKCR ".rtf\OpenWithProgids"  "BenteOffice.Text.Dokument"
  DeleteRegValue HKCR ".docx\OpenWithProgids" "BenteOffice.Text.Dokument"
  DeleteRegValue HKCR ".txt\OpenWithProgids"  "BenteOffice.Text.Dokument"
  DeleteRegValue HKCR ".xlsx\OpenWithProgids" "BenteOffice.Tabelle.Mappe"
  DeleteRegValue HKCR ".csv\OpenWithProgids"  "BenteOffice.Tabelle.Mappe"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'

  ; IE-Darstellungsmodus, den Bente Mail für den aktuellen Benutzer gesetzt hat
  DeleteRegValue HKCU "Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION" "BenteMail.exe"

  DeleteRegKey HKLM "${UNINSTKEY}"
  DeleteRegKey HKLM "${REGKEY}"
  DeleteRegKey /ifempty HKLM "Software\Bente"

  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Sollen auch Ihre persönlichen Einstellungen gelöscht werden?$\r$\n(Kontoeinstellungen von Bente Mail, Farbschema, zuletzt verwendete Dateien)$\r$\n$\r$\nIhre Dokumente und Ihr Exchange-Postfach bleiben in jedem Fall erhalten." /SD IDNO IDNO keep
    RMDir /r "$APPDATA\BenteOffice"
  keep:
SectionEnd
