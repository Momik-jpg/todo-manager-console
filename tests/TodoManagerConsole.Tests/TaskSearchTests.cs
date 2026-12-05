using TodoManagerConsole.Models;
using TodoManagerConsole.Services;
using TodoManagerConsole.Storage;
using Xunit;

namespace TodoManagerConsole.Tests;

public sealed class TaskSearchTests
{
    [Fact]
    public void CanonicallyEquivalentLettersMatchWithoutRewritingStoredText()
    {
        var items = new TodoList();
        var task = TodoItem.Create("U\u0308berblick", "Résumé prüfen");
        items.ReplaceAll([task, TodoItem.Create("Irrelevant", "")]);
        var service = new TodoService(items, new NoIoStorage());

        Assert.Same(task, Assert.Single(service.GetAll("  ÜBERBLICK  ")));
        Assert.Same(task, Assert.Single(service.GetAll("re\u0301sume\u0301")));
        Assert.Equal("U\u0308berblick", task.Title);
    }

    [Fact]
    public void AllWordsMustOccurAcrossTitleAndDescriptionRegardlessOfOrder()
    {
        var items = new TodoList();
        var match = TodoItem.Create("Mathematik", "Raum B24 · Übung");
        items.ReplaceAll([match, TodoItem.Create("Mathematik", "Raum A23"), TodoItem.Create("Physik", "Raum B24")]);
        var service = new TodoService(items, new NoIoStorage());

        Assert.Same(match, Assert.Single(service.GetAll("  B24\u00a0   Mathe  ")));
        Assert.Same(match, Assert.Single(service.GetAll("übung  MATHE")));
        Assert.Empty(service.GetAll("B24 Mathematik Projekt"));
    }

    private sealed class NoIoStorage : IFileStorage
    {
        public Task<IReadOnlyList<TodoStorageModel>> LoadAsync() => throw new InvalidOperationException();
        public Task SaveAsync(IEnumerable<TodoStorageModel> items) => throw new InvalidOperationException();
    }
}
