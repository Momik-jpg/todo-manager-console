using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace TodoManagerConsole.Tests;

public sealed class ConsoleEntryPointTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"todo-console-{Guid.NewGuid():N}");
    private string StoragePath => Path.Combine(_directory, "demo", "todo file.json");

    [Fact]
    public async Task ListAndSearchSummarizeTheDisplayedTasksAndRefreshAfterStatusChange()
    {
        var result = await RunAsync("1\n\n8\n\n\n2\nTestlauf\n\n5\n1\n\n1\n\n7\n", "--demo");
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("ToDos: 3 (2 offen, 1 erledigt).", result.Out);
        Assert.Contains("Treffer: 2 (2 offen, 0 erledigt).", result.Out);
        Assert.Contains("Treffer: 1 (0 offen, 1 erledigt).", result.Out);
        Assert.Contains("ToDos: 3 (1 offen, 2 erledigt).", result.Out);
    }

    [Fact]
    public async Task DemoSearchesSampleTasksAndDiscardsChangesOnRestart()
    {
        var used = await RunAsync("2\nmathe b24\n\n3\nNur im Demo\nSynthetisch\n\n2\nNur im Demo\n\n7\n", "--demo");
        Assert.Equal(0, used.ExitCode);
        Assert.Contains("Änderungen gehen beim Beenden verloren", used.Out);
        Assert.Contains("Mathematik üben", used.Out);
        Assert.Contains("Nur im Demo", used.Out);
        Assert.Empty(used.Error);

        var reopened = await RunAsync("1\n\n7\n", "--demo");
        Assert.Equal(0, reopened.ExitCode);
        Assert.Contains("Mathematik üben", reopened.Out);
        Assert.DoesNotContain("Nur im Demo", reopened.Out);
    }

    [Fact]
    public async Task DemoFindsGermanSpellingAlternativesInARealConsoleSearch()
    {
        var result = await RunAsync("3\nPrüfung planen\nMühlestraße B24\n\n2\nB24 Pruefung Muehlestrasse\n\n7\n", "--demo");

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("Prüfung planen | Mühlestraße B24", result.Out);
    }

    [Fact]
    public async Task DemoSearchAcceptsFrenchAccentsAndPreservesDisplayedNames()
    {
        var result = await RunAsync("3\nÉconomie réviser\nGenève B24\n\n2\nB24 geneve economie\n\n7\n", "--demo");

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("Économie réviser | Genève B24", result.Out);
        Assert.DoesNotContain("Keine passenden ToDos gefunden", result.Out);
    }

    [Theory]
    [InlineData("e\u0301", "🚀")]
    [InlineData("👩‍💻", "e\u0301")]
    public async Task TitlesCountUserVisibleCharactersAndKeepTheOriginalText(string originalUnit, string editedUnit)
    {
        string original = string.Concat(Enumerable.Repeat(originalUnit, 80));
        string edited = string.Concat(Enumerable.Repeat(editedUnit, 80));
        var create = await RunAsync($"3\n{original}\n\n\n7\n", "--storage", StoragePath);
        Assert.Contains("ToDo wurde erstellt.", create.Out);

        var edit = await RunAsync($"4\n1\n{edited}\n\n\n7\n", "--storage", StoragePath);
        Assert.Contains("ToDo wurde aktualisiert.", edit.Out);
        using var tasks = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        Assert.Equal(edited, tasks.RootElement.EnumerateArray().Single().GetProperty("Title").GetString());

        byte[] before = await File.ReadAllBytesAsync(StoragePath);
        var tooLong = await RunAsync($"4\n1\n{edited}{editedUnit}\n\n\n7\n", "--storage", StoragePath);
        Assert.Contains("Titel darf maximal 80 Zeichen lang sein.", tooLong.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Theory]
    [InlineData("", "Mathematik üben", "Testlauf exportieren")]
    [InlineData("  B24   Mathe  ", "Mathematik üben", "Projekt-README prüfen")]
    [InlineData("Testlauf", "Keine passenden offenen ToDos gefunden.", "Testlauf exportieren")]
    public async Task OpenSearchExcludesCompletedTasks(string query, string expected, string excluded)
    {
        var result = await RunAsync($"8\n{query}\n\n7\n", "--demo");

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains(expected, result.Out);
        Assert.DoesNotContain(excluded, result.Out);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public async Task SearchNumbersMatchTheNextStatusSelection(int searchOption)
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Andere Aufgabe","CreatedAt":"2026-12-02T08:00:00Z"},
              {"Id":"00000000-0000-4000-8000-000000000002","Title":"Geometrie","CreatedAt":"2026-12-01T08:00:00Z"}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);

        var result = await RunAsync($"{searchOption}\nGeometrie\n\n5\n2\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        var searchOutput = result.Out.Split("Suchbegriff", 2)[1].Split("Enter drücken zum Fortfahren", 2)[0];
        Assert.Contains("2. [Offen   ] Geometrie", searchOutput);
        Assert.DoesNotContain("Andere Aufgabe", searchOutput);
        using var saved = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        var items = saved.RootElement.EnumerateArray().ToDictionary(item => item.GetProperty("Title").GetString()!);
        Assert.False(items["Andere Aufgabe"].GetProperty("IsCompleted").GetBoolean());
        Assert.True(items["Geometrie"].GetProperty("IsCompleted").GetBoolean());
    }

    [Theory]
    [InlineData("America/Los_Angeles")]
    [InlineData("Europe/Zurich")]
    public async Task OffsetTimestampsSortByInstantAndRemainUnchangedAfterEditing(string timezone)
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Früher in UTC","CreatedAt":"2026-12-02T08:00:00.1000000Z"},
              {"Id":"00000000-0000-4000-8000-000000000002","Title":"Später mit Offset","CreatedAt":"2026-12-02T10:30:00.1234567+02:00"},
              {"Id":"00000000-0000-4000-8000-000000000003","Title":"Alte lokale Angabe","CreatedAt":"2026-12-02T08:15:00.2500000"},
              {"Id":"00000000-0000-4000-8000-000000000004","Title":"Abgeschlossen","IsCompleted":true,"CompletedAt":"2026-12-02T10:00:00.1234000-05:00"}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);

        var start = CreateStartInfo("--storage", StoragePath);
        start.Environment["TZ"] = timezone;
        var result = await RunAsync("1\n\n4\n1\n\nErgänzung\n\n7\n", start);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("1. [Offen   ] Später mit Offset", result.Out);
        Assert.Contains("2. [Offen   ] Alte lokale Angabe", result.Out);
        Assert.Contains("3. [Offen   ] Früher in UTC", result.Out);
        Assert.Contains("ToDo wurde aktualisiert.", result.Out);
        using var original = JsonDocument.Parse(fixture);
        using var saved = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        var tasks = saved.RootElement.EnumerateArray().ToDictionary(item => item.GetProperty("Id").GetString()!);
        Assert.Equal("Ergänzung", tasks["00000000-0000-4000-8000-000000000002"].GetProperty("Description").GetString());
        foreach (var before in original.RootElement.EnumerateArray())
        {
            var after = tasks[before.GetProperty("Id").GetString()!];
            foreach (var field in new[] { "CreatedAt", "CompletedAt" })
            {
                if (before.TryGetProperty(field, out var timestamp))
                {
                    Assert.Equal(timestamp.GetString(), after.GetProperty(field).GetString());
                }
            }
        }
        Assert.False(tasks["00000000-0000-4000-8000-000000000004"].TryGetProperty("CreatedAt", out _));
    }

    [Fact]
    public async Task FallBackHourSortsByInstantAndKeepsTheFileOrderOfTies()
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000008","Title":"Später im wiederholten Zeitfenster","CreatedAt":"2026-10-25T02:15:00+01:00"},
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Derselbe Zeitpunkt in UTC","CreatedAt":"2026-10-25T01:15:00Z"},
              {"Id":"00000000-0000-4000-8000-000000000003","Title":"Früher vor der Umstellung","CreatedAt":"2026-10-25T02:50:00+02:00"}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        var bytes = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("1\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("1. [Offen   ] Später im wiederholten Zeitfenster", result.Out);
        Assert.Contains("2. [Offen   ] Derselbe Zeitpunkt in UTC", result.Out);
        Assert.Contains("3. [Offen   ] Früher vor der Umstellung", result.Out);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(StoragePath));
    }

    [Fact]
    public async Task OpenSearchReflectsCompletionWithinTheSameSession()
    {
        var result = await RunAsync("5\n1\n\n8\nB24 Mathe\n\n7\n", "--demo");

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("Keine passenden offenen ToDos gefunden.", result.Out);
    }

    [Fact]
    public async Task OpenSearchEndOfInputDoesNotListTasks()
    {
        var result = await RunAsync("8\n", "--demo");

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("Suche abgebrochen.", result.Out);
        Assert.DoesNotContain("Mathematik üben", result.Out);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task EndOfInputAtTaskSelectionCancelsWithoutSaving(int option)
    {
        var created = await RunAsync("3\nGeometrie\nB24\n\n7\n", "--storage", StoragePath);
        Assert.Contains("ToDo wurde erstellt.", created.Out);
        byte[] before = await File.ReadAllBytesAsync(StoragePath);

        var aborted = await RunAsync($"{option}\n", "--storage", StoragePath);
        Assert.Equal(0, aborted.ExitCode);
        Assert.Empty(aborted.Error);
        Assert.Contains("Auswahl abgebrochen. Keine Änderung gespeichert.", aborted.Out);
        Assert.DoesNotContain("Ungültige Nummer.", aborted.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Fact]
    public async Task DemoNeverOpensAnExplicitStorageFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, "unrelated bytes");
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("", "--demo", "--storage", StoragePath);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("--demo", result.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
        Assert.Equal(new[] { StoragePath }, Directory.GetFiles(Path.GetDirectoryName(StoragePath)!));
    }

    [Fact]
    public async Task DemoDoesNotReadOrAlterDefaultStorageOnLinux()
    {
        if (!OperatingSystem.IsLinux()) return;
        string dataHome = Path.Combine(_directory, "data");
        string defaultPath = Path.Combine(dataHome, "TodoManagerConsole", "todos.json");
        Directory.CreateDirectory(Path.GetDirectoryName(defaultPath)!);
        await File.WriteAllTextAsync(defaultPath, "a deliberately invalid, fictional task file");
        byte[] before = await File.ReadAllBytesAsync(defaultPath);
        var start = CreateStartInfo("--demo");
        start.Environment["XDG_DATA_HOME"] = dataHome;

        var result = await RunAsync("1\n\n3\nFiktive Aufgabe\n\n\n7\n", start);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Mathematik üben", result.Out);
        Assert.Empty(result.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(defaultPath));
        Assert.Equal(new[] { defaultPath }, Directory.GetFiles(Path.GetDirectoryName(defaultPath)!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"Id\":\"00000000-0000-0000-0000-000000000000\",")]
    public async Task StoredTaskWithoutStableIdLeavesTheOriginalFileUntouched(string idField)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, "[{" + idField + "\"Title\":\"Original\"}]");
        var original = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("3\nNeue Aufgabe\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("ohne gültige ID", result.Error);
        Assert.Equal(original, await File.ReadAllBytesAsync(StoragePath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(StoragePath)!, "*.corrupt-*"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"Title\":null")]
    [InlineData(",\"Title\":\" \\t\"")]
    public async Task InvalidTitleIdentifiesTheStoredTaskAndDoesNotChangeTheFile(string titleField)
    {
        await AssertInvalidTaskListAsync(
            "[{\"Id\":\"8b3e574c-e973-48a4-9ba5-79bbdad0034d\",\"Title\":\"Vorhanden\"}," +
            "{\"Id\":\"13c13f39-ec73-4684-a337-815ccaaeb052\"" + titleField + "}]",
            "Aufgabe an Position 2 hat keinen gültigen Titel.");
    }

    [Fact]
    public async Task DuplicateIdIdentifiesBothStoredTasksAndDoesNotChangeTheFile()
    {
        const string json = """
            [
              {"Id":"8b3e574c-e973-48a4-9ba5-79bbdad0034d","Title":"Vorhanden"},
              {"Id":"13c13f39-ec73-4684-a337-815ccaaeb052","Title":"Unabhängig"},
              {"Id":"8b3e574c-e973-48a4-9ba5-79bbdad0034d","Title":"Doppelt"}
            ]
            """;
        await AssertInvalidTaskListAsync(json, "Aufgaben an Position 1 und 3 haben dieselbe ID.");
    }

    private async Task AssertInvalidTaskListAsync(string json, string expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, json);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("3\nNeue Aufgabe\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(expected, result.Error);
        Assert.DoesNotContain("Auswahl:", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(StoragePath)!, "*.corrupt-*"));
    }

    [Fact]
    public async Task OlderTaskWithoutCreationDateStaysUndatedAfterASaveAndRestart()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, """
            [
              {"Id":"8b3e574c-e973-48a4-9ba5-79bbdad0034d","Title":"Alt ohne Datum"},
              {"Id":"13c13f39-ec73-4684-a337-815ccaaeb052","Title":"Bekanntes Datum","CreatedAt":"2025-06-15T12:00:00Z"}
            ]
            """);

        var listing = await RunAsync("1\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, listing.ExitCode);
        Assert.Contains("1. [Offen   ] Bekanntes Datum", listing.Out);
        Assert.Contains("2. [Offen   ] Alt ohne Datum", listing.Out);

        var save = await RunAsync("3\nNeue Aufgabe\n\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, save.ExitCode);
        Assert.Contains("ToDo wurde erstellt.", save.Out);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        var tasks = document.RootElement.EnumerateArray()
            .ToDictionary(item => item.GetProperty("Title").GetString()!);
        Assert.False(tasks["Alt ohne Datum"].TryGetProperty("CreatedAt", out _));
        Assert.Equal("2025-06-15T12:00:00Z", tasks["Bekanntes Datum"].GetProperty("CreatedAt").GetString());
        Assert.NotEqual(default, tasks["Neue Aufgabe"].GetProperty("CreatedAt").GetDateTime());

        var reopened = await RunAsync("1\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, reopened.ExitCode);
        Assert.Contains("1. [Offen   ] Neue Aufgabe", reopened.Out);
        Assert.Contains("2. [Offen   ] Bekanntes Datum", reopened.Out);
        Assert.Contains("3. [Offen   ] Alt ohne Datum", reopened.Out);
    }

    [Theory]
    [InlineData(1200, true)] // UTF-16 LE
    [InlineData(1201, true)] // UTF-16 BE
    [InlineData(12000, true)] // UTF-32 LE
    [InlineData(12001, true)] // UTF-32 BE
    [InlineData(1200, false)]
    [InlineData(1201, false)]
    [InlineData(12000, false)]
    [InlineData(12001, false)]
    public async Task UnsupportedUnicodeStoreIsNotMovedAsCorrupt(int codePage, bool includeBom)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        const string json = " \t\r\n" + """[{"Id":"8b3e574c-e973-48a4-9ba5-79bbdad0034d","Title":"Übung 🌍"}]""";
        System.Text.Encoding encoding = codePage switch
        {
            1200 => new System.Text.UnicodeEncoding(bigEndian: false, byteOrderMark: includeBom),
            1201 => new System.Text.UnicodeEncoding(bigEndian: true, byteOrderMark: includeBom),
            12000 => new System.Text.UTF32Encoding(bigEndian: false, byteOrderMark: includeBom),
            12001 => new System.Text.UTF32Encoding(bigEndian: true, byteOrderMark: includeBom),
            _ => throw new ArgumentOutOfRangeException(nameof(codePage))
        };
        await File.WriteAllTextAsync(StoragePath, json, encoding);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("3\nNeue Aufgabe\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("UTF-8", result.Error);
        Assert.DoesNotContain("Auswahl:", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(StoragePath)!, "*.corrupt-*"));
    }

    [Fact]
    public async Task UnsupportedVersionedStoreStopsBeforeTheMenuAndRemainsInPlace()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        const string json = """{"version":2,"tasks":[{"Title":"Originale Aufgabe"}]}""";
        await File.WriteAllTextAsync(StoragePath, json);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("3\nTitel der neuen Aufgabe\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("nicht unterstütztes Speicherformat", result.Error);
        Assert.DoesNotContain("Auswahl:", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(StoragePath)!, "*.corrupt-*"));
    }

    [Theory]
    [InlineData("\"DueDate\":\"2027-01-01\"")]
    [InlineData("\"Project\":{\"Name\":\"Fiktiv\"}")]
    [InlineData("\"IsArchived\":null")]
    public async Task NewerFieldsLeaveTheOriginalFileUntouched(string unknownField)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        var json = "[{\"Id\":\"8b3e574c-e973-48a4-9ba5-79bbdad0034d\",\"Title\":\"Original\"," +
                   unknownField + "}]";
        await File.WriteAllTextAsync(StoragePath, json);
        var original = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("3\nNeue Aufgabe\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("nicht unterstützte Felder", result.Error);
        Assert.DoesNotContain("ToDo wurde erstellt.", result.Out);
        Assert.Equal(original, await File.ReadAllBytesAsync(StoragePath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(StoragePath)!, "*.corrupt-*"));
    }

    [Fact]
    public async Task EndOfInputWhenCreatingDoesNotWriteAFile()
    {
        var result = await RunAsync("3\nUnvollstaendige Aufgabe\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Eingabe abgebrochen.", result.Out);
        Assert.False(File.Exists(StoragePath));
    }

    [Fact]
    public async Task EndOfInputWhenEditingPreservesTheSavedTaskByteForByte()
    {
        var setup = await RunAsync("3\nOriginal\nBeschreibung bleibt\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, setup.ExitCode);
        var saved = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("4\n1\nAenderung ohne Beschreibung\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Eingabe abgebrochen.", result.Out);
        Assert.Equal(saved, await File.ReadAllBytesAsync(StoragePath));
    }

    [Theory]
    [InlineData("\nNeue Beschreibung\n\n7\n", "Original", "Neue Beschreibung")]
    [InlineData("Neuer Titel\n\n\n\n7\n", "Neuer Titel", "Beschreibung bleibt")]
    [InlineData("\n\n JA \n\n7\n", "Original", "")]
    public async Task EditChangesOnlyTheFieldsTheUserIntended(string fields, string title, string description)
    {
        var setup = await RunAsync("3\nOriginal\nBeschreibung bleibt\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, setup.ExitCode);

        var result = await RunAsync($"4\n1\n{fields}", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("ToDo wurde aktualisiert", result.Out);
        using var saved = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        var task = saved.RootElement[0];
        Assert.Equal(title, task.GetProperty("Title").GetString());
        Assert.Equal(description, task.GetProperty("Description").GetString());
    }

    [Theory]
    [InlineData("5\n1\n\n7\n", "  Original  ", "  Erste Zeile\n    Zweite Zeile\n")]
    [InlineData("4\n1\nNeuer Titel\n\nN\n\n7\n", "Neuer Titel", "  Erste Zeile\n    Zweite Zeile\n")]
    [InlineData("4\n1\n\nNeue Beschreibung\n\n7\n", "  Original  ", "Neue Beschreibung")]
    public async Task SavingKeepsFormattingOfUnchangedLegacyText(string actions, string title, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, JsonSerializer.Serialize(new[]
        {
            new { Id = Guid.NewGuid(), Title = "  Original  ", Description = "  Erste Zeile\n    Zweite Zeile\n" }
        }));

        var result = await RunAsync(actions, "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        using var saved = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        Assert.Equal(title, saved.RootElement[0].GetProperty("Title").GetString());
        Assert.Equal(description, saved.RootElement[0].GetProperty("Description").GetString());
    }

    [Fact]
    public async Task ExistingLongTitleDoesNotPreventEditingOnlyTheDescription()
    {
        const string replacementDescription = "Prüfung auf Dienstag verschoben";
        var storedTitle = $"  {new string('Ä', 97)}  ";
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, JsonSerializer.Serialize(new[]
        {
            new { Id = Guid.NewGuid(), Title = storedTitle, Description = "Entwurf" }
        }));

        var result = await RunAsync($"4\n1\n\n{replacementDescription}\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains("ToDo wurde aktualisiert", result.Out);
        using var saved = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        var task = saved.RootElement[0];
        Assert.Equal(storedTitle, task.GetProperty("Title").GetString());
        Assert.Equal(replacementDescription, task.GetProperty("Description").GetString());
    }

    [Fact]
    public async Task NewOverlongTitleStillRejectsTheWholeEdit()
    {
        var setup = await RunAsync("3\nOriginal\nEntwurf\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, setup.ExitCode);
        var before = await File.ReadAllBytesAsync(StoragePath);
        var tooLong = new string('A', 81);
        var result = await RunAsync($"4\n1\n{tooLong}\nNicht speichern\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Titel darf maximal 80 Zeichen lang sein", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Theory]
    [InlineData("\n\n\n\n7\n")]
    [InlineData("Nicht speichern\n\n")]
    public async Task UnchangedEditOrEofAtClearConfirmationDoesNotWrite(string fields)
    {
        var setup = await RunAsync("3\nOriginal\nBeschreibung bleibt\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, setup.ExitCode);
        var saved = await File.ReadAllBytesAsync(StoragePath);
        File.SetLastWriteTimeUtc(StoragePath, new DateTime(2020, 1, 2, 3, 4, 6, DateTimeKind.Utc));
        var lastWrite = File.GetLastWriteTimeUtc(StoragePath);

        var result = await RunAsync($"4\n1\n{fields}", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(saved, await File.ReadAllBytesAsync(StoragePath));
        Assert.Equal(lastWrite, File.GetLastWriteTimeUtc(StoragePath));
        Assert.DoesNotContain("ToDo wurde aktualisiert", result.Out);
    }

    [Fact]
    public async Task ExplicitStorageCanBeReopenedAndSearched()
    {
        var created = await RunAsync("3\nOrbit-Aufgabe\nPosition Nord\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, created.ExitCode);
        Assert.Contains("ToDo wurde erstellt", created.Out);

        var search = await RunAsync("2\n  nord   oRbIt  \n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, search.ExitCode);
        Assert.Contains("Orbit-Aufgabe", search.Out);
    }

    [Fact]
    public async Task EndOfInputAtSearchDoesNotPrintExistingTasks()
    {
        var setup = await RunAsync("3\nSynthetic private task\n\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, setup.ExitCode);
        var saved = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("2\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Suche abgebrochen.", result.Out);
        Assert.DoesNotContain("Synthetic private task", result.Out);
        Assert.Equal(saved, await File.ReadAllBytesAsync(StoragePath));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExternalReplacementWhileTheMenuIsOpenStaysUntouched(bool initiallyExists)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        if (initiallyExists) await File.WriteAllTextAsync(StoragePath, "[]");

        using var first = Start("--storage", StoragePath);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            Assert.Contains("ToDo-Manager", await first.StandardOutput.ReadLineAsync(timeout.Token));
            const string replacement = """[{"Id":"c9ed32a5-7a37-44c7-96b3-bbf541757282","Title":"Extern gespeichert"}]""";
            await File.WriteAllTextAsync(StoragePath, replacement, timeout.Token);
            var before = await File.ReadAllBytesAsync(StoragePath, timeout.Token);

            await first.StandardInput.WriteAsync("3\nLokaler Versuch\n\n\n7\n");
            first.StandardInput.Close();
            using var output = first.StandardOutput;
            var remaining = await output.ReadToEndAsync(timeout.Token);
            await first.WaitForExitAsync(timeout.Token);

            Assert.Contains("seit dem Laden geändert", remaining);
            Assert.DoesNotContain("ToDo wurde erstellt.", remaining);
            Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath, timeout.Token));
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(StoragePath)!, "*.tmp"));
        }
        finally
        {
            if (!first.HasExited)
            {
                first.Kill(entireProcessTree: true);
                await first.WaitForExitAsync();
            }
        }
    }

    [Fact]
    public async Task ShowStoragePrintsAbsolutePathWithoutCreatingDirectory()
    {
        var path = Path.Combine(_directory, "Noch kein Profil", "Übungen.json");

        var result = await RunAsync("", "--show-storage", "--storage", path);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(Path.GetFullPath(path), result.Out.TrimEnd('\r', '\n'));
        Assert.Empty(result.Error);
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    [Fact]
    public async Task ShowStorageLeavesEvenAnInvalidTaskFileAndItsDirectoryAlone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, "{nicht lesbar");
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("", "--show-storage", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(Path.GetFullPath(StoragePath), result.Out.TrimEnd('\r', '\n'));
        Assert.Empty(result.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
        Assert.Equal(new[] { StoragePath }, Directory.GetFiles(Path.GetDirectoryName(StoragePath)!));
    }

    [Fact]
    public async Task ShowStorageUsesTheNormalDefaultFilename()
    {
        var result = await RunAsync("", "--show-storage");

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        var actual = result.Out.TrimEnd('\r', '\n');
        Assert.True(Path.IsPathFullyQualified(actual));
        Assert.Equal("todos.json", Path.GetFileName(actual));
        Assert.Equal("TodoManagerConsole", Path.GetFileName(Path.GetDirectoryName(actual)));
    }

    [Fact]
    public async Task DemoCannotBeCombinedWithShowStorage()
    {
        var result = await RunAsync("", "--show-storage", "--demo");

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.Out);
        Assert.Contains("--show-storage", result.Error);
    }

    [Theory]
    [InlineData("--demo")]
    [InlineData("--help")]
    [InlineData("-h")]
    public async Task AFlagCannotSilentlyBecomeTheTaskFilename(string flag)
    {
        Directory.CreateDirectory(_directory);
        var start = CreateStartInfo("--storage", flag);
        start.WorkingDirectory = _directory;

        var result = await RunAsync("3\nFiktive Aufgabe\n\n\n7\n", start);

        Assert.Equal(2, result.ExitCode);
        Assert.Empty(result.Out);
        Assert.Contains("--storage", result.Error);
        Assert.Empty(Directory.GetFileSystemEntries(_directory));
    }

    [Fact]
    public async Task ShowStorageMayFollowTheExplicitPathAndStillDoesNotOpenIt()
    {
        var path = Path.Combine(_directory, "Unterordner fehlt", "Übungen.json");

        var result = await RunAsync("", "--storage", path, "--show-storage");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(Path.GetFullPath(path), result.Out.TrimEnd('\r', '\n'));
        Assert.Empty(result.Error);
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    [Fact]
    public async Task FlagShapedFilenameIsAcceptedOnlyWhenExpressedAsAPath()
    {
        Directory.CreateDirectory(_directory);
        var explicitPath = Path.Combine(".", "--demo");
        var start = CreateStartInfo("--storage", explicitPath);
        start.WorkingDirectory = _directory;

        var result = await RunAsync("3\nFiktive Aufgabe\n\n\n7\n", start);

        Assert.Equal(0, result.ExitCode);
        Assert.True(File.Exists(Path.Combine(_directory, "--demo")));
    }

    [Fact]
    public async Task MissingStoragePathReturnsUsageError()
    {
        var result = await RunAsync("", "--storage");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("--storage", result.Error);
    }

    [Fact]
    public async Task SecondSessionCannotOpenTheSameFileAndCanTryAgainAfterExit()
    {
        using var first = Start("--storage", StoragePath);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            var menu = await first.StandardOutput.ReadLineAsync(timeout.Token);
            Assert.NotNull(menu);
            Assert.Contains("ToDo-Manager", menu);

            var competing = await RunAsync("", "--storage", StoragePath);
            Assert.Equal(1, competing.ExitCode);
            Assert.Contains("Speicherdatei belegt", competing.Error);
            Assert.False(File.Exists(StoragePath));

            await first.StandardInput.WriteLineAsync("7");
            first.StandardInput.Close();
            await first.WaitForExitAsync(timeout.Token);

            var next = await RunAsync("3\nErster Eintrag\n\n\n7\n", "--storage", StoragePath);
            Assert.Equal(0, next.ExitCode);
            Assert.Contains("Erster Eintrag", await File.ReadAllTextAsync(StoragePath));
        }
        finally
        {
            if (!first.HasExited)
            {
                first.Kill(entireProcessTree: true);
                await first.WaitForExitAsync();
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SymbolicLinkKeepsTheLinkAndSavesToTheTargetOnLinux(bool targetExists)
    {
        if (!OperatingSystem.IsLinux()) return;

        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        var alias = Path.Combine(_directory, "alias.json");
        if (targetExists) await File.WriteAllTextAsync(StoragePath, "[]");
        File.CreateSymbolicLink(alias, Path.GetRelativePath(_directory, StoragePath));

        var written = await RunAsync("3\nAufgabe über Verknüpfung\n\n\n7\n", "--storage", alias);
        Assert.Equal(0, written.ExitCode);
        Assert.NotNull(new FileInfo(alias).LinkTarget);
        Assert.True(File.Exists(StoragePath));
        Assert.Contains("Aufgabe", await File.ReadAllTextAsync(StoragePath));
    }

    [Fact]
    public async Task SymbolicLinkSharesTheTargetsSessionLockOnLinux()
    {
        if (!OperatingSystem.IsLinux()) return;

        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        var alias = Path.Combine(_directory, "alias.json");
        await File.WriteAllTextAsync(StoragePath, "[]");
        File.CreateSymbolicLink(alias, StoragePath);
        using var first = Start("--storage", StoragePath);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            Assert.Contains("ToDo-Manager", await first.StandardOutput.ReadLineAsync(timeout.Token));
            var competing = await RunAsync("", "--storage", alias);
            Assert.Equal(1, competing.ExitCode);
            Assert.Contains("Speicherdatei belegt", competing.Error);
            Assert.NotNull(new FileInfo(alias).LinkTarget);
        }
        finally
        {
            if (!first.HasExited)
            {
                first.Kill(entireProcessTree: true);
                await first.WaitForExitAsync();
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("Nein\n\n7\n")]
    [InlineData("\n\n7\n")]
    public async Task DeletionWithoutExplicitConfirmationKeepsTheSavedFile(string confirmation)
    {
        var created = await RunAsync("3\nWichtige Aufgabe\nNicht versehentlich löschen\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, created.ExitCode);
        var saved = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync($"6\n1\n{confirmation}", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(saved, await File.ReadAllBytesAsync(StoragePath));
        Assert.Contains("abgebrochen.", result.Out);
    }

    [Fact]
    public async Task DuplicateTaskFieldsStopTheConsoleWithoutMovingOrRewritingTheFile()
    {
        const string fixture = """[{"Id":"809dcbfd-85db-498e-96a6-8c1a31885797","Title":"Vorher","Title":"Nachher"}]""";
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        byte[] before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("3\nNeue Aufgabe\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("doppelte JSON-Felder", result.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
        Assert.Empty(Directory.GetFiles(_directory, "*.corrupt-*"));
    }

    [Fact]
    public async Task MultilineStoredFieldsStayOnOneDisplayRowAndDoNotChangeStoredText()
    {
        const string fixture = """
            [{"Id":"809dcbfd-85db-498e-96a6-8c1a31885797","Title":"Prüfung\nTeil 2","Description":"Seite 4\r\nBeispiele\tRückfragen"}]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("1\n\n6\n1\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains(@"Prüfung\nTeil 2 | Seite 4\r\nBeispiele\tRückfragen", result.Out);
        Assert.Contains(@"«Prüfung\nTeil 2» wirklich löschen? [j/N]", result.Out);
        Assert.DoesNotContain("Prüfung\nTeil 2", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Fact]
    public async Task LiteralBackslashAndNewlineHaveDistinctTitlesInTheListAndDeletePrompt()
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Prüfung\\nTeil 2","CreatedAt":"2026-12-02T08:00:00Z"},
              {"Id":"00000000-0000-4000-8000-000000000002","Title":"Prüfung\nTeil 2","CreatedAt":"2026-12-01T08:00:00Z"}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("1\n\n6\n1\nNein\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains(@"[Offen   ] Prüfung\\nTeil 2", result.Out);
        Assert.Contains(@"[Offen   ] Prüfung\nTeil 2", result.Out);
        Assert.Contains(@"«Prüfung\\nTeil 2» wirklich löschen? [j/N]", result.Out);
        Assert.Contains("Löschen abgebrochen", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Fact]
    public async Task LiteralFieldSeparatorDoesNotLookLikeATitleWithADescription()
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Mathe | Raum B24","CreatedAt":"2026-12-03T08:00:00Z"},
              {"Id":"00000000-0000-4000-8000-000000000002","Title":"Mathe","Description":"Raum B24","CreatedAt":"2026-12-02T08:00:00Z"},
              {"Id":"00000000-0000-4000-8000-000000000003","Title":"Chemie","Description":"Raum 1 | Raum 2","CreatedAt":"2026-12-01T08:00:00Z"}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("1\n\n6\n1\nNein\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains(@"1. [Offen   ] Mathe \| Raum B24", result.Out);
        Assert.Contains("2. [Offen   ] Mathe | Raum B24", result.Out);
        Assert.Contains(@"3. [Offen   ] Chemie | Raum 1 \| Raum 2", result.Out);
        Assert.Contains(@"«Mathe \| Raum B24» wirklich löschen? [j/N]", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Fact]
    public async Task DirectionalFormattingIsVisibleWithoutChangingTasksOrOrdinaryUnicode()
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Prüfung \u202ETeil 2\u202C",
               "Description":"العربية \u2067עברית\u2069 👩‍💻 \u061C\u200E\u200F"},
              {"Id":"00000000-0000-4000-8000-000000000002","Title":"Prüfung \\u202ETeil 2\\u202C"}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("1\n\n2\nTeil 2\n\n6\n1\nn\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Contains(@"[Offen   ] Prüfung \u202ETeil 2\u202C", result.Out);
        Assert.Contains(@"[Offen   ] Prüfung \\u202ETeil 2\\u202C", result.Out);
        Assert.Contains(@"«Prüfung \u202ETeil 2\u202C» wirklich löschen? [j/N]", result.Out);
        Assert.Contains(@"العربية \u2067עברית\u2069 👩‍💻 \u061C\u200E\u200F", result.Out);
        Assert.DoesNotContain("\u202E", result.Out, StringComparison.Ordinal);
        Assert.DoesNotContain("\u2067", result.Out, StringComparison.Ordinal);
        Assert.Contains("Löschen abgebrochen", result.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Fact]
    public async Task EditRestatesTheSelectedSameTitleRowBeforeAskingForChanges()
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Mathe","Description":"Noch üben","IsCompleted":false},
              {"Id":"00000000-0000-4000-8000-000000000002","Title":"Mathe","Description":"Schritt 3\nSeite 4","IsCompleted":true}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        var before = await File.ReadAllBytesAsync(StoragePath);
        const string selected = @"Ausgewählt: 2. [Erledigt] Mathe | Schritt 3\nSeite 4";

        var cancelled = await RunAsync("4\n2\n", "--storage", StoragePath);
        Assert.Equal(0, cancelled.ExitCode);
        Assert.Empty(cancelled.Error);
        Assert.Contains(selected, cancelled.Out);
        Assert.Contains("Eingabe abgebrochen", cancelled.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));

        var edited = await RunAsync("4\n2\n\nRepetition ergänzt\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, edited.ExitCode);
        Assert.Empty(edited.Error);
        var picked = edited.Out.IndexOf(selected, StringComparison.Ordinal);
        var prompt = edited.Out.IndexOf("Neuer Titel", StringComparison.Ordinal);
        Assert.True(picked >= 0 && prompt > picked, edited.Out);
        using var saved = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        var descriptions = saved.RootElement.EnumerateArray().ToDictionary(
            task => task.GetProperty("Id").GetString()!,
            task => task.GetProperty("Description").GetString());
        Assert.Equal("Noch üben", descriptions["00000000-0000-4000-8000-000000000001"]);
        Assert.Equal("Repetition ergänzt", descriptions["00000000-0000-4000-8000-000000000002"]);
    }

    [Fact]
    public async Task DeleteConfirmationRestatesTheSelectedSameTitleRow()
    {
        const string fixture = """
            [
              {"Id":"00000000-0000-4000-8000-000000000001","Title":"Mathe","Description":"Noch üben","IsCompleted":false},
              {"Id":"00000000-0000-4000-8000-000000000002","Title":"Mathe","Description":"Schon erledigt\nSeite 3","IsCompleted":true}
            ]
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
        await File.WriteAllTextAsync(StoragePath, fixture);
        var before = await File.ReadAllBytesAsync(StoragePath);
        const string selection = @"Ausgewählt: 2. [Erledigt] Mathe | Schon erledigt\nSeite 3";

        var cancelled = await RunAsync("6\n2\nNein\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, cancelled.ExitCode);
        Assert.Empty(cancelled.Error);
        Assert.Contains(selection, cancelled.Out);
        Assert.Contains("«Mathe» wirklich löschen? [j/N]", cancelled.Out);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));

        var confirmed = await RunAsync("6\n2\nja\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, confirmed.ExitCode);
        Assert.Empty(confirmed.Error);
        Assert.Contains(selection, confirmed.Out);
        using var saved = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        Assert.Equal("00000000-0000-4000-8000-000000000001",
            Assert.Single(saved.RootElement.EnumerateArray()).GetProperty("Id").GetString());
    }

    [Fact]
    public async Task ConfirmedDeletionRemovesOnlyTheDisplayedTask()
    {
        var created = await RunAsync("3\nAufgabe behalten\n\n\n3\nAufgabe löschen\n\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, created.ExitCode);

        var result = await RunAsync("6\n1\n JA \n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("wirklich l", result.Out);
        Assert.Contains("[j/N]", result.Out);
        Assert.Contains("ToDo wurde gel", result.Out);
        var saved = await File.ReadAllTextAsync(StoragePath);
        Assert.Contains("Aufgabe behalten", saved);
        Assert.DoesNotContain("Aufgabe l", saved);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FirstStartOnLinuxDoesNotWritePersonalTasksIntoTheWorkingDirectory(bool useCustomDataHome)
    {
        if (!OperatingSystem.IsLinux()) return;
        var home = Directory.CreateDirectory(Path.Combine(_directory, "fresh-home")).FullName;
        var work = Directory.CreateDirectory(Path.Combine(_directory, "checkout")).FullName;
        var start = CreateStartInfo();
        start.WorkingDirectory = work;
        start.Environment["HOME"] = home;
        var dataHome = useCustomDataHome
            ? Path.Combine(_directory, "custom-data")
            : Path.Combine(home, ".local", "share");
        if (useCustomDataHome)
        {
            start.Environment["XDG_DATA_HOME"] = dataHome;
        }
        else
        {
            start.Environment.Remove("XDG_DATA_HOME");
        }

        var result = await RunAsync("3\nSynthetischer Test\n\n\n7\n", start);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("ToDo wurde erstellt", result.Out);
        var expected = Path.Combine(dataHome, "TodoManagerConsole", "todos.json");
        Assert.Contains("Synthetischer Test", await File.ReadAllTextAsync(expected));
        Assert.Empty(Directory.EnumerateFileSystemEntries(work));
    }

    [Fact]
    public async Task ExistingDirectoryIsRejectedBeforeLaunchingTheMenu()
    {
        Directory.CreateDirectory(StoragePath);
        var result = await RunAsync("", "--storage", StoragePath);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("Verzeichnis", result.Error);
        Assert.DoesNotContain("ToDo-Manager", result.Out);
        Assert.False(File.Exists(StoragePath + ".lock"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RedirectedUtf8SurvivesAnAccentedStoragePathAndRestart(bool includeBom)
    {
        string file = Path.Combine(_directory, "Prüfungen früh", "tâches.json");
        const string title = "Prüfung Zürich 🧭";
        const string description = "Käse · résumé · 寒";
        var create = CreateStartInfo("--storage", file);
        create.StandardInputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: includeBom);
        var setup = await RunAsync($"3\n{title}\n{description}\n\n7\n", create);
        Assert.Equal(0, setup.ExitCode);
        Assert.Empty(setup.Error);

        byte[] original = await File.ReadAllBytesAsync(file);
        using var records = System.Text.Json.JsonDocument.Parse(original);
        var record = records.RootElement[0];
        Assert.Equal(title, record.GetProperty("Title").GetString());
        Assert.Equal(description, record.GetProperty("Description").GetString());

        var search = CreateStartInfo("--storage", file);
        search.StandardInputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var reopened = await RunAsync("2\nZÜRICH résume\u0301\n\n7\n", search);
        Assert.Equal(0, reopened.ExitCode);
        Assert.Empty(reopened.Error);
        Assert.Contains(title, reopened.Out);
        Assert.Contains(description, reopened.Out);
        Assert.Equal(original, await File.ReadAllBytesAsync(file));
    }

    [Fact]
    public async Task InvalidRedirectedUtf8DoesNotSaveCorruptedTaskText()
    {
        var setup = await RunAsync("3\nOriginal\nBehalten\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, setup.ExitCode);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var legacy = CreateStartInfo("--storage", StoragePath);
        legacy.StandardInputEncoding = System.Text.Encoding.Latin1;
        var result = await RunAsync("3\nPrüfung\nNicht speichern\n\n7\n", legacy);

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("UTF-8", result.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)]
    public async Task SavingKeepsUnixPermissionsAndCreatesPrivateTaskFiles(UnixFileMode? previousMode)
    {
        if (OperatingSystem.IsWindows()) return;
        if (previousMode is { } mode)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!);
            await File.WriteAllTextAsync(StoragePath, "[]");
            File.SetUnixFileMode(StoragePath, mode);
        }

        var result = await RunAsync("3\nSynthetische Aufgabe\n\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, result.ExitCode);
        Assert.Empty(result.Error);
        Assert.Equal(previousMode ?? (UnixFileMode.UserRead | UnixFileMode.UserWrite),
            File.GetUnixFileMode(StoragePath));
        using var saved = JsonDocument.Parse(await File.ReadAllTextAsync(StoragePath));
        Assert.Equal("Synthetische Aufgabe", saved.RootElement[0].GetProperty("Title").GetString());
    }

    private static Process Start(params string[] arguments) =>
        Process.Start(CreateStartInfo(arguments)) ?? throw new InvalidOperationException("Could not start the console app.");

    private static ProcessStartInfo CreateStartInfo(params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "TodoManagerConsole.dll"));
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        return start;
    }

    [Fact]
    public async Task NullBesideExistingTasksStopsBeforeTheMenuAndPreservesTheStore()
    {
        var created = await RunAsync("3\nBehalten\nWichtige Beschreibung\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, created.ExitCode);
        var json = (await File.ReadAllTextAsync(StoragePath)).Trim();
        await File.WriteAllTextAsync(StoragePath, "[null," + json[1..]);
        var before = await File.ReadAllBytesAsync(StoragePath);

        var result = await RunAsync("3\nNeue Aufgabe\n\n\n7\n", "--storage", StoragePath);
        Assert.Equal(1, result.ExitCode);
        Assert.DoesNotContain("Auswahl:", result.Out);
        Assert.Contains("Position 1", result.Error);
        Assert.Equal(before, await File.ReadAllBytesAsync(StoragePath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(StoragePath)!, "*.corrupt-*"));
    }

    private static Task<(int ExitCode, string Out, string Error)> RunAsync(string input, params string[] arguments) =>
        RunAsync(input, CreateStartInfo(arguments));

    private static async Task<(int ExitCode, string Out, string Error)> RunAsync(string input, ProcessStartInfo start)
    {
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the console app.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
        return (process.ExitCode, await stdout, await stderr);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
