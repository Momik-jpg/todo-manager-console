using TodoManagerConsole.Storage;
using Xunit;

namespace TodoManagerConsole.Tests;

public sealed class CorruptFileRecoveryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"todo-recovery-{Guid.NewGuid():N}");
    private string FilePath => Path.Combine(_directory, "todos.json");

    public CorruptFileRecoveryTests() => Directory.CreateDirectory(_directory);

    [Theory]
    [InlineData("{broken")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[null]")]
    public async Task InvalidData_IsPreservedExactly_AndFreshStoreCanBeSaved(string original)
    {
        await File.WriteAllTextAsync(FilePath, original);
        var storage = new FileStorage(FilePath);

        Assert.Empty(await storage.LoadAsync());
        var backup = storage.LastRecoveryBackupPath;
        Assert.NotNull(backup);
        Assert.Equal(original, await File.ReadAllTextAsync(backup!));
        Assert.False(File.Exists(FilePath));

        await storage.SaveAsync(new[] { new TodoStorageModel { Id = Guid.NewGuid(), Title = "Recovered" } });
        var reloaded = await storage.LoadAsync();

        Assert.Equal("Recovered", Assert.Single(reloaded).Title);
        Assert.Null(storage.LastRecoveryBackupPath);
        Assert.Equal(original, await File.ReadAllTextAsync(backup!));
    }

    [Fact]
    public async Task NullAlongsideRealTasksDoesNotQuarantineTheFileOrAllowSaving()
    {
        const string original = """[{"Id":"6473c1d1-6d65-4c32-ba97-58408006e5af","Title":"Behalten"}, null]""";
        await File.WriteAllTextAsync(FilePath, original);
        var storage = new FileStorage(FilePath);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => storage.LoadAsync());
        Assert.Contains("Position 2", error.Message);
        Assert.Null(storage.LastRecoveryBackupPath);
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.Equal(original, await File.ReadAllTextAsync(FilePath));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task RepeatedRecovery_CreatesSeparateBackups()
    {
        var storage = new FileStorage(FilePath);
        await File.WriteAllTextAsync(FilePath, "first damaged file");
        await storage.LoadAsync();
        var firstBackup = storage.LastRecoveryBackupPath!;
        await File.WriteAllTextAsync(FilePath, "second damaged file");
        await storage.LoadAsync();

        Assert.NotEqual(firstBackup, storage.LastRecoveryBackupPath);
        Assert.Equal("first damaged file", await File.ReadAllTextAsync(firstBackup));
        Assert.Equal("second damaged file", await File.ReadAllTextAsync(storage.LastRecoveryBackupPath!));
    }

    [Fact]
    public async Task ReadFailure_DoesNotBecomeRecovery_AndBlocksSaveUntilSuccessfulLoad()
    {
        await File.WriteAllTextAsync(FilePath, "[]");
        var storage = new FileStorage(FilePath);
        using (var lockedFile = new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => storage.LoadAsync());
            Assert.Null(storage.LastRecoveryBackupPath);
            await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        }

        Assert.Equal("[]", await File.ReadAllTextAsync(FilePath));
        Assert.Empty(await storage.LoadAsync());
        await storage.SaveAsync(Array.Empty<TodoStorageModel>());
        Assert.Empty(Directory.GetFiles(_directory, "*.corrupt-*"));
    }

    [Theory]
    [InlineData("""{"schemaVersion":2,"items":[{"Title":"Nur im neueren Format"}]}""")]
    [InlineData("""{"export":"not-a-task-list"}""")]
    [InlineData("true")]
    [InlineData("""[{"Title":{"de":"Aufgabe","en":"Task"}}]""")]
    [InlineData("""[{"IsCompleted":"later"}]""")]
    [InlineData("""[{"Title":"Original","CreatedAt":"kein Datum"}]""")]
    [InlineData("""[{"Title":"Original","CompletedAt":123}]""")]
    public async Task SyntacticallyValidJsonInAnUnsupportedFormatRemainsInPlace(string original)
    {
        await File.WriteAllTextAsync(FilePath, original);
        var before = await File.ReadAllBytesAsync(FilePath);
        var storage = new FileStorage(FilePath);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => storage.LoadAsync());
        Assert.Contains("nicht unterstütztes Speicherformat", error.Message);
        Assert.Null(storage.LastRecoveryBackupPath);
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.Equal(before, await File.ReadAllBytesAsync(FilePath));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task UnrecognizedFieldsDoNotQuarantineTheFileAndBlockASubsequentSave()
    {
        const string original = """[{"Title":"Original","FutureField":{"Enabled":true}}]""";
        await File.WriteAllTextAsync(FilePath, original);
        var storage = new FileStorage(FilePath);

        await Assert.ThrowsAsync<InvalidDataException>(() => storage.LoadAsync());
        Assert.Null(storage.LastRecoveryBackupPath);
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.Equal(original, await File.ReadAllTextAsync(FilePath));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));
    }

    [Theory]
    [InlineData("""[{"Title":"First","Title":"Second"}]""")]
    [InlineData("""[{"Title":"First","\u0054itle":"Second"}]""")]
    public async Task DuplicateFieldsDoNotQuarantineTheFileAndBlockSave(string original)
    {
        await File.WriteAllTextAsync(FilePath, original);
        var before = await File.ReadAllBytesAsync(FilePath);
        var storage = new FileStorage(FilePath);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => storage.LoadAsync());
        Assert.Contains("doppelte JSON-Felder", error.Message);
        Assert.Null(storage.LastRecoveryBackupPath);
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.Equal(before, await File.ReadAllBytesAsync(FilePath));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));
    }

    private const int StorageLimit = 16 * 1024 * 1024;

    [Fact]
    public async Task OversizedStoreStaysInPlaceAndDoesNotAllowSaving()
    {
        // Invalid JSON at the beginning must not trigger recovery of an oversized file.
        await using (var stream = File.Create(FilePath))
        {
            stream.WriteByte((byte)'!');
            stream.SetLength(StorageLimit + 1);
        }
        var before = await File.ReadAllBytesAsync(FilePath);
        var storage = new FileStorage(FilePath);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => storage.LoadAsync());
        Assert.Contains("16 MiB", error.Message);
        Assert.Null(storage.LastRecoveryBackupPath);
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));
        Assert.Equal(before, await File.ReadAllBytesAsync(FilePath));
    }

    [Fact]
    public async Task StoreAtByteLimitCanBeOpened()
    {
        await File.WriteAllTextAsync(FilePath, "[]" + new string(' ', StorageLimit - 2));
        var storage = new FileStorage(FilePath);

        Assert.Equal(StorageLimit, new FileInfo(FilePath).Length);
        Assert.Empty(await storage.LoadAsync());
        Assert.Null(storage.LastRecoveryBackupPath);

        await storage.SaveAsync(Array.Empty<TodoStorageModel>());
        Assert.Equal("[]", await File.ReadAllTextAsync(FilePath));
    }

    [Fact]
    public async Task ExternalOversizedReplacementIsRejectedDuringRevisionCheck()
    {
        await File.WriteAllTextAsync(FilePath, "[]");
        var storage = new FileStorage(FilePath);
        Assert.Empty(await storage.LoadAsync());

        await using (var replacement = File.Create(FilePath))
        {
            replacement.WriteByte((byte)'[');
            replacement.SetLength(StorageLimit + 1);
        }

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.Contains("16 MiB", error.Message);
        Assert.Equal(StorageLimit + 1L, new FileInfo(FilePath).Length);
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));
        await using var remaining = File.OpenRead(FilePath);
        Assert.Equal((int)'[', remaining.ReadByte());
    }

    [Fact]
    public async Task OversizedSaveKeepsOriginalAndAllowsALaterSmallSave()
    {
        const string original = "[]";
        await File.WriteAllTextAsync(FilePath, original);
        var storage = new FileStorage(FilePath);
        Assert.Empty(await storage.LoadAsync());
        var oversized = new TodoStorageModel
        {
            Id = Guid.NewGuid(),
            Title = "Long description",
            Description = new string('a', StorageLimit)
        };

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => storage.SaveAsync(new[] { oversized }));
        Assert.Contains("16 MiB", error.Message);
        Assert.Equal(original, await File.ReadAllTextAsync(FilePath));
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));

        oversized.Description = "Short description";
        await storage.SaveAsync(new[] { oversized });
        Assert.Equal("Short description", Assert.Single(await storage.LoadAsync()).Description);
    }

    [Fact]
    public async Task Utf8BomRemainsReadableAndOwnSuccessiveSavesAreAllowed()
    {
        await File.WriteAllTextAsync(FilePath, "[]", new System.Text.UTF8Encoding(true));
        var storage = new FileStorage(FilePath);
        Assert.Empty(await storage.LoadAsync());
        Assert.Null(storage.LastRecoveryBackupPath);

        await storage.SaveAsync(Array.Empty<TodoStorageModel>());
        await storage.SaveAsync(new[] { new TodoStorageModel { Id = Guid.NewGuid(), Title = "Eigenes ToDo" } });
        Assert.Equal("Eigenes ToDo", Assert.Single(await storage.LoadAsync()).Title);
    }

    [Fact]
    public async Task ExternalRemovalAfterLoadDoesNotSilentlyRecreateOldData()
    {
        await File.WriteAllTextAsync(FilePath, "[]");
        var storage = new FileStorage(FilePath);
        Assert.Empty(await storage.LoadAsync());
        File.Delete(FilePath);

        await Assert.ThrowsAsync<InvalidDataException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.False(File.Exists(FilePath));
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task MissingFile_StartsEmpty_WithoutRecoveryWarning()
    {
        var storage = new FileStorage(FilePath);
        Assert.Empty(await storage.LoadAsync());
        Assert.Null(storage.LastRecoveryBackupPath);
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task DirectoryAtTheJsonPathIsNotAnEmptyStore()
    {
        Directory.CreateDirectory(FilePath);
        var marker = Path.Combine(FilePath, "keep.txt");
        await File.WriteAllTextAsync(marker, "Unverändert");
        var storage = new FileStorage(FilePath);

        var failure = await Record.ExceptionAsync(() => storage.LoadAsync());
        Assert.True(failure is UnauthorizedAccessException or IOException);
        Assert.Null(storage.LastRecoveryBackupPath);
        await Assert.ThrowsAsync<InvalidOperationException>(() => storage.SaveAsync(Array.Empty<TodoStorageModel>()));
        Assert.Equal("Unverändert", await File.ReadAllTextAsync(marker));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
