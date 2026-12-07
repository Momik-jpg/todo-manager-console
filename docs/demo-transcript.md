# ToDo Manager: Demo zum Mitlesen

Die Ausschnitte stammen aus der Konsole mit `--demo`. Du brauchst nichts zu
installieren, um den Ablauf hier anzusehen. Alle Aufgaben sind Beispiele.

## Auch erledigte Aufgaben finden

Wähle `2` und suche nach `Testlauf`:

```text
Suchbegriff: Treffer: 1 (0 offen, 1 erledigt).
3. [Erledigt] Testlauf exportieren | Beispieldaten für die Demo
```

Wähle stattdessen `8` mit demselben Begriff. Die Aufgabe ist erledigt und
erscheint deshalb nicht in der Suche nach offenen Aufgaben:

```text
Suchbegriff (Enter zeigt alle offenen ToDos): Keine passenden offenen ToDos gefunden.
```

## Eine Aufgabe anlegen und wiederfinden

Wähle `3`. Gib `Chemie üben 🧪` als Titel und `Ionen und Bindungen` als
Beschreibung ein. Suche danach mit `8` nach `Chemie`:

```text
Titel: Beschreibung (optional): ToDo wurde erstellt.
Suchbegriff (Enter zeigt alle offenen ToDos): Treffer: 1 (1 offen, 0 erledigt).
1. [Offen   ] Chemie üben 🧪 | Ionen und Bindungen
```

Nach `7` und einem Neustart derselben Demo findet die Suche nach `Chemie`
nichts: Die Demo speichert keine Änderungen.

Wer selbst testen möchte, findet in der [Paket-Anleitung](demo-package.md)
den Startbefehl ohne SDK. Das GitHub-CI-Paket ist eine Vorschau, kein Release.
