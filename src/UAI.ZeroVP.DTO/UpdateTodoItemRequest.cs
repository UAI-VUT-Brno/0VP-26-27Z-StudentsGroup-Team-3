using System.ComponentModel.DataAnnotations;

namespace UAI.ZeroVP.DTO;

/// <summary>
/// Input for a full update of a todo item (HTTP PUT /api/todos/{id}).
/// This is a full update – omitted properties will be overwritten with default values.
/// </summary>
public sealed record UpdateTodoItemRequest
{
    /// <summary>Required todo title, 1–200 characters.</summary>
    // Intentionally declared without the required keyword: with it, a missing
    // field fails JSON deserialization, so the custom [Required] message
    // would never reach the client.
    [Required(AllowEmptyStrings = false, ErrorMessage = "Title is required.")]
    [StringLength(200, MinimumLength = 1, ErrorMessage = "Title must be between 1 and 200 characters.")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Optional description, maximum of 1000 characters.</summary>
    [StringLength(1000, ErrorMessage = "Description cannot exceed 1000 characters.")]
    public string? Description { get; init; }

    /// <summary>Required user identifier, 1–100 characters.</summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "User ID is required.")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "User ID must be between 1 and 100 characters.")]
    public string UserId { get; init; } = string.Empty;

    /// <summary>Todo priority (Low, Normal or High). Defaults to Normal.</summary>
    [EnumDataType(typeof(TodoPriority), ErrorMessage = "Invalid priority value.")]
    public TodoPriority Priority { get; init; } = TodoPriority.Normal;

    /// <summary>Indicates whether the todo item is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>
    /// Required current version of the todo item, at least 1.
    /// Must match the stored version to prevent concurrent overwrites.
    /// </summary>
    [Range(1, long.MaxValue)]
    public long Version { get; init; }
}
