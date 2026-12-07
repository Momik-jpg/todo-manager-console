using System.Text;
using TodoManagerConsole.Models;
using TodoManagerConsole.Services;
using TodoManagerConsole.Storage;

// Decode redirected input without changing the user's interactive console code page.
if (Console.IsInputRedirected)
{
    var redirectedUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
    Console.SetIn(new StreamReader(Console.OpenStandardInput(), redirectedUtf8,
        detectEncodingFromByteOrderMarks: false));
}

// Redirected output is UTF-8 on every platform, including Windows OEM locales.
if (Console.IsOutputRedirected || Console.IsErrorRedirected)
{
    Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
}

const string Usage = "Aufruf: TodoManagerConsole [--demo | [--show-storage] [--storage PFAD_ZUR_JSON_DATEI]]";
if (args is ["--help"] or ["-h"])
{
    Console.WriteLine(Usage);
    return 0;
}

// The demo takes this path before resolving a profile folder or opening any file.
if (args is ["--demo"])
{
    return await RunConsoleAsync(new DemoStorage(), demo: true);
}

var showStorageFirst = args is ["--show-storage"] or ["--show-storage", "--storage", _];
var showStorageLast = args is ["--storage", _, "--show-storage"];
var showStorage = showStorageFirst || showStorageLast;
if (showStorageFirst)
{
    args = args[1..];
}
else if (showStorageLast)
{
    args = args[..^1];
}

string storagePath;
try
{
    if (args.Length == 0)
    {
        var appDataDirectory = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        if (!Path.IsPathFullyQualified(appDataDirectory))
        {
            Console.Error.WriteLine("Kein absoluter lokaler Anwendungsordner verfügbar. Gib mit --storage eine JSON-Datei an.");
            return 2;
        }
        storagePath = Path.Combine(appDataDirectory, "TodoManagerConsole", "todos.json");
    }
    else if (args is ["--storage", var suppliedPath] && !string.IsNullOrWhiteSpace(suppliedPath)
        && suppliedPath != "-h" && !suppliedPath.StartsWith("--", StringComparison.Ordinal))
    {
        storagePath = Path.GetFullPath(suppliedPath);
    }
    else
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine($"Ungültiger Speicherpfad: {ex.Message}");
    return 2;
}
FileStream storageLock;
try
{
    var location = new FileInfo(storagePath);
    // Use the target for both saving and locking. Replacing the alias itself
    // would break the link and leave two independent task files.
    if (location.LinkTarget is not null)
    {
        storagePath = location.ResolveLinkTarget(returnFinalTarget: true)?.FullName
            ?? throw new IOException("Die Verknüpfung zum Speicherziel konnte nicht aufgelöst werden.");
    }

    if (Directory.Exists(storagePath))
    {
        throw new IOException("Der Speicherpfad ist ein Verzeichnis. Gib eine JSON-Datei an.");
    }

    if (showStorage)
    {
        // Resolve the same location as a normal session without reading
        // task records, creating folders or opening the storage lock.
        Console.WriteLine(storagePath);
        return 0;
    }

    storageLock = StorageSessionLock.Acquire(storagePath);
}
catch (IOException ex)
{
    Console.Error.WriteLine($"Speicherdatei belegt oder nicht verfügbar: {ex.Message}");
    return 1;
}
catch (UnauthorizedAccessException ex)
{
    Console.Error.WriteLine($"Kein Zugriff auf die Speicherdatei: {ex.Message}");
    return 1;
}

using var heldStorageLock = storageLock;
return await RunConsoleAsync(new FileStorage(storagePath));

static async Task<int> RunConsoleAsync(IFileStorage storage, bool demo = false)
{
    try
    {
        return await RunConsoleCoreAsync(storage, demo);
    }
    catch (DecoderFallbackException)
    {
        Console.Error.WriteLine("Umgeleitete Eingabe enthält ungültiges UTF-8. Speichere die Eingabedatei als UTF-8 und versuche es erneut.");
        return 2;
    }
}

