using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TodoManagerConsole.Models;

[JsonConverter(typeof(TodoTimestampConverter))]
public sealed record TodoTimestamp
{
    internal TodoTimestamp(string text, long sortTicks)
    {
        Text = text;
        SortTicks = sortTicks;
    }

    internal string Text { get; }
    internal long SortTicks { get; }

    internal static TodoTimestamp FromDateTime(DateTime value) =>
        new(value.ToString("O", CultureInfo.InvariantCulture),
            value.Kind == DateTimeKind.Local ? value.ToUniversalTime().Ticks : value.Ticks);
}

internal sealed class TodoTimestampConverter : JsonConverter<TodoTimestamp>
{
    public override TodoTimestamp Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString()!;
            if (reader.TryGetDateTime(out var legacy) && legacy.Kind == DateTimeKind.Unspecified)
            {
                // Legacy timestamps were stored without a timezone. Keep their
                // nominal ordering and preserve the original value, without
                // turning it into a claimed instant in the current timezone.
                return new TodoTimestamp(text, legacy.Ticks);
            }
            if (reader.TryGetDateTimeOffset(out var instant))
            {
                return new TodoTimestamp(text, instant.UtcTicks);
            }
        }
        throw new JsonException("Unsupported task timestamp");
    }

    public override void Write(Utf8JsonWriter writer, TodoTimestamp value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Text);
}
