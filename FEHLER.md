# Fehlernummern

Suche mit Strg + F nach **Fehler 57** oder einer anderen Nummer.
Die ersten beiden Zeilen stehen in der App. Die Notiz darunter hilft bei der Fehlersuche.
Das [JSON-Verzeichnis](errors.json) verwendet die Nummer als Schlüssel.

## Fehler 10

**Der Link stimmt nicht.**<br>
Kopiere den ganzen Link mit https:// am Anfang.

`Link` · Ungültige HTTPS-Adresse oder eingebettete Anmeldedaten.

## Fehler 11

**Es ist kein Link kopiert.**<br>
Kopiere den Link. Tippe dann auf „Link einfügen“.

`Clipboard` · Zwischenablage leer oder nicht lesbar.

## Fehler 12

**Die App-Datei fehlt.**<br>
Wähle die Datei vom Hersteller oder gib den Link ein.

`Source` · Lokale Quelle fehlt oder hat nicht die Endung .apk.

## Fehler 13

**Dieser Name ist nicht erlaubt.**<br>
Wähle einen kurzen Namen mit Buchstaben und Zahlen.

`Name` · Windows-Gerätename, unzulässige Zeichen oder mehr als 60 Zeichen.

## Fehler 14

**Den Namen gibt es schon.**<br>
Gib der App in den Einstellungen einen anderen Namen.

`NameTaken` · Vorhandene Verknüpfung verweist auf ein anderes Ziel.

## Fehler 15

**Das Symbol fehlt auf dem Desktop.**<br>
Öffne die Einrichtung noch einmal. Prüfe den App-Namen.

`Shortcut` · Verknüpfung ungültig oder Desktop bzw. Startmenü nicht beschreibbar.

## Fehler 16

**Windows kann nicht vorlesen.**<br>
Prüfe den Ton und die deutsche Stimme in Windows.

`Voice` · Lokale deutsche SAPI-Stimme oder Audioausgabe nicht verfügbar.

## Fehler 17

**Der Browser öffnet sich nicht.**<br>
Öffne developer.android.com/studio/terms im Browser.

`Browser` · Windows konnte den Link zu den SDK-Bedingungen nicht öffnen.

## Fehler 20

**Keine Verbindung zum Anbieter.**<br>
Prüfe das Internet. Versuche es noch einmal.

`Connection` · DNS-Auflösung oder Verbindungsaufbau fehlgeschlagen.

## Fehler 21

**Der Anbieter antwortet zu langsam.**<br>
Versuche es in ein paar Minuten noch einmal.

`Timeout` · Zeitüberschreitung beim Abrufen der Daten.

## Fehler 22

**Der Link führt ins Leere.**<br>
Bitte den Anbieter um einen neuen Link.

`MissingDownload` · HTTP 404 oder 410.

## Fehler 23

**Der Download ist gesperrt.**<br>
Bitte den Anbieter um einen öffentlichen Link.

`Restricted` · HTTP 401 oder 403, etwa privates Projekt oder Zugriffslimit.

## Fehler 24

**Zu viele Anfragen.**<br>
Warte eine Weile. Versuche es dann noch einmal.

`RateLimit` · HTTP 429.

## Fehler 25

**Die Verbindung ist nicht sicher.**<br>
Prüfe Datum und Uhrzeit. Frage den Anbieter, wenn es wieder passiert.

`UnsafeConnection` · TLS-Verbindung oder Zertifikatsprüfung fehlgeschlagen.

## Fehler 26

**Der Download ist fehlgeschlagen.**<br>
Prüfe den Link und versuche es noch einmal.

`Download` · Sonstiger Netzwerkfehler oder unerwartete Serverantwort.

## Fehler 27

**Der Link leitet zu oft weiter.**<br>
Bitte den Anbieter um einen direkten Link.

`Redirect` · Grenze für HTTP-Weiterleitungen erreicht.

## Fehler 28

**Die Datei ist zu groß.**<br>
Bitte den Anbieter um eine kleinere Datei.

`DownloadSize` · APK über 1 GiB oder Metadaten über 2 MiB.

## Fehler 29

**Der Download ist unvollständig.**<br>
Prüfe das Internet und lade die Datei noch einmal.

`Incomplete` · Dateilänge weicht von der erwarteten Größe ab.

## Fehler 30

**Zu wenig Platz auf dem PC.**<br>
Schaffe Platz auf dem PC. Versuche es dann erneut.

`DiskSpace` · Speicherprüfung oder Windows-Fehler 39 bzw. 112.

## Fehler 31

**Windows verweigert den Zugriff.**<br>
Bitte die Person, die den PC betreut, um Hilfe.

`Permission` · Zugriff auf Datei, Ordner oder Programm verweigert.

## Fehler 32

**Die Datei wird gerade benutzt.**<br>
Schließe die App und versuche es noch einmal.

