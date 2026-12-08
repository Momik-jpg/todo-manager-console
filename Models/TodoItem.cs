namespace TodoManagerConsole.Models;

public sealed class TodoItem
{
    public TodoItem(Guid id, string title, string description, bool isCompleted, DateTime? createdAt, DateTime? completedAt)
        : this(id, title, description, isCompleted,
            createdAt is { } created ? TodoTimestamp.FromDateTime(created) : null,
            completedAt is { } completed ? TodoTimestamp.FromDateTime(completed) : null, preserveStoredText: false)
    {
    }

    private TodoItem(Guid id, string title, string? description, bool isCompleted, TodoTimestamp? createdAt,
        TodoTimestamp? completedAt, bool preserveStoredText)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("Title must not be empty.", nameof(title));
        }

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        Title = preserveStoredText ? title : title.Trim();
        Description = (preserveStoredText ? description : description?.Trim()) ?? string.Empty;
        IsCompleted = isCompleted;
        // Older files may not record this date. Only Create assigns a new timestamp.
        CreatedAt = createdAt;
        CompletedAt = completedAt;
    }

    public Guid Id { get; }

    public string Title { get; private set; }

    public string Description { get; private set; }

    public bool IsCompleted { get; private set; }

    public TodoTimestamp? CreatedAt { get; }

    public TodoTimestamp? CompletedAt { get; private set; }

    public void Update(string title, string description)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("Title must not be empty.", nameof(title));
        }

        // The console passes existing values for fields the user kept.
        if (!string.Equals(title, Title, StringComparison.Ordinal)) Title = title.Trim();
        if (!string.Equals(description, Description, StringComparison.Ordinal))
        {
            Description = description?.Trim() ?? string.Empty;
        }
    }

    public void SetCompleted(bool completed)
    {
        if (completed && !IsCompleted)
        {
            IsCompleted = true;
            CompletedAt = TodoTimestamp.FromDateTime(DateTime.UtcNow);
            return;
        }

        if (!completed && IsCompleted)
        {
            IsCompleted = false;
            CompletedAt = null;
        }
    }

    internal static TodoItem FromStorage(Guid id, string title, string? description, bool isCompleted,
        TodoTimestamp? createdAt, TodoTimestamp? completedAt) =>
        new(id, title, description, isCompleted, createdAt, completedAt, preserveStoredText: true);

    internal TodoItem Copy() => FromStorage(Id, Title, Description, IsCompleted, CreatedAt, CompletedAt);

    public static TodoItem Create(string title, string description)
    {
        return new TodoItem(Guid.NewGuid(), title, description, false, DateTime.UtcNow, null);
    }
}
