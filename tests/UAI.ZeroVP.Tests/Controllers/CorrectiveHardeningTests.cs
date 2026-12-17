using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using UAI.ZeroVP.API.Controllers;
using UAI.ZeroVP.Data.Abstractions;
using UAI.ZeroVP.Data.Entities;
using UAI.ZeroVP.Data.InMemory;
using UAI.ZeroVP.Data.Json;
using UAI.ZeroVP.DTO.Enums;
using UAI.ZeroVP.DTO.Requests;

namespace UAI.ZeroVP.Tests.Controllers;

public sealed class CorrectiveHardeningTests
{
    private static readonly DateTimeOffset Created = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static TodoItem NewItem() => new()
    {
        Id = Guid.NewGuid(), Title = "Original", UserId = TestUsers.Default,
        CreatedAtUtc = Created, UpdatedAtUtc = Created
    };

    [Theory]
    [InlineData(false, 2)] // Ahead version must not be used to overwrite an older snapshot.
    [InlineData(true, 2)]
    [InlineData(false, 1)] // Ordinary same-version race must still conflict at the repository.
    [InlineData(true, 1)]
    public async Task Update_SnapshotRace_PreservesWinner(bool json, long requestedVersion)
    {
        var directory = Directory.CreateTempSubdirectory("ZeroVP-corrective-");
        try
        {
            ITodoRepository inner = json
                ? new JsonFileTodoRepository(new JsonFileTodoOptions
                    { FilePath = Path.Combine(directory.FullName, "todos.json"), SeedSampleData = false })
                : new InMemoryTodoRepository(new InMemoryTodoOptions { SeedSampleData = false });
            var original = await inner.AddAsync(NewItem());
            var winnerTime = Created.AddHours(1);
            var repository = new InterleavingRepository(inner, winnerTime);
            var controller = new TodosController(repository, new FixedTimeProvider(Created.AddHours(2)),
                NullLogger<TodosController>.Instance);

            var response = await controller.Update(original.Id, new UpdateTodoItemRequest
            {
                Title = "Losing update", UserId = TestUsers.Default, IsCompleted = true, Version = requestedVersion
            }, CancellationToken.None);

            Assert.Equal(409, Assert.IsType<ObjectResult>(response.Result).StatusCode);
            var stored = Assert.IsType<TodoItem>(await inner.GetByIdAsync(original.Id));
            Assert.Equal("Winner", stored.Title);
            Assert.True(stored.IsCompleted);
            Assert.Equal(winnerTime, stored.CompletedAtUtc);
            Assert.Equal(2L, stored.Version);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidWrites_RejectEveryInvariantWithoutChangingStore(bool json)
    {
        var directory = Directory.CreateTempSubdirectory("ZeroVP-invariants-");
        var path = Path.Combine(directory.FullName, "todos.json");
        try
        {
            ITodoRepository repository = json
                ? new JsonFileTodoRepository(new JsonFileTodoOptions { FilePath = path, SeedSampleData = false })
                : new InMemoryTodoRepository(new InMemoryTodoOptions { SeedSampleData = false });
            var original = await repository.AddAsync(NewItem());
            var before = json ? await File.ReadAllTextAsync(path) : null;
            Action<TodoItem>[] invalid =
            [
                t => t.Title = " ", t => t.Title = new string('x', 201),
                t => t.UserId = Guid.Empty,
                t => t.Description = new string('x', 1001), t => t.Priority = (TodoPriority)99,
                t => t.Version = 0, t => t.IsCompleted = true,
                t => t.CompletedAtUtc = Created, t => t.UpdatedAtUtc = Created.AddSeconds(-1)
            ];
            foreach (var corrupt in invalid)
            {
                var added = NewItem(); corrupt(added);
                await Assert.ThrowsAsync<InvalidDataException>(async () => await repository.AddAsync(added));
                await Assert.ThrowsAsync<InvalidDataException>(async () => await repository.AddRangeAsync([NewItem(), added]));
                var replacement = original.Clone(); corrupt(replacement);
                await Assert.ThrowsAsync<InvalidDataException>(async () => await repository.UpdateAsync(replacement));
                Assert.Equal(1, await repository.CountAsync());
                Assert.Equal(original.Version, (await repository.GetByIdAsync(original.Id))!.Version);
                if (json) Assert.Equal(before, await File.ReadAllTextAsync(path));
            }
            var emptyId = new TodoItem { Id = Guid.Empty, Title = "Invalid ID", UserId = TestUsers.Default,
                CreatedAtUtc = Created, UpdatedAtUtc = Created };
            await Assert.ThrowsAsync<InvalidDataException>(async () => await repository.AddAsync(emptyId));
        }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // Precisely interleave a competing write between the snapshot read and its return.
    private sealed class InterleavingRepository(ITodoRepository inner, DateTimeOffset winnerTime) : ITodoRepository
    {
        public async ValueTask<TodoItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            var snapshot = await inner.GetByIdAsync(id, cancellationToken);
            var winner = snapshot!.Clone();
            winner.Title = "Winner";
            winner.IsCompleted = true;
            winner.CompletedAtUtc = winnerTime;
            winner.UpdatedAtUtc = winnerTime;
            Assert.True(await inner.UpdateAsync(winner, cancellationToken));
            return snapshot;
        }
        public ValueTask<IList<TodoItem>> GetAllAsync(CancellationToken cancellationToken = default) => inner.GetAllAsync(cancellationToken);
        public ValueTask<IList<TodoItem>> GetAsync(bool isCompleted, CancellationToken cancellationToken = default) => inner.GetAsync(isCompleted, cancellationToken);
        public ValueTask<IList<TodoItem>> GetAsync(Guid userId, CancellationToken cancellationToken = default) => inner.GetAsync(userId, cancellationToken);
        public ValueTask<IList<TodoItem>> GetAsync(bool isCompleted, Guid userId, CancellationToken cancellationToken = default) => inner.GetAsync(isCompleted, userId, cancellationToken);
        public ValueTask<TodoItem> AddAsync(TodoItem item, CancellationToken cancellationToken = default) => inner.AddAsync(item, cancellationToken);
        public ValueTask<IReadOnlyList<TodoItem>> AddRangeAsync(IReadOnlyList<TodoItem> items, CancellationToken cancellationToken = default) => inner.AddRangeAsync(items, cancellationToken);
        public ValueTask<bool> UpdateAsync(TodoItem item, CancellationToken cancellationToken = default) => inner.UpdateAsync(item, cancellationToken);
        public ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => inner.DeleteAsync(id, cancellationToken);
        public ValueTask<int> CountAsync(CancellationToken cancellationToken = default) => inner.CountAsync(cancellationToken);
    }
}
