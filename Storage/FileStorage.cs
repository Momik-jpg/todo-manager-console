using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TodoManagerConsole.Storage;

public sealed class FileStorage : IFileStorage
{
    private const int MaxStoreBytes = 16 * 1024 * 1024;
    private const string OversizedStoreMessage =
        "Die Speicherdatei darf höchstens 16 MiB gross sein. Die Originaldatei bleibt unverändert.";

    private const string UnsupportedEncodingMessage =
        "Die Speicherdatei muss UTF-8-kodiert sein. Speichere zuerst eine Kopie als UTF-8. " +
        "Die Originaldatei bleibt unverändert.";

    private const string UnsupportedFormatMessage =
        "Die Datei verwendet ein nicht unterstütztes Speicherformat. " +
        "Die Originaldatei bleibt unverändert.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _filePath;
    private bool _loadFailed;
    private bool _revisionKnown;
    private byte[]? _lastRevision;

    public string? LastRecoveryBackupPath { get; private set; }

    public FileStorage(string filePath)
    {
        _filePath = filePath;
    }

    public async Task<IReadOnlyList<TodoStorageModel>> LoadAsync()
    {
        LastRecoveryBackupPath = null;
        _loadFailed = true;
        byte[] bytes;
        try
        {
            // Hash exactly the bytes used to initialise this session.
            await using var input = new FileStream(_filePath, FileMode.Open, FileAccess.Read,
                FileShare.Read, bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var length = input.Length;
            RejectOversizedStore(length);
            bytes = new byte[(int)length];
            await input.ReadExactlyAsync(bytes);
            // Do not parse a truncated snapshot if another writer grew the file.
            if (input.ReadByte() != -1)
            {
                throw new IOException("Die Speicherdatei wurde während des Ladens geändert. Starte den ToDo-Manager neu.");
            }
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            // Unlike File.Exists, opening the file distinguishes "missing" from
            // other errors such as an unreadable file or a directory at this path.
            RememberRevision(null);
            return Array.Empty<TodoStorageModel>();
        }

        if (HasUnsupportedUnicodePreamble(bytes))
        {
            throw new InvalidDataException(UnsupportedEncodingMessage);
        }

        var revision = SHA256.HashData(bytes);
        try
        {
            var bomLength = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            using var document = JsonDocument.Parse(bytes.AsMemory(bomLength));
            if (document.RootElement.ValueKind is not (JsonValueKind.Array or JsonValueKind.Null))
            {
                // Valid JSON may be a different export or a newer versioned format.
                // Leave it in place rather than opening an apparently empty store.
                throw new InvalidDataException(UnsupportedFormatMessage);
            }
            RejectDuplicateTaskFields(document.RootElement);
            List<TodoStorageModel>? items;
            try
            {
                items = document.RootElement.Deserialize<List<TodoStorageModel>>(JsonOptions);
            }
            catch (JsonException error)
            {
                // The JSON was parsed successfully. An unsupported value type
                // is not a reason to move the store and start from scratch.
                throw new InvalidDataException(UnsupportedFormatMessage, error);
            }
            if (items is null || (items.Count > 0 && items.All(item => item is null)))
            {
                throw new JsonException("Die ToDo-Datei muss eine Liste mit gültigen Einträgen enthalten.");
            }

            var missingTaskIndex = items.FindIndex(item => item is null);
            if (missingTaskIndex >= 0)
            {
                // A null entry must not hide real tasks or trigger an empty start.
                throw new InvalidDataException(
                    $"Aufgabe an Position {missingTaskIndex + 1} ist null. " +
                    "Prüfe eine Kopie der Datei. Die Originaldatei bleibt unverändert.");
            }

            for (var index = 0; index < items.Count; index++)
            {
                if (items[index].UnrecognizedFields is { Count: > 0 })
                {
                    throw new InvalidDataException(
                        $"Aufgabe an Position {index + 1} enthält nicht unterstützte Felder. " +
                        "Öffne die Datei mit der passenden App-Version. Die Originaldatei bleibt unverändert.");
                }
            }

            RememberRevision(revision);
            return items;
        }
        catch (JsonException)
        {
            if (IsValidJsonInBomlessUnicode(bytes))
            {
                throw new InvalidDataException(UnsupportedEncodingMessage);
            }

            // A different process might have replaced the bad file since we read it.
            await EnsureUnchangedAsync(revision);
            var backupPath = $"{_filePath}.corrupt-{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}-{Guid.NewGuid():N}.json";
            File.Move(_filePath, backupPath, overwrite: false);
            LastRecoveryBackupPath = backupPath;
            RememberRevision(null);
            return Array.Empty<TodoStorageModel>();
        }
    }

    public async Task SaveAsync(IEnumerable<TodoStorageModel> items)
    {
        if (_loadFailed)
        {
            throw new InvalidOperationException("Speichern ist nach einem Ladefehler gesperrt. Die Originaldatei bleibt erhalten.");
        }

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        var writeOptions = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            BufferSize = 4096,
            Options = FileOptions.Asynchronous | FileOptions.WriteThrough
        };
        if (!OperatingSystem.IsWindows())
        {
            writeOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        try
        {
            await using (var stream = new FileStream(temporaryPath, writeOptions))
            {
                await JsonSerializer.SerializeAsync(stream, items, JsonOptions);
                await stream.FlushAsync();
                RejectOversizedStore(stream.Length);
            }

            var savedRevision = await ReadRevisionAsync(temporaryPath);
            if (_revisionKnown)
            {
                // The application lock is cooperative; an editor can still change the file.
                await EnsureUnchangedAsync(_lastRevision);
            }

            // A rename publishes the staging file's permissions with its contents.
            if (!OperatingSystem.IsWindows() && File.Exists(_filePath))
            {
                File.SetUnixFileMode(temporaryPath, File.GetUnixFileMode(_filePath));
            }

            File.Move(temporaryPath, _filePath, overwrite: !_revisionKnown || _lastRevision is not null);
            RememberRevision(savedRevision);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    // UTF-16 LE also matches the beginning of a UTF-32 LE BOM.
    // Recognized non-UTF-8 encodings are not evidence of corrupt JSON.
    private static bool HasUnsupportedUnicodePreamble(ReadOnlySpan<byte> bytes) =>
        bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] or [0x00, 0x00, 0xFE, 0xFF, ..];

    private static bool IsValidJsonInBomlessUnicode(ReadOnlySpan<byte> bytes)
    {
        // Try an alternative only if the initial JSON token (or leading space)
        // has the byte layout of an ASCII UTF-16/32 code unit. A zero byte by
        // itself is not proof of a particular encoding.
        Encoding? candidate = bytes switch
        {
            [var first, 0, 0, 0, ..] when IsJsonStart(first) => new UTF32Encoding(false, false, true),
            [0, 0, 0, var first, ..] when IsJsonStart(first) => new UTF32Encoding(true, false, true),
            [var first, 0, ..] when IsJsonStart(first) => new UnicodeEncoding(false, false, true),
            [0, var first, ..] when IsJsonStart(first) => new UnicodeEncoding(true, false, true),
            _ => null
        };
        if (candidate is null) return false;

        try
        {
            // Require a complete, strictly decoded JSON document before refusing
            // recovery. Never migrate a draft or copy decoded data in place.
            using var document = JsonDocument.Parse(candidate.GetString(bytes));
            return true;
        }
        catch (Exception error) when (error is DecoderFallbackException or JsonException)
        {
            return false;
        }
    }

    private static bool IsJsonStart(byte value) => value is
        (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or
        (byte)'[' or (byte)'{' or (byte)'"' or (byte)'t' or (byte)'f' or (byte)'n' or
        (byte)'-' or >= (byte)'0' and <= (byte)'9';

    private static void RejectOversizedStore(long bytes)
    {
        if (bytes > MaxStoreBytes) throw new InvalidDataException(OversizedStoreMessage);
    }

    private static void RejectDuplicateTaskFields(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array) return;

        var names = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        foreach (var item in root.EnumerateArray())
        {
            position++;
            if (item.ValueKind != JsonValueKind.Object) continue;

            names.Clear();
            foreach (var property in item.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    // Ambiguous data is intentionally not treated as corrupt JSON:
                    // keep the file where it is, rather than picking the last value.
                    throw new InvalidDataException(
                        $"Aufgabe an Position {position} enthält doppelte JSON-Felder. " +
                        "Prüfe die Datei oder eine Sicherung. Die Originaldatei bleibt unverändert.");
                }
            }
        }
    }

    private void RememberRevision(byte[]? revision)
    {
        _lastRevision = revision;
        _revisionKnown = true;
        _loadFailed = false;
    }

    private async Task EnsureUnchangedAsync(byte[]? expected)
    {
        var current = await ReadRevisionAsync(_filePath);
        if (expected is null ? current is not null : current is null || !expected.AsSpan().SequenceEqual(current))
        {
            throw new InvalidDataException(
                "Die Speicherdatei wurde seit dem Laden geändert. Starte den ToDo-Manager neu, bevor du speicherst.");
        }
    }

    private static async Task<byte[]?> ReadRevisionAsync(string path)
    {
        try
        {
            await using var input = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read, bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            RejectOversizedStore(input.Length);

            // Re-check the same limit if a file grows after opening it. Reading
            // up to one byte beyond the limit distinguishes exact size from growth.
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[16 * 1024];
            var total = 0;
            while (true)
            {
                var remaining = Math.Min(buffer.Length, MaxStoreBytes + 1 - total);
                var count = await input.ReadAsync(buffer.AsMemory(0, remaining));
                if (count == 0) return hash.GetHashAndReset();
                total += count;
                RejectOversizedStore(total);
                hash.AppendData(buffer.AsSpan(0, count));
            }
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
