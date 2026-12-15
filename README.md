# ToDo Manager

Beim Bearbeiten anderer Felder bleiben vorhandene Erstellungs- und Abschlusszeitpunkte mit Zeitzonenoffset und Genauigkeit unverändert. Zeitpunkte mit Offset werden nach ihrem tatsächlichen Zeitpunkt sortiert. Ältere Angaben ohne Zeitzone bleiben unverändert und werden weiterhin nach ihrer ursprünglichen Uhrzeit eingeordnet.

## Kurz erklärt
Der ToDo-Manager ist eine Console-App mit echter Datenspeicherung.  
Aufgaben werden atomar als JSON im lokalen Anwendungsordner gespeichert und beim nächsten Start wieder geladen.
Unter Linux übernimmt das atomare Speichern die Berechtigungsbits einer vorhandenen Aufgabendatei. Neue Aufgabendateien erhalten Lese- und Schreibrechte für ihren Besitzer.

## Was kann das Projekt?
- Aufgaben erstellen, bearbeiten und löschen
- Aufgaben als offen oder erledigt markieren
- Suche über Titel und Beschreibung
- automatische Speicherung im Benutzerprofil: Windows unter `%LOCALAPPDATA%`, Linux unter `$XDG_DATA_HOME` oder `~/.local/share`, jeweils als `TodoManagerConsole/todos.json`
- Schutz der bestehenden Datei, falls ein Speichervorgang fehlschlägt
- Wiederherstellung nach beschädigtem JSON mit Sicherung der Originaldatei

## Beschädigte Datendatei

Bei ungültigem oder leerem JSON wird die Originaldatei unverändert in eine
eindeutige Sicherungsdatei neben `todos.json` verschoben. Die Konsole zeigt den
Sicherungspfad an; danach kann mit einer leeren Liste weitergearbeitet werden.
Auch `null` und Listen, die nur `null` enthalten, werden als beschädigt behandelt. Steht `null` neben vorhandenen Aufgaben, nennt die App die betroffene Position und bricht ab, ohne die Datei zu verschieben oder zu speichern. Gültiges JSON in einem nicht unterstützten Format, etwa ein versionsmarkierter Export oder ein Feld mit einem unerwarteten Werttyp, bleibt am ursprünglichen Pfad. Die App bricht ab und speichert nichts. Bei einem leeren oder fehlenden Titel nennt sie die Position in der JSON-Liste (ab 1). Bei einer doppelten Aufgaben-ID nennt sie beide Positionen, ohne die Datei umzuschreiben.

Die JSON-Datei muss UTF-8 verwenden (mit oder ohne BOM). Erkennt die App UTF-16 oder UTF-32, verschiebt sie das Original nicht. Das gilt mit Byte Order Mark und auch ohne, wenn sich die Datei eindeutig als vollständiges JSON in dieser Kodierung lesen lässt. Speichere zuerst eine separate Kopie als UTF-8 und öffne diese mit `--storage`.

Die Speicherdatei darf höchstens 16 MiB gross sein. Grössere Dateien werden weder geladen noch als beschädigt verschoben. Würde ein Speichervorgang die Grenze überschreiten, bleibt die bisherige Datei unverändert.

Gewöhnliche Lese- und Berechtigungsfehler führen weiterhin zum Abbruch. Wird statt der JSON-Datei ein vorhandenes Verzeichnis angegeben, startet die App nicht mit einer scheinbar leeren Liste.
Schlägt die Sicherung fehl, bleibt Speichern gesperrt, bis die Datei erfolgreich
geladen wurde. Sicherungen werden nicht automatisch gelöscht. Steht in einer lesbaren Datei
eine Aufgabe ohne gültige ID, bricht die App mit der Position des Eintrags ab.
Die Datei bleibt unverändert; prüfe zuerst eine separate Kopie. Enthält eine gültige Datei Aufgabenfelder einer anderen App-Version, stoppt die App ebenfalls. Sie verschiebt die Datei nicht und überschreibt keine unbekannten Felder. Enthält ein Eintrag dasselbe JSON-Feld mehrfach, stoppt die App ebenfalls, statt einen der Werte still zu verwerfen. Umgeleitete Eingaben, Ausgaben und Fehlermeldungen verwenden UTF-8, auch unter Windows. Speichere Skript-Eingaben daher als UTF-8 (mit oder ohne BOM). Ungültige Bytes brechen die umgeleitete Eingabe mit Exitcode 2 ab, statt Ersatzzeichen als Aufgabentext zu speichern. Die Eingabekodierung der interaktiven Konsole bleibt unverändert.