`FileBusy` · Windows meldet eine gesperrte Datei.

## Fehler 33

**Eine Datei fehlt.**<br>
Öffne die Einrichtung und wähle die App erneut aus.

`MissingFile` · Datei, Pfad oder benötigtes Programm nicht gefunden.

## Fehler 34

**Windows kann die Datei nicht lesen oder speichern.**<br>
Prüfe den Speicherplatz und versuche es noch einmal.

`FileAccess` · Sonstiger Ein- oder Ausgabefehler.

## Fehler 35

**Die Einrichtung konnte die Dateien nicht entpacken.**<br>
Prüfe den freien Platz und starte die Einrichtung erneut.

`Unpack` · Archiv beschädigt, unerwarteter Paketinhalt oder Entpacken fehlgeschlagen.

## Fehler 36

**Die Datei hat die Prüfung nicht bestanden.**<br>
Verwende sie nicht. Bitte den Anbieter um eine neue Datei.

`Integrity` · SHA-256 stimmt nicht mit dem erwarteten Wert überein.

## Fehler 37

**Eine Windows-Funktion fehlt.**<br>
Bitte die PC-Betreuung, die Virtualisierung einzuschalten.

`Virtualization` · Virtualisierung im UEFI oder Windows-Hypervisor-Plattform fehlt. DISM prüfen.

## Fehler 38

**Windows hat die Änderung nicht erlaubt.**<br>
Bitte die PC-Betreuung, die Einrichtung zu übernehmen.

`Elevation` · Administratorbestätigung abgelehnt oder abgebrochen.

## Fehler 40

**Teile von Android fehlen.**<br>
Starte die Einrichtung noch einmal.

`Tools` · Android SDK oder Plattform-Tools fehlen.

## Fehler 41

**Das gewählte Android fehlt.**<br>
Wähle in den Einstellungen ein anderes Android aus.

`Profile` · Android-Profil ungültig oder nicht verfügbar.

## Fehler 42

**Android ist noch beschäftigt.**<br>
Schließe das andere App-Fenster und warte kurz.

`ProfileBusy` · Exklusive Profilsperre bereits belegt.

## Fehler 43

**Android antwortet nicht.**<br>
Schließe die App. Warte kurz und öffne sie erneut.

`AndroidTimeout` · ADB-Kommando hat das Zeitlimit überschritten.

## Fehler 44

**Android konnte den Auftrag nicht ausführen.**<br>
Starte die App neu. Nenne bei Rückfragen diese Nummer.

`AndroidCommand` · ADB-Kommando fehlgeschlagen, kein genauerer Status erkannt.

## Fehler 45

**Die Anschlussnummer stimmt nicht.**<br>
Bitte die PC-Betreuung, die Nummer zu prüfen.

`Port` · Lokaler ADB-Port muss zwischen 1 und 65535 liegen.

## Fehler 46

**Das andere Android ist nicht erreichbar.**<br>
Starte es und prüfe die Anschlussnummer.

`LocalAndroid` · Verbindung mit lokalem ADB-Endpunkt fehlgeschlagen.

## Fehler 47

**Android startet nicht.**<br>
Starte den PC neu. Öffne dann die App.

`Boot` · Emulator unerwartet beendet. Virtualisierung und Profil prüfen.

## Fehler 48

**Android braucht zu lange zum Starten.**<br>
Starte den PC neu und versuche es noch einmal.

`BootTimeout` · Android hat den Start vor Ablauf des Zeitlimits nicht bestätigt.

## Fehler 49

**Das App-Fenster öffnet sich nicht.**<br>
Starte die App erneut. Frage bei Bedarf den Hersteller.

`Window` · scrcpy-Start oder Anzeige fehlgeschlagen. Zweitbildschirm, Grafik und Audio prüfen.

## Fehler 50

**Android konnte die App nicht installieren.**<br>
Bitte den Hersteller um eine passende App-Datei.

`Install` · Installation fehlgeschlagen, kein genauerer Paketstatus erkannt.

## Fehler 51

**Die neue Datei passt nicht zur installierten App.**<br>
Lösche die App nicht. Frage den Hersteller nach dem richtigen Update.

`Signature` · Android lehnt die Signatur beim Ersetzen der App ab.

## Fehler 52

**In Android ist zu wenig Platz.**<br>
Bitte die PC-Betreuung, den Speicher von Android zu prüfen.

`AndroidSpace` · INSTALL_FAILED_INSUFFICIENT_STORAGE im Android-Profil.

## Fehler 53

**Die Datei ist älter als die App.**<br>
Behalte die installierte App oder hole die neueste Datei.

`OlderVersion` · Android verweigert ein Downgrade.

## Fehler 54

**Diese App passt nicht zu diesem Android.**<br>
Bitte den Hersteller um eine passende Version.

`Incompatible` · CPU-Architektur oder Android-Version nicht unterstützt.

## Fehler 55

