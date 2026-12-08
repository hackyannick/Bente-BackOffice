# Bente Office

Eine Office-Suite im Stil von **Office 2003** für **.NET Framework 4.8** (Windows Forms).

| Programm | Datei | Zweck |
|---|---|---|
| **Bente Office** | `BenteOffice.exe` | Startfenster mit allen Programmen und der Farbschema-Auswahl |
| **Bente Text** | `BenteText.exe` | Textverarbeitung (RTF, TXT, DOCX) mit deutscher Rechtschreibprüfung |
| **Bente Tabelle** | `BenteTabelle.exe` | Tabellenkalkulation (XLSX, CSV) mit Formeln und Diagrammen |
| **Bente Präsentation** | `BentePraesentation.exe` | Präsentationen mit Designs, Folienübergängen und Bildschirmpräsentation (BPX, PPTX) |
| **Bente Mail** | `BenteMail.exe` | E-Mail, Kalender, Kontakte und Aufgaben für **Microsoft Exchange 2010** |

## Farbschemata

Alle Programme verwenden die typische Office-2003-Optik: Symbolleisten mit Farbverlauf, orange Hervorhebungen und den Navigationsbereich im Mail-Programm.
Zur Auswahl stehen:

- **Blau** (Standard von Office 2003), **Olivgrün**, **Silber** – die drei Originalfarben
- **Dunkelgrün**, **Lila**, **Bordeaux**, **Petrol** – zusätzliche Farben
- **Graphit (dunkel)** – dunkles Schema

Das Schema stellen Sie im Startfenster, unter *Extras → Farbschema* oder in den Optionen ein.
Es gilt sofort für alle geöffneten Bente-Office-Programme und wird unter `%APPDATA%\BenteOffice\theme.txt` gespeichert.

## Bente Präsentation

- **Normalansicht:** Folienleiste mit Miniaturen (per Ziehen sortierbar) und Gliederung, Folie in der Mitte, Notizen darunter, Aufgabenbereich rechts. Dazu die Foliensortierung.
- **Folienlayouts:** Titelfolie, Titel und Text, Nur Titel, Leer, Titel und zwei Spalten.
- **Objekte:** Textfelder mit Formatierung und Aufzählungsebenen (Tab/Umschalt+Tab), AutoFormen (Rechteck, abgerundetes Rechteck, Ellipse, Dreieck, Blockpfeil, Linie, Pfeil), Grafiken.
- **Bearbeiten:** Verschieben und Größe ändern, Ausrichten, Reihenfolge, Kopieren/Einfügen, Strg+D, Rückgängig.
- **Gestaltung:** 11 eigene Foliendesigns, Hintergrundfarbe pro Folie, 4:3 oder 16:9 (Seite einrichten).
- **Bildschirmpräsentation:** F5 von Anfang, Umschalt+F5 ab aktueller Folie. Es gibt 10 animierte Folienübergänge, automatisches Weiterschalten nach Sekunden und schwarzen/weißen Bildschirm.
- **Dateien:** eigenes Format `.bpx`; PowerPoint-Dateien `.pptx` öffnen und speichern (Texte, Formen, Bilder, Hintergründe, Notizen, Übergänge); Export als PNG-Bilder.
- **Drucken:** Folien, Handzettel (1–9 pro Seite), Notizenseiten, Gliederung; mit Seitenansicht.

Nicht enthalten sind Drehen, Gruppieren, Tabellen, Diagramme und SmartArt. Beim pptx-Import werden diese Elemente ausgelassen.

## Rechtschreibprüfung (Bente Text)

