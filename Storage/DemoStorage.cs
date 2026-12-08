using TodoManagerConsole.Models;

namespace TodoManagerConsole.Storage;

internal sealed class DemoStorage : IFileStorage
{
    private static readonly DateTime ExampleDay = new(2026, 1, 12, 9, 0, 0, DateTimeKind.Utc);

    private TodoStorageModel[] _items =
    [
        new()
        {
            Id = new Guid("00000000-0000-4000-8000-000000000001"),
            Title = "Mathematik üben",
            Description = "Raum B24",
            CreatedAt = TodoTimestamp.FromDateTime(ExampleDay.AddHours(2))
        },
        new()
        {
            Id = new Guid("00000000-0000-4000-8000-000000000002"),
            Title = "Projekt-README prüfen",
            Description = "Startbefehl und Beispiel ergänzen",
            CreatedAt = TodoTimestamp.FromDateTime(ExampleDay.AddHours(1))
        },
        new()
        {
            Id = new Guid("00000000-0000-4000-8000-000000000003"),
            Title = "Testlauf exportieren",
            Description = "Beispieldaten für die Demo",
            CreatedAt = TodoTimestamp.FromDateTime(ExampleDay),
            IsCompleted = true,
            CompletedAt = TodoTimestamp.FromDateTime(ExampleDay.AddMinutes(20))
        }
    ];

    public Task<IReadOnlyList<TodoStorageModel>> LoadAsync() => Task.FromResult<IReadOnlyList<TodoStorageModel>>(_items);

    public Task SaveAsync(IEnumerable<TodoStorageModel> items)
    {
        _items = items.ToArray();
        return Task.CompletedTask;
    }
}
