# ToDo Manager: CI-Vorschau

Die Vorschau ist ein Testbuild aus GitHub Actions. Zum Start genügt die
[.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

1. Melde dich bei GitHub an und öffne den jüngsten erfolgreichen Lauf für
   `main`. [Portable ToDo demo package](https://github.com/Momik-jpg/todo-manager-console/actions/workflows/demo-package.yml)
2. Lade unter **Artifacts** das Archiv `TodoManager-demo` herunter und
   entpacke es. GitHub hält das Archiv 14 Tage bereit.
3. Öffne ein Terminal im entpackten Ordner und starte die Demo:

   ```text
   dotnet TodoManagerConsole.dll --demo
   ```

Die Demo zeigt nur fiktive Aufgaben und verwirft Änderungen beim Beenden.
Zum gezielten Testen einer eigenen Testdatei:

```text
dotnet TodoManagerConsole.dll --storage ./synthetic.json
```

Falls gerade kein Archiv verfügbar ist, kannst du die Demo mit dem SDK
direkt aus dem Repository starten. [Startanleitung](https://github.com/Momik-jpg/todo-manager-console#start)

Die CI baut die Vorschau, wenn Änderungen am App-Code, Projekt oder Paket in
`main` landen. Unter Windows und Linux prüft sie dasselbe Archiv mit der
flüchtigen Demo und dem Speichern in einer separaten Datei mit Unicode-Pfad.
Die Pfadanzeige mit `--show-storage` legt keine Dateien oder Ordner an.
`SHA256SUMS.txt` enthält die einzelnen Dateiprüfsummen.