- **Während der Eingabe:** Unbekannte Wörter erhalten eine rote Wellenlinie. Ein Rechtsklick darauf zeigt Vorschläge sowie „Alle ignorieren“ und „Zum Wörterbuch hinzufügen“.
- **Dialog (F7 oder Extras → Rechtschreibung):** Einmal ignorieren, Alle ignorieren, Zum Wörterbuch hinzufügen, Ändern, Alle ändern.
- **Sprachen:** Deutsch (Deutschland), Deutsch (Österreich), Deutsch (Schweiz) – umschaltbar unter Extras → Sprache.
- **Statusleiste:** zeigt Sprache und Fehleranzahl. Ein Doppelklick auf die Fehleranzahl springt zum nächsten Fehler.
- **Eigene Wörter:** werden in `%APPDATA%\BenteOffice\benutzer.dic` gespeichert und lassen sich unter Extras → Rechtschreiboptionen → Benutzerwörterbuch verwalten.
- **Technik:** Hunspell-Wörterbücher igerman98 (wie in LibreOffice und Firefox, Lizenz GPL 2/3, siehe `dictionaries/LIZENZ.txt`), eingelesen mit der verwalteten Bibliothek WeCantSpell.Hunspell. Es wird keine Internetverbindung benötigt.
- **Bente Mail:** Im Nachrichtenfenster prüft die in Windows eingebaute Rechtschreibprüfung (Windows 8 und neuer).

Weitere Sprachen: Legen Sie `xx_YY.dic` und `xx_YY.aff` in den Ordner `Woerterbuecher` neben `BenteText.exe`. Englisch (`en_US`, `en_GB`) wird automatisch erkannt.

## Bauen

Voraussetzungen (eine der beiden):

- **Visual Studio 2019 oder 2022** mit der Workload „.NET-Desktopentwicklung“ und dem Zielpaket für .NET Framework 4.8, oder
- **.NET SDK 6 oder neuer** (das SDK baut auch `net48`-Projekte; die Referenzassemblys kommen per NuGet).

Vorgehen:

1. Öffnen Sie `BenteOffice.sln` in Visual Studio und wählen Sie *Erstellen → Projektmappe erstellen*.
   Alternativ führen Sie `build.cmd` aus: Das baut alles im Release-Modus und legt einen fertigen Ordner `dist\` an.
2. Starten Sie `dist\BenteOffice.exe` oder die einzelnen Programme direkt.

Zur Laufzeit wird nur das **.NET Framework 4.8** benötigt. Ab Windows 10 1903 ist es bereits enthalten.

## Installation (Setup)

`BenteOffice-Setup-<Version>.exe` installiert alle Programme nach `C:\Program Files\Bente Office`. Dafür sind Administratorrechte nötig.

- **Komponenten:** Bente Text, Bente Tabelle und Bente Mail lassen sich einzeln auswählen. Optional legt das Setup Desktop-Verknüpfungen an und trägt die Programme unter „Öffnen mit“ ein. Ihre Standardprogramme bleiben dabei unverändert.
- **Startmenü und Deinstallation:** Das Setup legt einen Startmenü-Ordner und einen Eintrag unter „Apps & Features“ an. Darüber können Sie Bente Office wieder entfernen; persönliche Einstellungen löscht die Deinstallation nur auf Nachfrage.
- **Voraussetzungen:** Das Setup prüft, ob das .NET Framework 4.8 vorhanden ist, und bietet sonst den Download an.
- **Stille Installation** (z. B. per Gruppenrichtlinie oder Softwareverteilung): `BenteOffice-Setup-1.0.0.exe /S` (optional `/D=C:\Pfad` als letzter Parameter); stille Deinstallation: `"C:\Program Files\Bente Office\Deinstallieren.exe" /S`.

Das Setup ist nicht digital signiert. Beim ersten Start kann Windows SmartScreen deshalb warnen („Weitere Informationen → Trotzdem ausführen“).

### Setup selbst erstellen

Benötigt wird zusätzlich [NSIS 3](https://nsis.sourceforge.io).

- **Windows:** `installer\build-installer.cmd` per Doppelklick oder mit Versionsnummer (`installer\build-installer.cmd 1.0.8`). Das Skript prüft, ob .NET SDK und NSIS 3 vorhanden sind, und schreibt ein Protokoll nach `installer\build.log`.
- **Linux:** `installer/build-installer.sh 1.0.0` (Pakete `dotnet-sdk-8.0` und `nsis`)

Das Ergebnis liegt in `installer\output\`.

## Bente Mail mit Exchange 2010 einrichten

Bente Mail verbindet sich über die **Exchange Web Services (EWS)**, die Exchange 2010 auf dem Clientzugriffsserver unter `https://<server>/EWS/Exchange.asmx` bereitstellt.
Ein Outlook-Profil, MAPI oder eine POP3/IMAP-Freigabe ist nicht nötig.

