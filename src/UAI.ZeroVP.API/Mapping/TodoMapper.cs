using UAI.ZeroVP.Data.Entities;
using UAI.ZeroVP.DTO;

namespace UAI.ZeroVP.API.Mapping;

/// <summary>
/// Conversions between the data layer entity and API data transfer objects.
/// Mapping belongs in the API layer, as it is the only layer aware of both sides.
/// </summary>
public static class TodoMapper
{
    /// <summary>Converts an entity to an output DTO (internal fields are omitted).</summary>
    public static TodoItemDto ToDto(this TodoItem entity) => new()
    {
        Id = entity.Id,
        Title = entity.Title,
        Description = entity.Description,
        UserId = entity.UserId,
        Priority = entity.Priority,
        IsCompleted = entity.IsCompleted,
        CreatedAtUtc = entity.CreatedAtUtc,
        DueAtUtc = entity.DueAtUtc,
        CompletedAtUtc = entity.CompletedAtUtc,
        Version = entity.Version,
    };

    /// <summary>Creates a new entity from a request to create a todo item.</summary>
    /// <param name="request">Data from the request body.</param>
    /// <param name="nowUtc">Current timestamp passed externally to ensure testability.</param>
    public static TodoItem ToEntity(this CreateTodoItemRequest request, DateTimeOffset nowUtc) => new()
    {
        Id = Guid.NewGuid(),
        Title = request.Title.Trim(),
        Description = NormalizeOptionalText(request.Description),
        UserId = NormalizeRequiredUserId(request.UserId),
        Priority = request.Priority,
        IsCompleted = false,
        CreatedAtUtc = nowUtc,
        DueAtUtc = null,
        CompletedAtUtc = null,
        UpdatedAtUtc = nowUtc
    };

    /// <summary>Creates one occurrence of a weekly recurring todo.</summary>
    /// <param name="request">Data from the request body.</param>
    /// <param name="nowUtc">Current timestamp passed externally to ensure testability.</param>
    /// <param name="dueAtUtc">Due date of this occurrence.</param>
    public static TodoItem ToOccurrence(
        this CreateRecurringTodoRequest request,
        DateTimeOffset nowUtc,
        DateTimeOffset dueAtUtc) => new()
    {
        Id = Guid.NewGuid(),
        Title = request.Title.Trim(),
        Description = NormalizeOptionalText(request.Description),
        UserId = NormalizeRequiredUserId(request.UserId),
        Priority = request.Priority,
        IsCompleted = false,
        CreatedAtUtc = nowUtc,
        DueAtUtc = dueAtUtc,
        CompletedAtUtc = null,
        UpdatedAtUtc = nowUtc
    };

    /// <summary>
    /// Maps request data onto an existing entity.
    /// Handles completion state transitions to keep <c>CompletedAtUtc</c> in sync with the flag.
    /// </summary>
    public static void ApplyTo(this UpdateTodoItemRequest request, TodoItem entity, DateTimeOffset nowUtc)
    {
        entity.Title = request.Title.Trim();
        entity.Description = NormalizeOptionalText(request.Description);
        entity.UserId = NormalizeRequiredUserId(request.UserId);
        entity.Priority = request.Priority;
        entity.SetCompletionState(request.IsCompleted, nowUtc);
    }

    /// <summary>Sets the completion flag and calculates the completion timestamp.</summary>
    public static void SetCompletionState(this TodoItem entity, bool isCompleted, DateTimeOffset nowUtc)
    {
        if (isCompleted && !entity.IsCompleted)
        {
            entity.CompletedAtUtc = nowUtc;
        }
        else if (!isCompleted)
        {
            entity.CompletedAtUtc = null;
        }

        entity.IsCompleted = isCompleted;
        entity.UpdatedAtUtc = nowUtc;
    }

    /// <summary>
    /// Normalizes a user identifier: trims surrounding whitespace and converts
    /// an empty or whitespace-only value to <c>null</c> (no user assigned).
    /// </summary>
    public static string? NormalizeUserId(string? userId) =>
        NormalizeOptionalText(userId);

    // Write requests require an owner; list filters deliberately remain optional.
    private static string NormalizeRequiredUserId(string userId) =>
        NormalizeUserId(userId) ?? throw new ArgumentException("User ID is required.", nameof(userId));

    /// <summary>
    /// Trims optional text and converts an empty or whitespace-only value to <c>null</c>.
    /// </summary>
    private static string? NormalizeOptionalText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
