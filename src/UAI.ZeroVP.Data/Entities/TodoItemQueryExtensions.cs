namespace UAI.ZeroVP.Data.Entities;

/// <summary>
/// Query rules shared by all repository implementations.
/// </summary>
internal static class TodoItemQueryExtensions
{
    /// <summary>
    /// Applies a list filter of <c>ITodoRepository</c> and the list order
    /// defined by <see cref="TodoItemListOrderComparer"/>.
    /// </summary>
    /// <param name="items">Stored todo items.</param>
    /// <param name="predicate">Filter the returned items must match.</param>
    /// <returns>A new list with copies of the matching items in list order.</returns>
    public static IList<TodoItem> ApplyListQuery(
        this IEnumerable<TodoItem> items,
        Func<TodoItem, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(predicate);

        return items
            .Where(predicate)
            .Order(TodoItemListOrderComparer.Instance)
            .Select(item => item.Clone())
            .ToList();
    }
}