Beim ersten Start erscheint der Dialog **„E-Mail-Konto – Microsoft Exchange Server“**:

| Feld | Hinweis |
|---|---|
| E-Mail-Adresse | primäre SMTP-Adresse des Postfachs |
| Benutzername | `DOMÄNE\benutzer` oder `benutzer@domäne.local`; ist das Feld leer, wird die E-Mail-Adresse verwendet |
| Kennwort | wird mit der Windows-DPAPI verschlüsselt (nur für Ihr Windows-Konto lesbar) |
| Windows-Anmeldung | auf Domänen-PCs ohne Kennworteingabe (NTLM/Kerberos) |
| AutoErmittlung | findet den Server automatisch (Autodiscover); funktioniert das nicht, Haken entfernen und Server eintragen |
| Server / EWS-URL | z. B. `mail.firma.de`; daraus wird `https://mail.firma.de/EWS/Exchange.asmx` |
| Exchange-Version | „Automatisch“ probiert Exchange 2010 SP2/SP3, dann SP1, dann RTM |
| Zertifikatsfehler ignorieren | nur für interne Server mit selbstsigniertem Zertifikat |

Mit **„Kontoeinstellungen testen“** prüfen Sie die Verbindung, bevor Sie speichern.

### Funktionen

**E-Mail**

- Ordnerbaum mit Favoriten, fett gedruckten Ordnern und der Anzahl ungelesener Nachrichten
- Neuen Ordner anlegen, umbenennen, löschen und leeren
- Zweizeilige Nachrichtenliste, gruppiert nach „Heute“, „Gestern“, „Letzte Woche“ …; Anordnung nach Datum, Von, Betreff, Wichtigkeit, Kennzeichnung oder Anlagen
- Lesebereich rechts, unten oder ausgeschaltet
- HTML-Nachrichten mit eingebetteten Bildern. Externe Bilder werden wie in Office 2003 zunächst blockiert.
- Anlagen öffnen und speichern; vor ausführbaren Dateien erscheint eine Warnung
- Neu, Antworten, Allen antworten und Weiterleiten mit HTML-Editor (Schrift, Farben, Listen, Links), Signatur, Anlagen per Dialog oder Drag & Drop, Wichtigkeit sowie Lese- und Übermittlungsbestätigung
- Namen überprüfen (Strg+K) gegen die globale Adressliste, Adressbuch und automatische Vervollständigung
- Entwürfe speichern und später fortsetzen
- Verschieben und Kopieren per Drag & Drop oder Dialog; Kennzeichnung zur Nachverfolgung; gelesen/ungelesen markieren
- Suchen im aktuellen Ordner über den Exchange-Suchindex
- Speichern als `.eml`
- Besprechungsanfragen annehmen, mit Vorbehalt annehmen oder ablehnen
- Senden/Empfangen (F9) und automatische Abfrage (Intervall einstellbar); Desktop-Benachrichtigung im Infobereich

**Kalender**

- Ansichten Tag, Arbeitswoche, Woche und Monat; Datumsnavigator und mehrere Kalenderordner
- Termine und Besprechungen mit Teilnehmern (Einladungen werden über Exchange versendet)
- Terminserien (täglich, wöchentlich, monatlich, jährlich)
- Erinnerungen mit „Erneut erinnern“; Absagen und Ablehnen

**Kontakte und Aufgaben**

