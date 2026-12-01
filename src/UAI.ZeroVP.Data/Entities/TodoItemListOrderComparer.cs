namespace UAI.ZeroVP.Data.Entities;

/// <summary>
/// Defines the list order of todo items returned by every repository:
/// higher priority first, then older items first.
/// </summary>
/// <remarks>
/// A single <see cref="IComparer{T}"/> keeps the ordering rule in one place,
/// so the in-memory and JSON repositories cannot drift apart.
/// Items with equal priority and creation time compare as equal; the stable
/// LINQ sort keeps their relative order.
/// </remarks>
public sealed class TodoItemListOrderComparer : IComparer<TodoItem>
{
    /// <summary>Shared instance; the comparer has no state.</summary>
    public static TodoItemListOrderComparer Instance { get; } = new();

    private TodoItemListOrderComparer()
    {
    }

    /// <summary>
    /// Compares two todo items by priority (descending) and creation time (ascending).
    /// </summary>
    /// <param name="x">First todo item.</param>
    /// <param name="y">Second todo item.</param>
    /// <returns>
    /// A negative value if <paramref name="x"/> is listed before <paramref name="y"/>,
    /// zero if their order is equal, and a positive value otherwise.
    /// <c>null</c> is listed before any item, following the <see cref="IComparer{T}"/> convention.
    /// </returns>
    public int Compare(TodoItem? x, TodoItem? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        var byPriority = y.Priority.CompareTo(x.Priority);

        return byPriority != 0
            ? byPriority
            : x.CreatedAtUtc.CompareTo(y.CreatedAtUtc);
    }
}
