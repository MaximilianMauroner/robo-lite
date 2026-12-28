# Robo-Lite

Windows-Launcher für einzelne Android-Apps mit deutscher Einrichtung und optionalen APK-Updates. Bei der Einrichtung entstehen Verknüpfungen auf dem Desktop und im Startmenü. Die Android-App läuft in einem eigenen Fenster.

**[Fehlernummer nachschlagen](FEHLER.md)** · [Einrichtung und Updates](Updates.md) · [Fehler als JSON](errors.json)

| App auswählen | Start verfolgen |
| --- | --- |
| ![Robo-Lite mit eingerichtetem Manusa eSAT 2.0](docs/screenshots/startseite.png) | ![Die drei Schritte beim Öffnen von eSAT](docs/screenshots/app-start.png) |

## Installation und Entfernung

[Lade RoboLiteSetup.exe herunter](https://github.com/MaximilianMauroner/robo-lite/releases/latest/download/RoboLiteSetup.exe) und wähle **Installieren**. Du findest Robo-Lite danach im Startmenü. Die Installation gilt für das aktuelle Windows-Konto. Die Android-Komponenten werden erst bei Bedarf geladen.

Unter **Windows → Einstellungen → Apps → Installierte Apps** zeigt Robo-Lite ab Version 0.0.4 den geschätzten Gesamtbedarf für Programm, eigene Android-Laufzeit, installierte Apps, App-Daten und gespeicherte Android-Sitzungen. Die Größe wird bei der Einrichtung und beim Beenden neu berechnet. Öffne die Windows-Einstellungen erneut, falls dort noch der alte Wert steht. Bei der Deinstallation wird der gesamte Platz nur frei, wenn du auch die Daten löschst.

Unter **Windows → Einstellungen → Apps → Installierte Apps → Robo-Lite → Deinstallieren** kannst du das Programm und seine Verknüpfungen entfernen. Aktiviere **Auch Android, Apps und App-Daten löschen**, wenn du die lokalen Android-Profile, Apps, Anmeldungen und Update-Einstellungen dauerhaft löschen möchtest. Schließe vorher alle App-Fenster. Externe Android-Geräte, eigene APKs, der heruntergeladene Installer und Windows-Funktionen wie die Hypervisor-Plattform bleiben erhalten.

## Manusa eSAT 2.0

Wähle **Manusa eSAT 2.0 einrichten**. Über **Von APKPure herunterladen** beziehst du eSAT vom Drittanbieter. Die Installation erfordert deine Bestätigung. Beim ersten Download muss die Datei mit der getesteten Version 1.9.7-PROD übereinstimmen. Das ist kein unabhängiger Herkunftsnachweis. Bei Fehler 74 verwende eine eigene Datei von Manusa. Für andere Apps wähle **Andere App installieren**. Eine vom Hersteller bezogene Einzel-APK kannst du als `Manusa-eSAT.apk` neben `RoboLiteSetup.exe` legen. Nach der Installation startet die Desktop-Verknüpfung die App direkt. eSAT bleibt im Hochformat und wird an die Fenstergröße angepasst. Im Querformat bleiben seitliche Ränder.

Robo-Lite prüft bei der eSAT-Auswahl die Paket-ID `com.v2msoft.esat2019`. Das schützt vor Verwechslungen mit Doorwifi. Die ID allein beweist die Echtheit der Datei nicht. Im Repository ist keine Manusa-APK enthalten. Laut [Manusa bei Google Play](https://play.google.com/store/apps/details?id=com.v2msoft.esat2019&hl=de) ist eine professionelle Lizenz für den Türzugriff nötig. Fragen zu APK und Lizenz beantwortet [Manusa](https://www.manusa.com/de/kontakt).

Unter **Einstellungen → Updates …** kannst du für die installierte eSAT-App [bei APKPure nach Updates suchen](Updates.md). Die Hintergrundsuche ist beim eSAT-Knopf standardmäßig aus. Vor der Installation eines APKPure-Updates fragt Robo-Lite immer nach.

## Fenster und Fehlerdiagnose

Beim Öffnen aus Robo-Lite erscheint der Fortschritt im selben Fenster. Beim Start über die Desktop-Verknüpfung zeigt sofort ein kleines Fenster dieselben drei Schritte und die Möglichkeit zum Abbrechen. Solange Robo-Lite arbeitet, bewegt sich ein Balken. Kommen beim Download einige Sekunden keine Daten an, steht das dabei. Nach sauberem Schließen öffnet Robo-Lite die gespeicherte Android-Sitzung in wenigen Sekunden. Nach einem Absturz oder leerem Akku startet Android einmal vollständig neu. Das dauert länger und wird angezeigt. Das laufende Fenster und die Verknüpfungen verwenden dieselbe Windows-App-ID pro Android-Profil und App. Wenn Android die letzte Aufgabe auf dem virtuellen Bildschirm beendet, prüft Robo-Lite im eigenen Emulator zweimal, ob dieser Bildschirm leer ist. Anschließend wird das Fenster geschlossen. Beim Speichern kannst du den Hinweis mit dem Fensterkreuz ausblenden.

Bei eSAT ist das Hochformat auf 1280 Pixel Höhe und die Übertragung auf 24 Bilder pro Sekunde begrenzt. Eine aktivierte Hintergrundsuche beginnt frühestens nach acht Sekunden. Wenn Android während der Übertragung einen Hänger oder Absturz der App meldet, speichert Robo-Lite im eigenen Emulator den letzten Hinweis mit Zeitpunkt, Paket-ID und Fehlerart unter `%LOCALAPPDATA%\RoboLite\Android\App-Fehler.txt`. Bei älteren Installationen kann der Ordner `DoorAppLite` heißen. Der Hinweis enthält keine Bildschirminhalte oder Anmeldedaten.

## Hilfe am Telefon

Frage nach der Nummer und dem letzten Schritt. Für [Fehler 57](FEHLER.md#fehler-57) lautet die Meldung „Die App-Datei funktioniert nicht.“ Eine mögliche Ursache ist, dass der Download eine Webseite statt einer APK geliefert hat. Bitte den Nutzer, eine andere Datei vom Hersteller auszuwählen.

Die Nummern gelten für den Launcher. Die Meldungen der Android-App und der Türsteuerung haben eigene Bedeutungen.

### Nummer aus einem anderen Programm abrufen

Die Nummer ist der Schlüssel im [öffentlichen JSON-Katalog](https://raw.githubusercontent.com/MaximilianMauroner/robo-lite/main/errors.json). Mit PowerShell kannst du einen einzelnen Eintrag abrufen.

```powershell
$katalog = Invoke-RestMethod 'https://raw.githubusercontent.com/MaximilianMauroner/robo-lite/main/errors.json'
$katalog.'57'
```

`summary` erklärt das Problem, `action` nennt den nächsten Schritt und `detail` enthält die technische Einordnung. Suche nach `Errors.InvalidApk` im Quellcode, um die zugehörigen Prüfungen zu finden. Der Launcher enthält die Meldungen und braucht zum Anzeigen keinen Internetzugriff.

## Unter Windows bauen

Auf einem Windows-x64-PC mit .NET Framework 4.8 startet dieser Befehl im Projektordner den Build.

```powershell
.\build.cmd test
```

Das erzeugt `RoboLite.exe` und führt die lokalen Tests aus. Für den Installer `RoboLiteSetup.exe` benötigst du zusätzlich NSIS 3 mit `makensis.exe` im Suchpfad. Starte dann `build.cmd release`. Alternativ baut `./build.sh release` mit Mono und NSIS. Das Programm benötigt bei der ersten Einrichtung Internet für fehlende Komponenten. Es werden keine APKs, Android-Systemabbilder oder SDK-Binärdateien mitgeliefert.

## Laufzeit und Grenzen

- Die automatische Einrichtung verwendet Android 14 und benötigt Hardwarevirtualisierung sowie die Windows-Hypervisor-Plattform. Die Downloads umfassen je nach Profil etwa 0,9 bis 1,7 GB. Für die erste Einrichtung müssen 10 GB frei sein, mit der größeren Variante für ARM64-Apps 13 GB. Robo-Lite lädt nur die benötigten Teile der Google-Archive, prüft jeden Teil und entpackt ihn schon während des Downloads. Bei der ersten Einrichtung startet Android bereits, während der Rest seines Systemabbilds noch lädt. Fehlende Teile lädt Robo-Lite dann zuerst. Bricht die Einrichtung ab, verwirft Robo-Lite das unvollständige Abbild. [scrcpy](https://github.com/Genymobile/scrcpy) stellt das Fenster dar.
- Beachte die [Lizenzbedingungen für das Android SDK](https://developer.android.com/studio/terms). Die automatische SDK-Umgebung ist für die Entwicklung vorgesehen. Für den Einsatz beim Kunden muss eine entsprechend lizenzierte Laufzeit verwendet werden. Unter Einstellungen kann eine lokale Android-Umgebung per ADB angebunden werden.
- Ob eine App auf einem zweiten Bildschirm läuft und Geräte im lokalen Netzwerk erkennt, hängt von der jeweiligen App und ihrem Netzwerkzugriff ab. Eine konkrete Türsteuerung wurde nicht geprüft.
- Verwende nur vertrauenswürdige APKs und Links. Keine Zugangsdaten, privaten Downloadlinks oder Kundendaten in öffentliche Issues eintragen.

## Fehlerkatalog pflegen

Bearbeite `errors.json`. Behalte veröffentlichte Nummern und Schlüssel bei und vergib neue Nummern für neue Fehlerursachen. Erzeuge anschließend die C#-Definitionen und die deutsche Übersicht mit Python 3.

```sh
python tools/catalog.py
python tools/catalog.py --check
```

Die Zuordnung von Windows-, Netzwerk- und Android-Fehlern steht in [Errors.cs](Errors.cs). Die Tests benötigen weder eine Internetverbindung noch einen Emulator.