- Kontakte: Telefonliste oder Adresskarten, Buchstabenleiste, Bearbeiten, „Neue Nachricht an Kontakt“
- Aufgaben: Fälligkeit, Status, Priorität, % erledigt, Erinnerung; schnelles Anlegen und Abhaken

**Extras**

- Abwesenheits-Assistent (intern und extern, optional mit Zeitraum)
- Optionen: Abfrageintervall, Signatur, Schriftart, Bilder blockieren, Benachrichtigungen

### Exchange hinter einem Webportal (Ory, SSO, NGINX)

Wenn ein Reverse-Proxy (z. B. NGINX mit Ory Kratos/Oathkeeper) Exchange erst nach einer Anmeldung im Browser freigibt, übernimmt das der integrierte Browser von Bente Mail:

1. Öffnen Sie *Extras → E-Mail-Konten*, tragen Sie unter *Server / EWS-URL* die Adresse ein (z. B. `mail.firma.de`) und aktivieren Sie **„Vor dem Zugriff am Webportal anmelden“**.
2. **Anmeldeadresse:** Leer lassen öffnet `https://<Server>/owa/`; NGINX leitet dann selbst zum Portal weiter. Alternativ tragen Sie die Login-Seite des Portals ein.
3. **Cookie-Namen (optional):** z. B. `ory_kratos_session`. Ist der Name eingetragen, erkennt Bente Mail die abgeschlossene Anmeldung automatisch. Ohne Eintrag gilt die Anmeldung als abgeschlossen, sobald der Browser nach dem Portal wieder auf dem Exchange-Server landet. Alternativ klicken Sie auf **„Anmeldung übernehmen“**.
4. Bente Mail übernimmt die Sitzungs-Cookies, auch HttpOnly-Cookies, und sendet sie mit jeder Exchange-Anfrage mit. Die Cookies werden verschlüsselt (DPAPI) gespeichert, damit nach einem Neustart keine neue Anmeldung nötig ist, solange die Sitzung gültig ist.
5. Läuft die Sitzung ab (Weiterleitung, 401/403 oder HTML statt Exchange-Antwort), öffnet Bente Mail das Anmeldefenster erneut. Manuell: *Extras → Am Webportal anmelden*.

Die normale Exchange-Anmeldung (Benutzername/Kennwort bzw. Windows-Anmeldung) bleibt zusätzlich bestehen.

**Wenn nach der Portal-Anmeldung „401 Nicht autorisiert“ kommt:** *Extras → Verbindungsdiagnose* (oder „Diagnose…“ im Kontodialog) zeigt für Anfragen ohne Anmeldung, mit Basic, mit NTLM und mit Negotiate, welche Anmeldeverfahren ankommen und ob die Antwort von NGINX oder von Exchange stammt. Häufige Ursachen:

- **Der Proxy ersetzt den `Authorization`-Header**, z. B. durch einen Oathkeeper-Mutator „header“/„id_token“ oder durch `proxy_set_header Authorization …`. Dann erreicht das Kennwort Exchange nie; OWA funktioniert trotzdem, weil es per Formular und Cookie anmeldet.
- **NTLM über NGINX:** NTLM braucht mehrere Anfragen über dieselbe Verbindung. Das erfordert `keepalive` zum Upstream mit `proxy_http_version 1.1` und `proxy_set_header Connection ""`. Zuverlässig gelingt das erst mit NGINX Plus (`ntlm`).
- **Blockliste in nginx:** nginx vergleicht Pfade mit Groß-/Kleinschreibung, IIS nicht. `location ^~ /ews/` sperrt `/EWS/` deshalb nicht. Eine fertige, korrigierte Konfiguration mit veröffentlichtem EWS-Endpunkt hinter dem Gate steht in `docs/nginx/owa-gate-mit-ews.conf` (vollständige Site-Datei als Vorlage mit Platzhaltern, mit nginx getestet).
- **Empfehlung:** Standardauthentifizierung für EWS aktivieren (Exchange-Verwaltungsshell: `Set-WebServicesVirtualDirectory -Identity "SERVER\EWS (Default Web Site)" -BasicAuthentication $true`) und in Bente Mail das Anmeldeverfahren „Standard (Basic)“ wählen. Die Verbindung ist durch HTTPS und die vorgeschaltete Ory-Anmeldung geschützt.
Unter *Extras → Webbrowser* steht der Browser auch für normales Surfen bereit.