**Android findet die App nicht.**<br>
Richte die App noch einmal ein.

`NotInstalled` · Installierter Versionscode im gewählten Profil nicht ermittelbar.

## Fehler 56

**Die App besteht aus mehreren Teilen.**<br>
Bitte den Hersteller um eine einzelne App-Datei.

`Split` · Split-APK statt eigenständig installierbarer APK.

## Fehler 57

**Die App-Datei funktioniert nicht.**<br>
Wähle eine andere Datei vom Hersteller.

`InvalidApk` · APK-Archiv oder AndroidManifest.xml fehlt, ist beschädigt oder nicht lesbar. Auch eine Webseite statt APK kann die Ursache sein.

## Fehler 58

**Die App lässt sich nicht erkennen.**<br>
Bitte den Hersteller um die richtige App-Datei.

`PackageId` · Paketname fehlt oder ist ungültig.

## Fehler 59

**Die Versionsnummer ist nicht lesbar.**<br>
Bitte den Hersteller um eine neue App-Datei.

`VersionCode` · Ungültiger versionCode im Manifest.

## Fehler 60

**Die Update-Einstellungen sind unvollständig.**<br>
Prüfe den Link unter „Updates“.

`UpdateSettings` · Fehlende oder ungültige Quelle, falsches Update-Profil.

## Fehler 61

**Die Projektadresse stimmt nicht.**<br>
Kopiere den Link zur Startseite des GitHub-Projekts.

`Repository` · Erwartet https://github.com/Anbieter/Projekt.

## Fehler 62

**Es gibt mehrere App-Dateien.**<br>
Gib unter „Updates“ den passenden Dateinamen ein.

`Ambiguous` · Mehr als ein GitHub-Asset entspricht dem APK-Filter.

## Fehler 63

**Die passende Datei fehlt.**<br>
Prüfe den Dateinamen unter „Updates“.

`NoAsset` · Keine passende APK im aktuellen GitHub-Release.

## Fehler 64

**Die Update-Liste ist nicht lesbar.**<br>
Prüfe den Update-Link oder frage den Anbieter.

`Metadata` · Fehlerhafte JSON-Daten oder fehlende Angaben im Update-Manifest.

## Fehler 65

**Die Datei hat eine andere Version als angekündigt.**<br>
Bitte den Anbieter, das Update zu prüfen.

`VersionMismatch` · versionCode der APK stimmt nicht mit dem JSON-Manifest überein.

## Fehler 66

**Das Update gehört zu einer anderen App.**<br>
Prüfe den Link unter „Updates“.

`WrongApp` · Paketname der APK weicht vom gespeicherten Paket ab.

## Fehler 67

**Es gibt keine neuere Version.**<br>
Benutze die installierte App weiter.

`NotNewer` · Update-Kandidat fehlt oder ist nicht neuer als die installierte Version.

## Fehler 68

**Das Update konnte nicht bestätigt werden.**<br>
Prüfe die Version unter „Updates“.

`UpdateFailed` · Android hat die erwartete Version nach der Installation nicht bestätigt.

## Fehler 70

**Das ist nicht die eSAT-App.**<br>
Wähle die eSAT-Datei von Manusa.

`NotEsat` · Erwartet wird die Paket-ID com.v2msoft.esat2019. Für eine andere App im Startmenü „Andere App installieren“ wählen.

## Fehler 71

**Das ist ein Link zum Play Store.**<br>
Bitte den Hersteller um die App-Datei oder einen direkten Downloadlink.

`PlayStore` · Eine Google-Play-Seite enthält keine installierbare Einzel-APK. Robo-Lite lädt keine Apps aus dem Play Store.

## Fehler 72

**Die Kontaktseite öffnet sich nicht.**<br>
Schreibe an manusa@manusa.com und frage nach eSAT.

`ManusaContact` · Die Manusa-Kontaktseite konnte im Standardbrowser nicht geöffnet werden.

## Fehler 73

**Das Internet ist zu langsam für das Update.**<br>
Du kannst eSAT weiter nutzen. Versuche es später mit besserem WLAN.

`SlowInternet` · Robo-Lite bricht den APKPure-Download nach mindestens zwei Sekunden unter durchschnittlich 128 KiB/s ab. Die installierte Version bleibt erhalten.

## Fehler 74

**Die eSAT-Datei bei APKPure hat sich geändert.**<br>
Wähle eine eigene Datei von Manusa oder lade die neueste Ausgabe von Robo-Lite.

`EsatChanged` · Für die Ersteinrichtung stimmt der SHA-256-Wert des Downloads nicht mit der getesteten APK überein. Die Datei wurde nicht installiert.

## Fehler 99

**Etwas ist schiefgegangen.**<br>
Versuche es erneut. Nenne bei Rückfragen diese Nummer und den letzten Schritt.

`Unknown` · Unerwarteter Fehler ohne spezifische Zuordnung.
