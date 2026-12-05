using System.Diagnostics;
using Xunit;

namespace TodoManagerConsole.Tests;

public sealed class ConsoleEntryPointTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"todo-console-{Guid.NewGuid():N}");
    private string StoragePath => Path.Combine(_directory, "demo", "todo file.json");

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

    [Fact]
    public async Task ExplicitStorageCanBeReopenedAndSearched()
    {
        var created = await RunAsync("3\nOrbit-Aufgabe\n\n\n7\n", "--storage", StoragePath);
        Assert.Equal(0, created.ExitCode);
        Assert.Contains("ToDo wurde erstellt", created.Out);

        var search = await RunAsync("2\norbit\n\n7\n", "--storage", StoragePath);

        Assert.Equal(0, search.ExitCode);
        Assert.Contains("Orbit-Aufgabe", search.Out);
    }

    [Fact]
    public async Task MissingStoragePathReturnsUsageError()
    {
        var result = await RunAsync("", "--storage");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("--storage", result.Error);
    }

    private static async Task<(int ExitCode, string Out, string Error)> RunAsync(string input, params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "TodoManagerConsole.dll"));
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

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
