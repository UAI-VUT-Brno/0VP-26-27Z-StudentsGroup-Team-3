using System.Collections.Concurrent;
using UAI.ZeroVP.Data.Abstractions;
using UAI.ZeroVP.Data.Entities;

namespace UAI.ZeroVP.Data.InMemory;

/// <summary>
/// In-memory storage for todo items within the process memory space.
/// <para>
/// NOTE – key takeaway for Docker learning: data persists only inside the running process.
/// Stopping the container (or simply restarting the app) causes permanent data loss,
/// and each container replica maintains its own isolated, independent dataset.
/// </para>
/// <para>
/// The web server handles requests on parallel threads. A <see cref="ConcurrentDictionary{TKey,TValue}"/>
/// makes every single-item operation atomic without an explicit lock. Stored items are never
/// mutated: an update replaces the stored instance with <c>TryUpdate</c>, which performs the
/// version check and the write atomically.
/// </para>
/// </summary>
public sealed class InMemoryTodoRepository : ITodoRepository
{
    private readonly ConcurrentDictionary<Guid, TodoItem> _items = new();
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes the repository and optionally seeds it with sample data.
    /// </summary>
    /// <param name="options">Repository configuration options.</param>
    /// <param name="timeProvider">Time provider instance, allowing time mocking in unit tests.</param>
    public InMemoryTodoRepository(InMemoryTodoOptions? options = null, TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;

        if (options?.SeedSampleData ?? true)
        {
            Seed();
        }
    }

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAllAsync(CancellationToken cancellationToken = default) =>
        QueryAsync(_ => true, cancellationToken);

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAsync(bool isCompleted, CancellationToken cancellationToken = default) =>
        QueryAsync(item => item.IsCompleted == isCompleted, cancellationToken);

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAsync(Guid userId, CancellationToken cancellationToken = default) =>
        QueryAsync(item => item.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAsync(
        bool isCompleted,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        QueryAsync(item => item.IsCompleted == isCompleted && item.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public Task<TodoItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<TodoItem?>(cancellationToken);
        }

        return Task.FromResult(_items.TryGetValue(id, out var item) ? item.Clone() : null);
    }

    /// <inheritdoc />
    public Task<TodoItem> AddAsync(TodoItem item, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<TodoItem>(cancellationToken);
        }

        var stored = CreateValidSnapshot(item);

        if (!_items.TryAdd(stored.Id, stored))
        {
            throw DuplicateId(stored.Id);
        }

        return Task.FromResult(stored.Clone());
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TodoItem>> AddRangeAsync(
        IReadOnlyList<TodoItem> items,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<IReadOnlyList<TodoItem>>(cancellationToken);
        }

        ArgumentNullException.ThrowIfNull(items);
        var stored = items.Select(CreateValidSnapshot).ToList();

        // Each TryAdd is atomic; a failed batch removes the items it has already added,
        // so no partial collection is persisted.
        for (var i = 0; i < stored.Count; i++)
        {
            if (!_items.TryAdd(stored[i].Id, stored[i]))
            {
                foreach (var added in stored.Take(i))
                {
                    _items.TryRemove(added.Id, out _);
                }

                throw DuplicateId(stored[i].Id);
            }
        }

        IReadOnlyList<TodoItem> result = stored.Select(item => item.Clone()).ToList();
        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public Task<bool> UpdateAsync(TodoItem item, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<bool>(cancellationToken);
        }

        var replacement = CreateValidSnapshot(item);
        var expectedVersion = replacement.Version;

        if (!_items.TryGetValue(replacement.Id, out var current))
        {
            return Task.FromResult(false);
        }

        if (current.Version != expectedVersion)
        {
            throw new TodoConcurrencyException(replacement.Id, expectedVersion, current.Version);
        }

        replacement.Version = checked(current.Version + 1);

        // Atomic check-and-write: succeeds only if the stored instance is still the one
        // whose version was checked above.
        if (!_items.TryUpdate(replacement.Id, replacement, current))
        {
            return _items.TryGetValue(replacement.Id, out var latest)
                ? throw new TodoConcurrencyException(replacement.Id, expectedVersion, latest.Version)
                : Task.FromResult(false);
        }

        item.Version = replacement.Version;
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<bool>(cancellationToken);
        }

        return Task.FromResult(_items.TryRemove(id, out _));
    }

    /// <inheritdoc />
    public Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<int>(cancellationToken);
        }

        return Task.FromResult(_items.Count);
    }

    /// <summary>Shared implementation of all list methods.</summary>
    private Task<IList<TodoItem>> QueryAsync(Func<TodoItem, bool> predicate, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<IList<TodoItem>>(cancellationToken);
        }

        // ConcurrentDictionary.Values returns a point-in-time snapshot.
        return Task.FromResult(_items.Values.ApplyListQuery(predicate));
    }

    /// <summary>Copies and validates an item, so callers cannot mutate stored state.</summary>
    private static TodoItem CreateValidSnapshot(TodoItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var snapshot = item.Clone();
        TodoItemValidation.Validate(snapshot);
        return snapshot;
    }

    private static InvalidOperationException DuplicateId(Guid id) =>
        new($"A todo item with ID {id} already exists.");

    /// <summary>Seeds sample todo items so the API does not return an empty collection on startup.</summary>
    private void Seed()
    {
        foreach (var item in TodoSampleData.Create(_timeProvider.GetUtcNow()))
        {
            _items[item.Id] = item;
        }
    }
}
