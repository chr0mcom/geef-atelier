# Nächtliches Backup mit restic unter Linux einrichten

Ein zuverlässiges Backup muss nicht kompliziert sein. Mit restic, einem passwortgeschützten Repository und einem Cron-Eintrag lässt sich die Datensicherung klar strukturiert, reproduzierbar und wartungsarm einrichten. Diese Anleitung führt Schritt für Schritt durch die Einrichtung eines nächtlichen Backups, einschließlich Aufbewahrung, Sicherheit und Kontrolle. Der Platzhalter `<QUELLVERZEICHNIS>` steht dabei für das Verzeichnis, das tatsächlich gesichert werden soll.

## 1. Voraussetzungen prüfen

Bevor Sie beginnen, sollten restic installiert und Cron einsatzbereit sein. Der ausführende Benutzer benötigt Leserechte für das Quellverzeichnis sowie Schreibrechte für das Repository unter `/mnt/sicherung/restic`. Prüfen Sie außerdem, ob genügend Speicherplatz vorhanden ist und ob das Repository dauerhaft erreichbar bleibt.

Sinnvoll ist eine möglichst klare Trennung von Quelldaten und Sicherung. Ein Repository auf demselben Datenträger schützt zwar vor versehentlichem Löschen, aber nicht vor einem Defekt dieses Datenträgers. Kurz gesagt: Rechte prüfen, Speicher prüfen, Ziel prüfen.

## 2. Passwortdatei vorbereiten und Repository initialisieren

Legen Sie die Passwortdatei `/etc/restic/passwort` an und tragen Sie ein ausreichend langes, zufälliges Passwort ein. Die Datei erhält die Rechte `600`, damit nur ihr Besitzer sie lesen und verändern kann. Bewahren Sie das Passwort zusätzlich sicher auf: Ohne Passwort sind die verschlüsselten Sicherungen nicht wiederherstellbar.

Anschließend werden die notwendigen Umgebungsvariablen gesetzt und das Repository mit `restic init` initialisiert:

```sh
mkdir -p /etc/restic /mnt/sicherung
touch /etc/restic/passwort
chmod 600 /etc/restic/passwort
# Passwort in /etc/restic/passwort eintragen
export RESTIC_REPOSITORY=/mnt/sicherung/restic
export RESTIC_PASSWORD_FILE=/etc/restic/passwort
restic init
```

Die Initialisierung wird nur einmal durchgeführt. Ein erneuter Aufruf ist für den regulären Betrieb nicht erforderlich.

## 3. Das Backup zunächst manuell testen

Bevor ein automatischer Ablauf eingerichtet wird, sollte die Sicherung einmal manuell ausgeführt werden. So lassen sich fehlende Rechte, falsche Pfade oder Probleme mit dem Passwort unmittelbar erkennen. Ersetzen Sie `<QUELLVERZEICHNIS>` durch das gewünschte Verzeichnis:

```sh
export RESTIC_REPOSITORY=/mnt/sicherung/restic
export RESTIC_PASSWORD_FILE=/etc/restic/passwort
restic backup <QUELLVERZEICHNIS>
restic snapshots
restic forget --keep-daily 7 --keep-weekly 4 --keep-monthly 6 --prune
```

Der Befehl `restic backup` erstellt einen Snapshot, während `restic snapshots` die vorhandenen Sicherungen anzeigt. Kontrollieren Sie, ob der Snapshot erscheint und ob keine Fehler gemeldet werden. Erst wenn dieser Test erfolgreich war, sollte die Automatisierung folgen. Der Merksatz lautet: erst sichern, dann prüfen, dann automatisieren.

## 4. Die Aufbewahrung verstehen

Die Aufbewahrung sorgt für einen ausgewogenen Verlauf, ohne dass das Repository unbegrenzt wächst. Mit `--keep-daily 7` bleiben 7 tägliche Sicherungen erhalten, mit `--keep-weekly 4` 4 wöchentliche Sicherungen und mit `--keep-monthly 6` 6 monatliche Sicherungen.

`restic forget` wählt die Snapshots aus, die entsprechend dieser Regeln entfernt werden dürfen. Die Option `--prune` gibt anschließend nicht mehr benötigten Speicherplatz frei. Dadurch werden ältere Daten bereinigt, während neuere und langfristig relevante Sicherungen erhalten bleiben.

Wichtig ist dabei der Unterschied zwischen Sicherung und Aufbewahrung: Das Backup erfasst die Daten, die Aufbewahrung entscheidet über deren Verbleib. Beide Schritte gehören zusammen, erfüllen aber unterschiedliche Aufgaben.

## 5. Den nächtlichen Cron-Eintrag einrichten

Öffnen Sie mit `crontab -e` die Crontab des Benutzers, der das Backup ausführen soll. Tragen Sie die folgende Zeile ein und ersetzen Sie auch hier den Platzhalter durch das Quellverzeichnis:

```cron
30 2 * * * export RESTIC_REPOSITORY=/mnt/sicherung/restic; export RESTIC_PASSWORD_FILE=/etc/restic/passwort; restic backup <QUELLVERZEICHNIS> && restic forget --keep-daily 7 --keep-weekly 4 --keep-monthly 6 --prune
```

Dieser Eintrag startet die Sicherung täglich um 02:30 Uhr. Nur wenn das Backup erfolgreich abgeschlossen wurde, wird anschließend die Aufbewahrung angewendet. Das Passwort steht weiterhin ausschließlich in der Passwortdatei und nicht direkt im Cron-Eintrag.

Da Cron mit einer reduzierten Umgebung arbeitet, müssen restic und alle verwendeten Verzeichnisse auch dort verfügbar sein. Falls die Ausführung fehlschlägt, sind fehlende Suchpfade, unzureichende Rechte und nicht erreichbare Speicher typische Ursachen.

## 6. Sicherheit und Betrieb sauber halten

Die Rechte `600` für `/etc/restic/passwort` sollten erhalten bleiben. Beschränken Sie außerdem den Zugriff auf `/mnt/sicherung/restic` auf die notwendigen Benutzer. Vermeiden Sie es, das Passwort in Befehlen, Skripten oder Protokollen offenzulegen.

Achten Sie darauf, dass während des Backups ausreichend Speicherplatz verfügbar bleibt und dass mehrere sich überschneidende restic-Aufrufe nicht unnötig behindert werden. Eine kurze Dokumentation des Ablaufs hilft später bei Wartung, Fehlersuche und Wiederherstellung. Gerade bei automatisierten Aufgaben gilt: Vertrauen ist gut, Kontrolle ist besser.

## 7. Ausführung und Wiederherstellung kontrollieren

Kontrollieren Sie nach einer automatischen Ausführung mit `restic snapshots`, ob ein neuer Snapshot vorhanden ist. Prüfen Sie zusätzlich die Cron-Protokolle auf Fehler und achten Sie auf Meldungen zu Rechten, Speicherplatz oder Repository-Zugriff.

Führen Sie außerdem regelmäßig eine Testwiederherstellung in ein separates Verzeichnis durch. Vergleichen Sie dabei ausgewählte Dateien mit den Quelldaten. Nur eine erfolgreich getestete Wiederherstellung beweist, dass Backup, Passwort und Repository tatsächlich zusammenpassen.

Damit steht ein nächtliches Backup mit restic bereit: verschlüsselt, automatisiert und mit klar definierter Aufbewahrung. Der wichtigste Merksatz bleibt jedoch unverändert: Ein Backup ist nur so gut wie seine Wiederherstellung.