# Robo-Lite – APK-Updates

## Einfach starten

- Für die Türsteuerung tippe auf **Manusa eSAT 2.0 einrichten**. Tippe auf **Von APKPure herunterladen** oder **Eigene Datei oder Link verwenden**. Für eine andere App wähle **Andere App installieren**.
- Ist die App schon eingerichtet? Tippe auf die Taste mit dem Namen der App oder auf ihr Symbol auf dem Desktop.
- Liegt `Manusa-eSAT.apk` im selben Ordner wie der Installer? Dann bietet Robo-Lite dir die Datei direkt an. Entpacke ein ZIP vorher vollständig.
- Hast du eine Datei? Tippe auf den **Ordner** und wähle die Datei.
- Hast du einen Link? Kopiere den Link. Tippe auf die **Kette** und dann auf **Link einfügen**.
- Prüfe, von wem die App kommt. Tippe nur bei einer vertrauten Quelle auf **App einrichten**. Lies die Hinweise zu den Lizenzen und bestätige sie nur, wenn du einverstanden bist.
- Tippe am Ende auf **App öffnen**. Danach findest du auf dem Desktop das Symbol der App.

## Fortschritt und Verbindungsabbrüche

Die Einrichtung zeigt vier Aufgaben als Liste: App herunterladen, Android herunterladen, Android starten und App installieren. Ein Häkchen bedeutet fertig, ein drehender Kreis bedeutet, dass die Aufgabe gerade läuft. Mehrere Aufgaben können gleichzeitig laufen. Der Balken gilt für die ganze Einrichtung. Beim eSAT-Download von APKPure bestätigst du zuerst die Android-Lizenz. Danach lädt und startet Robo-Lite Android, während die App-Datei geladen wird und auf deine Bestätigung wartet. Die Prozentzahl und die ungefähre Restzeit im Text gelten für den laufenden Download. Wartet Robo-Lite auf eine Antwort oder ist alles fertig, blinkt das Symbol in der Taskleiste, wenn du gerade ein anderes Programm verwendest. Während der Einrichtung bleibt der PC wach. Dauert ein Schritt länger als fünf Sekunden, erscheint die bisherige Dauer. Als Vergleich dient, wenn vorhanden, der letzte erfolgreiche Vorgang auf dem PC.

Android wird in kleinen, einzeln geprüften Teilen geladen. Bricht das WLAN ab, versucht Robo-Lite nur die fehlenden Teile rund fünf Minuten lang erneut. Bei der App-Datei gibt es bis zu fünf neue Versuche. Unterstützt der Server Teilübertragungen mit einer eindeutigen Dateikennung, werden bereits geladene Daten weiterverwendet. Andernfalls startet nur die betroffene Datei neu. Abbrechen oder Schließen verwirft angefangene Dateien. Bereits fertig eingerichtete Komponenten bleiben verfügbar.

## Woher kommen neue eSAT-Versionen?

Richte eSAT zuerst ein. Öffne dann **Einstellungen → Updates …** und wähle **Manusa eSAT 2.0**. Bei einer lokalen Installation ohne eigene Quelle ist **APKPure für eSAT** vorgeschlagen. APKPure ist ein Drittanbieter. Allein durch das Öffnen des Dialogs wird keine Verbindung aufgebaut.

- **Einmal suchen** – Tippe auf **Jetzt bei APKPure suchen**. Ein Fund wird heruntergeladen. Die Installation musst du bestätigen.
- **Regelmäßig suchen** – Aktiviere **Beim Öffnen im Hintergrund suchen und laden** und tippe auf **Speichern**. Beim Speichern übernimmt eine vorhandene Desktop-Verknüpfung die neue Robo-Lite-Version. Schließe dafür vorher eSAT. Die App startet unabhängig von der Prüfung. Nach dem Schließen fragt Robo-Lite vor der Installation. Zum Abschalten entferne den Haken und speichere erneut.
- **Unterwegs** – Bei fehlender Verbindung läuft eSAT in der installierten Version weiter, soweit die App selbst offline funktioniert. Robo-Lite prüft das Tempo am tatsächlichen Download. Nach mindestens zwei Sekunden unter durchschnittlich 128 KiB/s bricht es ab. Die manuelle Suche meldet dann Fehler 73. Auch mit Mobilfunk können Datenkosten entstehen.
- **Datenverbrauch** – Ein bekannter ETag spart den Download einer unveränderten APK. Bei einer Änderung oder fehlendem ETag kann die komplette Datei übertragen werden. Unfertige oder abgelehnte Updates werden verworfen. Bei der nächsten Suche beginnt der Download erneut.

