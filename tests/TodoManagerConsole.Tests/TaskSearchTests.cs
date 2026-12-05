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

    private sealed class NoIoStorage : IFileStorage
    {
        public Task<IReadOnlyList<TodoStorageModel>> LoadAsync() => throw new InvalidOperationException();
        public Task SaveAsync(IEnumerable<TodoStorageModel> items) => throw new InvalidOperationException();
    }
}
