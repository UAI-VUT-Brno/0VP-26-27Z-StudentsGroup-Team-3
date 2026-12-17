using UAI.ZeroVP.Data.Entities;

namespace UAI.ZeroVP.Data.Abstractions;

/// <summary>
/// Contract for the todo item repository.
/// Methods are intentionally asynchronous: today the interface is backed by in-memory storage,
/// tomorrow it may be backed by a database in another container without requiring API changes.
/// </summary>
public interface ITodoRepository
{
    // Every list method returns a new list of copies in the order defined by
    // TodoItemListOrderComparer, never null.

    /// <summary>Returns all todo items.</summary>
    ValueTask<IList<TodoItem>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Returns the todo items with the given completion status.</summary>
    ValueTask<IList<TodoItem>> GetAsync(bool isCompleted, CancellationToken cancellationToken = default);

    /// <summary>Returns the todo items of the given user.</summary>
    ValueTask<IList<TodoItem>> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Returns the todo items of the given user with the given completion status.</summary>
    ValueTask<IList<TodoItem>> GetAsync(bool isCompleted, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Returns a todo item by its identifier, or <c>null</c> if it does not exist.</summary>
    ValueTask<TodoItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Saves a new todo item and returns its resulting state, including the assigned <c>Id</c>.</summary>
    ValueTask<TodoItem> AddAsync(TodoItem item, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically saves a collection of new todo items.
    /// Returns the persisted items, including their assigned identifiers.
    /// The operation must not persist a partial collection.
    /// </summary>
    ValueTask<IReadOnlyList<TodoItem>> AddRangeAsync(
        IReadOnlyList<TodoItem> items,
        CancellationToken cancellationToken = default);

    /// <summary>Updates an existing todo item. Returns <c>false</c> if the record does not exist.</summary>
    ValueTask<bool> UpdateAsync(TodoItem item, CancellationToken cancellationToken = default);

    /// <summary>Deletes a todo item. Returns <c>false</c> if the record does not exist.</summary>
    ValueTask<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Total count of todo items in the repository, used by the diagnostics endpoint.</summary>
    ValueTask<int> CountAsync(CancellationToken cancellationToken = default);
}
