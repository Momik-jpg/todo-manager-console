# ToDo Manager: CI-Vorschau

Dieses Paket ist ein Testbuild aus GitHub Actions, kein veröffentlichter Release.
Du brauchst die [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0), aber kein SDK.

Entpacke das Archiv und öffne ein Terminal im entpackten Ordner:

```text
dotnet TodoManagerConsole.dll --demo
```

Die Demo zeigt nur fiktive Aufgaben und verwirft Änderungen beim Beenden.
Zum gezielten Testen einer eigenen Testdatei:

```text
dotnet TodoManagerConsole.dll --storage ./synthetic.json
```

Bei Änderungen am App-Code, Projekt oder Paket erstellt die CI die Vorschau neu und prüft dasselbe Paket auf Windows und Linux. Sie testet die flüchtige Demo und das Speichern in einer separaten Datei mit Unicode-Pfad. Die Pfadanzeige mit `--show-storage` darf dabei noch keine Dateien oder Ordner anlegen. `SHA256SUMS.txt` enthält die einzelnen Dateiprüfsummen.