APKPure kann hinter Manusa zurückliegen oder den Download ändern. Nur eine einzelne APK mit passender Paket-ID und höherem Versionscode kommt infrage. Android prüft beim Update die Signatur. Für eine eigene Quelle wähle **Direkter APK-Link**. Ein Play-Store-Link ist keine Download-Adresse.

## Einstellungen und Updates

Tippe auf **Einstellungen**. Dort kannst du auch den Namen der App ändern, bevor du sie einrichtest.


1. Starte den neuen Installer. Wenn du bereits eine ältere Verknüpfung hast, schließe die App und richte sie einmal mit demselben Android-Profil, derselben APK oder einer neueren Version und demselben Namen ein. Unter „Android +“ kannst du das Profil auswählen.
2. Gib unter „APK-Datei oder HTTPS-Link“ einen Link ein oder wähle eine lokale APK. Klicke auf „Updates …“. Wähle bei Bedarf oben „Neue Einrichtung“.
3. Wähle die Quelle und klicke auf „Speichern“. Bei einer lokalen APK kannst du eine separate Update-Adresse angeben. Ohne Adresse bleibt die App lokal.
4. Klicke auf „APK installieren“ und danach auf „Verknüpfen und öffnen“. Erst dann speichert die Einrichtung das Profil dauerhaft.
5. Für spätere Änderungen öffne den Installer, tippe auf „Einstellungen“ und dann auf „Updates …“ und wähle oben die eingerichtete App. „Jetzt nach Updates suchen“ prüft die angezeigte Quelle und fragt vor der Installation nach. Schließe dafür zuerst das App-Fenster.

## Welche Adresse ist geeignet?

- **Direkter APK-Link** – Ein stabiler HTTPS-Link, der immer die aktuelle Einzel-APK liefert. Ein Link mit festem Versionsnamen bleibt oft auf dieser Version. Ohne ETag kann die vollständige APK bei jedem Start heruntergeladen werden.
- **GitHub Releases** – Die öffentliche Projektadresse wie `https://github.com/appium/android-apidemos`. Verwendet das aktuelle reguläre Release. Bei mehreren APKs muss der Dateifilter genau eine auswählen, etwa `*release.apk`. Das Sternchen steht für eine beliebige Zeichenfolge.
- **JSON-Datei** – Eine HTTPS-Adresse, die ein Objekt wie dieses liefert. Für Adressen ohne Endung .json die Quelle manuell auswählen.

```json
{
  "versionCode": 44,
  "url": "https://example.org/downloads/app-44.apk"
}
```

Der ganzzahlige versionCode muss der internen Android-Version der APK entsprechen. Optional kann ein Feld sha256 mit den 64 hexadezimalen Zeichen der SHA-256-Prüfsumme hinzugefügt werden. Veröffentliche erst die APK und danach die aktualisierte JSON-Datei.

## Ablauf und Grenzen

Die Suche läuft während der App-Nutzung. Ohne Internet bleibt die installierte App verfügbar. Noch laufende Downloads werden beim Schließen abgebrochen und beim nächsten Start neu versucht. Bei Verbindungsfehlern kannst du die manuelle Suche zur Diagnose verwenden.

Standardmäßig fragt der Launcher nach dem Schließen vor der Installation. Die automatische Installation muss ausdrücklich aktiviert werden. Android prüft die Signatur beim Ersetzen der App. Die App wird dabei nicht deinstalliert. Die Versionsanzeige stammt von der letzten durch diesen Launcher bestätigten Installation. Änderungen außerhalb des Launchers können die Anzeige veralten lassen.

Verwende nur vertrauenswürdige Quellen. Die URL wird unter `%LOCALAPPDATA%\RoboLite\Updates` gespeichert. Ältere Installationen verwenden weiterhin `%LOCALAPPDATA%\DoorAppLite\Updates`. Verwende keine Links mit geheimen Zugangsdaten. Play-Store-Seiten, beliebige HTML-Seiten, aufgeteilte Pakete und private GitHub-Projekte werden nicht unterstützt.

Die Updates betreffen die Android-App. Die Lizenzbedingungen der gewählten Android-Laufzeit gelten weiterhin, insbesondere beim gewerblichen Einsatz.
