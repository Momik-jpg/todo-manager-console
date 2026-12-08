using System.Globalization;
using TodoManagerConsole.Models;
using TodoManagerConsole.Storage;

namespace TodoManagerConsole.Services;

public sealed class TodoService : ITodoService
{
    private const CompareOptions SearchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
    private static readonly CompareInfo SearchComparer = CultureInfo.InvariantCulture.CompareInfo;

    private readonly TodoList _todoList;
    private readonly IFileStorage _fileStorage;

    public TodoService(TodoList todoList, IFileStorage fileStorage)
    {
        _todoList = todoList;
        _fileStorage = fileStorage;
    }

    public async Task InitializeAsync()
    {
        var storedItems = await _fileStorage.LoadAsync();
        var firstPositionById = new Dictionary<Guid, int>();
        for (var index = 0; index < storedItems.Count; index++)
        {
            var item = storedItems[index];
            var position = index + 1;
            // The domain constructor substitutes a new ID for Guid.Empty. Never
            // do that to a stored item: a restart would change its identity.
            if (item.Id == Guid.Empty)
            {
                throw new InvalidDataException(
                    $"Aufgabe ohne gültige ID an Position {position}. Die Originaldatei bleibt unverändert.");
            }

            if (string.IsNullOrWhiteSpace(item.Title))
            {
                throw new InvalidDataException(
                    $"Aufgabe an Position {position} hat keinen gültigen Titel. Die Originaldatei bleibt unverändert.");
            }

            if (!firstPositionById.TryAdd(item.Id, position))
            {
                throw new InvalidDataException(
                    $"Aufgaben an Position {firstPositionById[item.Id]} und {position} haben dieselbe ID. " +
                    "Die Originaldatei bleibt unverändert.");
            }
        }

        var loadedItems = storedItems.Select(item =>
            TodoItem.FromStorage(item.Id, item.Title, item.Description, item.IsCompleted, item.CreatedAt, item.CompletedAt)).ToList();

        _todoList.ReplaceAll(loadedItems);
    }

    public IReadOnlyList<TodoItem> GetAll(string? searchTerm = null)
    {
        var query = _todoList.Items.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var terms = NormalizeSearchText(searchTerm)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(term => (
                    Original: term,
                    Expanded: ExpandGermanSearchLetters(term),
                    // An ignorable term otherwise matches even an unrelated string at index 0.
                    HasSearchWeight: SearchComparer.Compare(term, string.Empty, SearchOptions) != 0))
                .ToArray();
            query = query.Where(item =>
            {
                var title = NormalizeSearchText(item.Title);
                var description = NormalizeSearchText(item.Description);
                var expandedTitle = ExpandGermanSearchLetters(title);
                var expandedDescription = ExpandGermanSearchLetters(description);
                return terms.All(term =>
                    ContainsSearchTerm(title, term.Original, term.HasSearchWeight) ||
                    ContainsSearchTerm(description, term.Original, term.HasSearchWeight) ||
                    expandedTitle.Contains(term.Expanded, StringComparison.OrdinalIgnoreCase) ||
                    expandedDescription.Contains(term.Expanded, StringComparison.OrdinalIgnoreCase));
            });
        }

        return query
            .OrderBy(item => item.IsCompleted)
            .ThenByDescending(item => item.CreatedAt?.SortTicks)
            .ToList();
    }

    public async Task<(bool Success, string Message)> CreateAsync(string title, string description)
    {
        var validationError = ValidateTitle(title);
        if (validationError is not null)
        {
            return (false, validationError);
        }

        var item = TodoItem.Create(title, description);
        await PersistThenReplaceAsync(_todoList.Items.Append(item));

        return (true, "ToDo wurde erstellt.");
    }

    public async Task<(bool Success, string Message)> UpdateAsync(Guid id, string title, string description)
    {
        var existing = _todoList.FindById(id);
        if (existing is null)
        {
            return (false, "ToDo nicht gefunden.");
        }

        // Older files can contain longer titles. Only apply the current length
        // limit to a changed title, not to an unrelated description update.
        if (!string.Equals(title, existing.Title, StringComparison.Ordinal))
        {
            var validationError = ValidateTitle(title);
            if (validationError is not null)
            {
                return (false, validationError);
            }
        }

        var updatedItems = CloneItems();
        updatedItems.Single(item => item.Id == id).Update(title, description);
        await PersistThenReplaceAsync(updatedItems);

        return (true, "ToDo wurde aktualisiert.");
    }

    public async Task<(bool Success, string Message)> SetCompletedAsync(Guid id, bool completed)
    {
        if (_todoList.FindById(id) is null)
        {
            return (false, "ToDo nicht gefunden.");
        }

        var updatedItems = CloneItems();
        updatedItems.Single(item => item.Id == id).SetCompleted(completed);
        await PersistThenReplaceAsync(updatedItems);

        var statusText = completed ? "erledigt" : "offen";
        return (true, $"Status wurde auf '{statusText}' gesetzt.");
    }

    public async Task<(bool Success, string Message)> DeleteAsync(Guid id)
    {
        if (_todoList.FindById(id) is null)
        {
            return (false, "ToDo nicht gefunden.");
        }

        await PersistThenReplaceAsync(_todoList.Items.Where(item => item.Id != id));
        return (true, "ToDo wurde gelöscht.");
    }

    private List<TodoItem> CloneItems()
    {
        return _todoList.Items.Select(item => item.Copy()).ToList();
    }

    private async Task PersistThenReplaceAsync(IEnumerable<TodoItem> candidateItems)
    {
        var candidates = candidateItems.ToList();
        var payload = candidates.Select(item => new TodoStorageModel
        {
            Id = item.Id,
            Title = item.Title,
            Description = item.Description,
            IsCompleted = item.IsCompleted,
            CreatedAt = item.CreatedAt,
            CompletedAt = item.CompletedAt
        }).ToList();

        await _fileStorage.SaveAsync(payload);
        _todoList.ReplaceAll(candidates);
    }

    private static bool ContainsSearchTerm(string text, string term, bool hasSearchWeight) =>
        text.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        (hasSearchWeight && SearchComparer.IndexOf(text, term, SearchOptions) >= 0);

    private static string NormalizeSearchText(string text)
    {
        try
        {
            return text.Normalize();
        }
        catch (ArgumentException)
        {
            // If an in-memory string contains invalid UTF-16, still allow literal search.
            return text;
        }
    }

    // Expand real umlauts; do not contract ordinary letter pairs such as the "au" in Bauer.
    private static string ExpandGermanSearchLetters(string text) => text
        .Replace("ä", "ae").Replace("Ä", "Ae")
        .Replace("ö", "oe").Replace("Ö", "Oe")
        .Replace("ü", "ue").Replace("Ü", "Ue")
        .Replace("ß", "ss").Replace("ẞ", "SS");

    private static string? ValidateTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "Titel darf nicht leer sein.";
        }

        const int maxTitleCharacters = 80;
        var trimmed = title.Trim();
        // A composed accent or emoji can occupy several UTF-16 code units.
        if (trimmed.Length > maxTitleCharacters &&
            new StringInfo(trimmed).LengthInTextElements > maxTitleCharacters)
        {
            return "Titel darf maximal 80 Zeichen lang sein.";
        }

        return null;
    }
}