## Projektaufbau
- `Models/`: Domänenobjekte
- `Services/`: Fachlogik und Validierung
- `Storage/`: JSON lesen/schreiben
- `Program.cs`: Menü und Ablaufsteuerung

## Start

Voraussetzung: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Im Repository-Ordner:

```powershell
dotnet run --project 03-todo-manager-console.csproj
```

### Ausprobieren, ohne deine echten Aufgaben anzufassen

```powershell
dotnet run --project 03-todo-manager-console.csproj -- --demo
```

[Demo ohne Installation mitlesen](docs/demo-transcript.md).

Wenn du Befehle aus einer Datei oder Pipe einliest, bleibt die bisherige Ausgabe im Terminal sichtbar. Ein kurzer Lauf mit fiktiven Aufgaben unter Bash:

```bash
printf '1\n\n7\n' | dotnet run --project 03-todo-manager-console.csproj -- --demo
```

Die leere Zeile bestätigt die Rückkehr von der Aufgabenliste zum Menü.

Die Demo öffnet drei fiktive Aufgaben, darunter eine erledigte. Suche zum Beispiel nach «Mathe B24» oder probiere den Statuswechsel. Die Demo liest und schreibt keine Dateien. Änderungen gehen beim Beenden verloren.

Ein erfolgreicher CI-Lauf «Portable ToDo demo package» stellt dasselbe Testpaket für Windows und Linux bereit. [Vorschau ohne SDK starten](docs/demo-package.md).

Für eine separate **dauerhafte** Beispieldatei:

```powershell
dotnet run --project 03-todo-manager-console.csproj -- --storage ./demo/todos.json
```

Lege mit `3` eine Beispielaufgabe an, beende die App mit `7` und starte sie mit demselben Pfad erneut. Mit `2` lässt sich die gespeicherte Aufgabe suchen. Die Suche findet beispielsweise «Prüfung» auch mit «Pruefung» und «Straße» mit «Strasse». Ebenso findet «Economie Geneve» die Wörter «Économie» und «Genève». Titel und Beschreibungen bleiben unverändert. Für die Grenze von 80 Titelzeichen zählt ein Buchstabe mit zusammengefügtem Akzent oder ein zusammengesetztes Emoji als ein Zeichen. Ohne `--storage` erstellt die App bei Bedarf den lokalen Anwendungsordner im Benutzerprofil. Kann sie keinen absoluten Anwendungsordner ermitteln, bricht sie ab, statt Aufgaben im aktuellen Ordner abzulegen. Vor dem Bearbeiten oder Löschen zeigt die Konsole nochmals die gewählte Nummer, Status, Titel und gegebenenfalls die Beschreibung. Das unterscheidet auch gleichnamige Aufgaben. Zeilenumbrüche und Tabulatoren in bereits gespeicherten Texten erscheinen als `\n`, `\r` oder `\t`, damit eine Aufgabe eine Anzeigezeile belegt. Wörtliche Backslashes erscheinen als `\\`, damit sie von Zeilenumbrüchen und Tabulatoren unterscheidbar bleiben. Ein senkrechter Strich im Aufgabentext erscheint als `\|`, damit der Trenner zwischen Titel und Beschreibung erkennbar bleibt. Auch unsichtbare Steuerzeichen für die Schreibrichtung erscheinen als `\u…`; arabische und hebräische Texte sowie zusammengesetzte Emojis bleiben lesbar. Die gespeicherten Texte ändern sich dadurch nicht. Nur `j` oder `ja` bestätigt das Löschen; Enter, Nein oder ein Eingabeabbruch lassen die Datei unverändert. Ein Eingabeabbruch während einer neuen oder bearbeiteten Aufgabe speichert keine unvollständige Änderung; eine bewusst leere Beschreibung ist weiterhin erlaubt. Beim Bearbeiten behält Enter den Titel. Eine bestehende Beschreibung wird nur geleert, wenn du die Rückfrage mit j oder ja bestätigst. Für dieselbe JSON-Datei ist nur eine Sitzung gleichzeitig möglich, damit sie keine Aufgaben einer anderen Sitzung überschreibt. Symbolische Dateiverknüpfungen verwenden dasselbe Ziel und dieselbe Sperre; die Verknüpfung bleibt erhalten. Eine leere `.lock`-Datei bleibt neben der Zieldatei liegen; nach dem Beenden ist die Sperre frei. Hat ein anderes Programm die Datei seit dem Laden geändert oder gelöscht, verweigert der ToDo-Manager den nächsten Speichervorgang und lässt die neueren Daten unangetastet. Starte das Programm dann neu. Die Prüfung ergänzt die App-Sperre, ersetzt aber keine gemeinsame Sperre mit externen Editoren.

