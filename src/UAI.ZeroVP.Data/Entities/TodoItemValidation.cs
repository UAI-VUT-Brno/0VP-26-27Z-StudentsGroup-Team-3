namespace UAI.ZeroVP.Data.Entities;

/// <summary>Defines the storage invariants shared by both repository implementations.</summary>
internal static class TodoItemValidation
{
    /// <summary>Rejects invalid snapshots before any storage mutation.</summary>
    internal static void Validate(TodoItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Id == Guid.Empty)
            throw new InvalidDataException("Todo ID must not be empty.");
        if (string.IsNullOrWhiteSpace(item.Title) || item.Title.Length > 200)
            throw new InvalidDataException($"Todo {item.Id}: title must contain 1–200 characters.");
        if (string.IsNullOrWhiteSpace(item.UserId) || item.UserId.Length > 100)
            throw new InvalidDataException($"Todo {item.Id}: a valid UserId (1–100 characters) is required. Preserve the store and assign an explicit owner before retrying.");
        if (item.Description?.Length > 1000)
            throw new InvalidDataException($"Todo {item.Id}: description exceeds 1000 characters.");
        if (!Enum.IsDefined(item.Priority))
            throw new InvalidDataException($"Todo {item.Id}: invalid priority.");
        if (item.Version < 1)
            throw new InvalidDataException($"Todo {item.Id}: invalid version.");
        if (item.IsCompleted != item.CompletedAtUtc.HasValue)
            throw new InvalidDataException($"Todo {item.Id}: completion state and timestamp disagree.");
        if (item.CreatedAtUtc == default || item.UpdatedAtUtc < item.CreatedAtUtc ||
            (item.CompletedAtUtc is { } completed &&
             (completed < item.CreatedAtUtc || completed > item.UpdatedAtUtc)))
            throw new InvalidDataException($"Todo {item.Id}: inconsistent creation, update or completion timestamps.");
    }
}
