namespace UAI.ZeroVP.Data.Entities;

/// <summary>
/// Query rules shared by all repository implementations.
/// </summary>
internal static class TodoItemQueryExtensions
{
    /// <summary>
    /// Applies the list filters of <c>ITodoRepository.GetAllAsync</c> and the list order
    /// defined by <see cref="TodoItemListOrderComparer"/>.
    /// </summary>
    /// <param name="items">Stored todo items.</param>
    /// <param name="isCompleted">Completion status filter; <c>null</c> = no filter.</param>
    /// <param name="userId">Exact, case-sensitive user identifier filter; <c>null</c> = no filter.</param>
    /// <returns>Matching items in list order. The items are not copied.</returns>
    public static IEnumerable<TodoItem> ApplyListQuery(
        this IEnumerable<TodoItem> items,
        bool? isCompleted,
        string? userId)
    {
        ArgumentNullException.ThrowIfNull(items);

        // FIX ME
        return items
            .Where(item => isCompleted is null || item.IsCompleted == isCompleted)
            .Where(item => userId is null || item.UserId.ToString() == userId)
            .Order(TodoItemListOrderComparer.Instance);
    }

    public static IEnumerable<TodoItem> ApplyListQuery(
        this IEnumerable<TodoItem> items,
        bool isCompleted,
        Guid userId)
    {
        return items
            .Where(item => item.IsCompleted == isCompleted)
            .Where(item => item.UserId == userId);
    }
}