Voraussetzung ist die **Microsoft Edge WebView2-Runtime**. Unter Windows 10 und 11 ist sie in der Regel vorinstalliert; sonst gibt es sie bei Microsoft (das Setup weist darauf hin).
Das Browserprofil liegt unter `%LOCALAPPDATA%\BenteOffice\WebView2`.

### Tastenkombinationen (Auswahl)

| Taste | Funktion |
|---|---|
| Strg+N | Neue Nachricht |
| Strg+R / Strg+Umschalt+R | Antworten / Allen antworten |
| Strg+F | Weiterleiten |
| Strg+Q / Strg+U | Als gelesen / ungelesen markieren |
| Strg+E | Suchen |
| F9 | Senden/Empfangen |
| Strg+1 … 4 | E-Mail, Kalender, Kontakte, Aufgaben |
| Entf / Umschalt+Entf | Löschen / endgültig löschen |
| Alt+S (im Nachrichtenfenster) | Senden |

### Fehlersuche

- **Autodiscover schlägt fehl:** AutoErmittlung ausschalten und den Servernamen direkt eintragen.
- **„Die zugrunde liegende Verbindung wurde geschlossen“ / SSL-Fehler:** Das Serverzertifikat ist dem PC nicht bekannt. Importieren Sie das Zertifikat in die vertrauenswürdigen Stammzertifizierungsstellen oder aktivieren Sie testweise „Zertifikatsfehler ignorieren“.
- **401 Nicht autorisiert:** Schreiben Sie den Benutzernamen im Format `DOMÄNE\benutzer`.
- **Protokoll:** Wenn „Verbindungsprotokoll schreiben“ aktiv ist, landet der EWS-Verkehr in `%APPDATA%\BenteOffice\ews-trace.log`. Das Protokoll enthält Nachrichteninhalte, aber keine Kennwörter.
- Exchange 2010 RTM ohne Service Pack wird unterstützt. `Ordner leeren` nutzt aber erst ab SP1 die schnelle Serverfunktion.

## Projektstruktur

```
BenteOffice.sln
src/
  BenteOffice.Common/    gemeinsame Bibliothek: Farbschemata, Renderer, Symbole, Navigationsbereich, Aufgabenbereich …
  BenteOffice.Text/      Bente Text
  BenteOffice.Calc/      Bente Tabelle
  BenteOffice.Presentation/  Bente Präsentation
  BenteOffice.Mail/      Bente Mail (Exchange/ = EWS-Zugriff, UI/ = Oberfläche)
  BenteOffice.Launcher/  Startfenster
```

Alle Symbole werden zur Laufzeit gezeichnet (`IconFactory`). Es gibt deshalb keine Bilddateien, und auch keine Grafiken oder Markenzeichen von Microsoft.

Einstellungen liegen unter `%APPDATA%\BenteOffice\` (`mail.xml`, `text.xml`, `theme.txt` …).

## Screenshots

Unter `docs/screenshots/` liegen Aufnahmen aus einem Linux-Testlauf (mono). Unter Windows erscheinen native Steuerelemente und deutsche Datumsangaben.

| | |
|---|---|
| ![Mail Dunkelgrün](docs/screenshots/mail-dunkelgruen.png) | ![Kalender Lila](docs/screenshots/kalender-lila.png) |
| ![Text Lila](docs/screenshots/text-lila.png) | ![Tabelle Bordeaux](docs/screenshots/tabelle-bordeaux.png) |