Bei der Suche müssen alle eingegebenen Wörter vorkommen. Sie dürfen in beliebiger Reihenfolge über Titel und Beschreibung verteilt sein. Beispiel: «Mathe B24» findet den Titel «Mathematik» mit der Beschreibung «Raum B24». Mit `8` kannst du dieselbe Suche auf offene Aufgaben einschränken. Enter ohne Suchtext zeigt alle offenen Aufgaben; mit `2` können weiterhin auch erledigte Aufgaben gefunden werden. Die Liste zeigt, wie viele ToDos offen oder erledigt sind. Bei der Suche bezieht sich der Zähler nur auf die tatsächlich angezeigten Treffer. Die Treffernummern entsprechen der Gesamtliste, damit du dieselbe Aufgabe danach über ihre Nummer auswählen kannst. Nach einer Änderung kann die Reihenfolge wechseln.

### Ältere ToDos unter Linux übernehmen

Wenn die Liste nach dem Wechsel auf diese Version leer erscheint, suche im früheren **Startordner** der App nach `TodoManagerConsole/todos.json`. Eine ältere Version konnte bei einem noch nicht vorhandenen Profilordner dorthin speichern. Diese Version verwendet `$XDG_DATA_HOME/TodoManagerConsole/todos.json`, normalerweise `~/.local/share/TodoManagerConsole/todos.json`.

Beende beide App-Versionen und sichere die alte Datei ausserhalb des Repositories. Mit `--storage` kannst du eine separate Kopie öffnen und den Inhalt prüfen. Kopiere eine geprüfte Sicherung nur ins Benutzerprofil, wenn dort noch **keine** `todos.json` vorhanden ist. Falls beide Dateien existieren, behalte beide. Die App übernimmt oder überschreibt alte Dateien nicht automatisch.

Alte Aufgaben ohne Erstellungsdatum bleiben auch beim Speichern und Neustart undatiert. In der jeweiligen Statusgruppe stehen sie hinter Aufgaben mit bekanntem Datum.

### Speicherort anzeigen

`TodoManagerConsole --show-storage` zeigt den vollständigen Pfad zur lokalen Aufgaben-Datei.
Mit `--show-storage --storage PFAD` oder `--storage PFAD --show-storage` wird ein ausdrücklich angegebenes Ziel geprüft.
Ein Schalter wie `--demo` wird nicht als Dateiname angenommen. Für einen absichtlich so benannten
Dateinamen verwende einen Pfad wie `./--demo.json` oder einen absoluten Pfad.
Die App liest dabei keine Aufgaben und erstellt weder Ordner noch Sperrdatei.
Eine symbolische Dateiverknüpfung wird wie bei einer normalen Sitzung bis zum Ziel aufgelöst.
Die Vorschau mit `--demo` hat keinen Speicherort.

## Tests

```powershell
dotnet test tests/TodoManagerConsole.Tests/TodoManagerConsole.Tests.csproj
```

Die CI prüft unter Windows und Linux auch das echte Konsolenprogramm mit umgeleiteter Eingabe: Erstellen, Neustart, Suche, eine unveränderte JSON-Datei bei Eingabeabbruch und den Schutz vor parallelen Sitzungen.

## Was ich gelernt habe
- klare Trennung von UI, Logik und Speicher
- Datei-Persistenz in eine laufende App integrieren
- Fehlerbehandlung und atomare Dateispeicherung in Console-Projekten

## Warum im Portfolio?
Das Projekt zeigt, wie ich aus einer einfachen Übung eine alltagstaugliche Anwendung mache.

## Lizenz

Für die eigenen Projektinhalte gilt die [Projektlizenz](LICENSE). Nutzung, Bearbeitung, Weitergabe und Verkauf sind auch kommerziell erlaubt. Pro Anbieter, Projekt und Kalenderjahr sind die ersten CHF 10’000 Umsatz aus der Software abgabefrei. Auf den Umsatz darüber gehen 5 % an die Rechteinhaber. Bei CHF 12’000 Umsatz beträgt die Abgabe CHF 100. Bei der Weitergabe müssen die Namensnennung von Andrin Maag (Momik-jpg), die übrigen Urheberhinweise und der Lizenztext erhalten bleiben. Die Nutzung muss dem anwendbaren Recht entsprechen. Die Bereitstellung erfolgt ohne Gewähr und, soweit gesetzlich zulässig, ohne Haftung.