static async Task<int> RunConsoleCoreAsync(IFileStorage storage, bool demo)
{
    ITodoService todoService = new TodoService(new TodoList(), storage);

    try
    {
        await todoService.InitializeAsync();
        if (storage is FileStorage { LastRecoveryBackupPath: { } backupPath })
        {
            Console.Error.WriteLine($"Die beschädigte ToDo-Datei wurde gesichert: {backupPath}");
            Console.Error.WriteLine("Der ToDo-Manager startet mit einer leeren Liste.");
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Die gespeicherten ToDos konnten nicht geladen werden: {ex.Message}");
        return 1;
    }

    var shouldRun = true;

    while (shouldRun)
    {
        Console.WriteLine("=== ToDo-Manager (OOP + JSON) ===");
        if (demo) Console.WriteLine("DEMO MIT BEISPIELDATEN. Änderungen gehen beim Beenden verloren.");
        Console.WriteLine("1) Alle ToDos anzeigen");
        Console.WriteLine("2) ToDos suchen");
        Console.WriteLine("3) ToDo erstellen");
        Console.WriteLine("4) ToDo bearbeiten");
        Console.WriteLine("5) ToDo Status wechseln");
        Console.WriteLine("6) ToDo löschen");
        Console.WriteLine("7) Beenden");
        Console.WriteLine("8) Offene ToDos suchen");
        Console.WriteLine();

        Console.Write("Auswahl: ");
        var choice = Console.ReadLine();

        if (choice is null)
        {
            Console.WriteLine("Eingabe beendet.");
            break;
        }

        Console.WriteLine();

        try
        {
            switch (choice)
            {
                case "1":
                    PrintTodos(todoService);
                    Pause();
                    break;
                case "2":
                    SearchTodos(todoService);
                    Pause();
                    break;
                case "3":
                    await CreateTodoAsync(todoService);
                    Pause();
                    break;
                case "4":
                    await EditTodoAsync(todoService);
                    Pause();
                    break;
                case "5":
                    await ToggleTodoStatusAsync(todoService);
                    Pause();
                    break;
                case "6":
                    await DeleteTodoAsync(todoService);
                    Pause();
                    break;
                case "7":
                    shouldRun = false;
                    Console.WriteLine("Programm beendet.");
                    break;
                case "8":
                    SearchTodos(todoService, openOnly: true);
                    Pause();
                    break;
                default:
                    Console.WriteLine("Bitte wähle eine Option von 1 bis 8.");
                    Pause();
                    break;
            }
        }
        catch (Exception ex) when (ex is not DecoderFallbackException)
        {
            Console.WriteLine($"Fehler: {ex.Message}");
            Pause();
        }

        if (shouldRun && !Console.IsOutputRedirected)
        {
            Console.Clear();
        }
    }

    return 0;
}

static void SearchTodos(ITodoService service, bool openOnly = false)
{
    Console.Write(openOnly ? "Suchbegriff (Enter zeigt alle offenen ToDos): " : "Suchbegriff: ");
    var search = Console.ReadLine();
    if (search is null)
    {
        Console.WriteLine("Suche abgebrochen.");
        return;
    }

    var filteredItems = service.GetAll(search);
    if (openOnly)
    {
        filteredItems = filteredItems.Where(item => !item.IsCompleted).ToList();
    }

    if (filteredItems.Count == 0)
    {
        Console.WriteLine(openOnly ? "Keine passenden offenen ToDos gefunden." : "Keine passenden ToDos gefunden.");
        return;
    }

    PrintStatusSummary("Treffer", filteredItems);
    var matchingIds = filteredItems.Select(item => item.Id).ToHashSet();
    PrintTodoList(service.GetAll(), matchingIds);
}

static async Task CreateTodoAsync(ITodoService service)
{
    Console.Write("Titel: ");
    var title = Console.ReadLine();
    if (title is null)
    {
        Console.WriteLine("Eingabe abgebrochen. Keine Änderung gespeichert.");
        return;
    }

    Console.Write("Beschreibung (optional): ");
    var description = Console.ReadLine();
    if (description is null)
    {
        Console.WriteLine("Eingabe abgebrochen. Keine Änderung gespeichert.");
        return;
    }

    var result = await service.CreateAsync(title, description);
    Console.WriteLine(result.Message);
}

static async Task EditTodoAsync(ITodoService service)
{
    var selected = SelectTodo(service, "bearbeiten", out var number);

    if (selected is null)
    {
        return;
    }

    PrintSelectedTodo(number, selected);
    Console.Write("Neuer Titel (Enter behält den aktuellen): ");
    var title = Console.ReadLine();
    if (title is null)
    {
        Console.WriteLine("Eingabe abgebrochen. Keine Änderung gespeichert.");
        return;
    }

    Console.Write("Neue Beschreibung (Enter für Behalten oder Leeren): ");
    var description = Console.ReadLine();
    if (description is null)
    {
        Console.WriteLine("Eingabe abgebrochen. Keine Änderung gespeichert.");
        return;
    }

    title = string.IsNullOrWhiteSpace(title) ? selected.Title : title.Trim();
    description = description.Trim();
    if (description.Length == 0 && selected.Description.Length > 0)
    {
        Console.Write("Aktuelle Beschreibung leeren? [j/N]: ");
        var answer = Console.ReadLine();
        if (answer is null)
        {
            Console.WriteLine("Eingabe abgebrochen. Keine Änderung gespeichert.");
            return;
        }
        if (!IsYes(answer))
        {
            description = selected.Description;
        }
    }

    if (title == selected.Title && description == selected.Description)
    {
        Console.WriteLine("Keine Änderung gespeichert.");
        return;
    }

    var result = await service.UpdateAsync(selected.Id, title, description);
    Console.WriteLine(result.Message);
}

static async Task ToggleTodoStatusAsync(ITodoService service)
{
    var allItems = service.GetAll();

    if (allItems.Count == 0)
    {
        Console.WriteLine("Keine ToDos vorhanden.");
        return;
    }

    PrintTodoList(allItems);
    Console.WriteLine();

    Console.Write("Nummer des ToDos für Statuswechsel: ");

    if (!TryGetSelection(allItems.Count, out var index))
    {
        Console.WriteLine("Ungültige Nummer.");
        return;
    }

    var selected = allItems[index];
    var newStatus = !selected.IsCompleted;

    var result = await service.SetCompletedAsync(selected.Id, newStatus);
    Console.WriteLine(result.Message);
}

static async Task DeleteTodoAsync(ITodoService service)
{
    var selected = SelectTodo(service, "löschen", out var number);
    if (selected is null)
    {
        return;
    }

    PrintSelectedTodo(number, selected);
    Console.Write($"«{DisplayTaskText(selected.Title)}» wirklich löschen? [j/N]: ");
    if (!IsYes(Console.ReadLine()))
    {
        Console.WriteLine("Löschen abgebrochen. Keine Änderung gespeichert.");
        return;
    }

    var result = await service.DeleteAsync(selected.Id);
    Console.WriteLine(result.Message);
}

static void PrintSelectedTodo(int number, TodoItem item)
{
    Console.WriteLine();
    Console.WriteLine($"Ausgewählt: {FormatTodoRow(number, item)}");
}

static bool IsYes(string? answer) => answer?.Trim() is { } value &&
    (value.Equals("j", StringComparison.OrdinalIgnoreCase) ||
     value.Equals("ja", StringComparison.OrdinalIgnoreCase));

static TodoItem? SelectTodo(ITodoService service, string action, out int number)
{
    number = 0;
    var allItems = service.GetAll();

    if (allItems.Count == 0)
    {
        Console.WriteLine("Keine ToDos vorhanden.");
        return null;
    }

    PrintTodoList(allItems);
    Console.WriteLine();

    Console.Write($"Nummer des ToDos zum {action}: ");

    if (!TryGetSelection(allItems.Count, out var index))
    {
        Console.WriteLine("Ungültige Nummer.");
        return null;
    }

    number = index + 1;
    return allItems[index];
}

static bool TryGetSelection(int maxCount, out int selectedIndex)
{
    selectedIndex = -1;

    var input = Console.ReadLine();

    if (!int.TryParse(input, out var number))
    {
        return false;
    }

    if (number < 1 || number > maxCount)
    {
        return false;
    }

    selectedIndex = number - 1;
    return true;
}

static void PrintTodos(ITodoService service)
{
    var allItems = service.GetAll();

    if (allItems.Count == 0)
    {
        Console.WriteLine("Noch keine ToDos erfasst.");
        return;
    }

    PrintStatusSummary("ToDos", allItems);
    PrintTodoList(allItems);
}

static void PrintStatusSummary(string label, IReadOnlyList<TodoItem> items)
{
    int completed = items.Count(item => item.IsCompleted);
    Console.WriteLine($"{label}: {items.Count} ({items.Count - completed} offen, {completed} erledigt).");
}

static void PrintTodoList(IReadOnlyList<TodoItem> items, IReadOnlySet<Guid>? matchingIds = null)
{
    for (var i = 0; i < items.Count; i++)
    {
        var item = items[i];
        // Search results keep the number used by the full-list actions.
        if (matchingIds is not null && !matchingIds.Contains(item.Id))
        {
            continue;
        }

        Console.WriteLine(FormatTodoRow(i + 1, item));
    }
}

static string FormatTodoRow(int number, TodoItem item)
{
    var status = item.IsCompleted ? "Erledigt" : "Offen";
    var suffix = string.IsNullOrWhiteSpace(item.Description) ? string.Empty : $" | {DisplayTaskText(item.Description)}";
    return $"{number}. [{status,-8}] {DisplayTaskText(item.Title)}{suffix}";
}

// Render one logical task per row; leave the stored title and description untouched.
static string DisplayTaskText(string value)
{
    if (!value.Any(NeedsConsoleEscape)) return value;

    var display = new StringBuilder(value.Length);
    foreach (var character in value)
    {
        switch (character)
        {
            case '\r': display.Append(@"\r"); break;
            case '\n': display.Append(@"\n"); break;
            case '\t': display.Append(@"\t"); break;
            case '\\': display.Append(@"\\"); break;
            default:
                if (NeedsConsoleEscape(character)) display.Append($"\\u{(int)character:X4}");
                else display.Append(character);
                break;
        }
    }

    return display.ToString();
}

static bool NeedsConsoleEscape(char character) =>
    char.IsControl(character) ||
    character is '\\' or '\u2028' or '\u2029' ||
    // Escape explicit directional formatting, not Hebrew/Arabic text or emoji joiners.
    character is '\u061C' or '\u200E' or '\u200F' or
        >= '\u202A' and <= '\u202E' or
        >= '\u2066' and <= '\u2069';

static void Pause()
{
    Console.WriteLine();
    Console.WriteLine("Enter drücken zum Fortfahren...");
    Console.ReadLine();
}
