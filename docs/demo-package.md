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

Die CI prüft genau dieses Paket auf Windows und Linux. `SHA256SUMS.txt` enthält die einzelnen Dateiprüfsummen.
