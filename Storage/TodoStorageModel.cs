using System.Text.Json;
using System.Text.Json.Serialization;
using TodoManagerConsole.Models;

namespace TodoManagerConsole.Storage;

public sealed class TodoStorageModel
{
    public Guid Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public bool IsCompleted { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TodoTimestamp? CreatedAt { get; set; }

    public TodoTimestamp? CompletedAt { get; set; }

    // Capture newer fields so FileStorage can refuse a lossy edit.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnrecognizedFields { get; set; }
}
