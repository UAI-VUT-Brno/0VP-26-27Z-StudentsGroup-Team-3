using System.ComponentModel.DataAnnotations;
using UAI.ZeroVP.DTO.Enums;
using UAI.ZeroVP.DTO.Validation;

namespace UAI.ZeroVP.DTO.Requests;

/// <summary>
/// Request for creating a new independent todo item.
/// </summary>
public sealed record CreateTodoItemRequest
{
    /// <summary>Required todo title, 1–200 characters.</summary>
    // Intentionally declared without the required keyword: with it, a missing
    // field fails JSON deserialization, so the custom [Required] message
    // would never reach the client.
    [Required(AllowEmptyStrings = false, ErrorMessage = "Title is required.")]
    [StringLength(200, MinimumLength = 1, ErrorMessage = "Title must be between 1 and 200 characters.")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Optional description, maximum 1000 characters.</summary>
    [StringLength(1000, ErrorMessage = "Description cannot exceed 1000 characters.")]
    public string? Description { get; init; }

    /// <summary>Required non-empty user identifier (GUID). Not an authentication credential.</summary>
    [NonEmptyGuid(ErrorMessage = "User ID is required.")]
    public Guid UserId { get; init; }

    /// <summary>Todo priority (Low, Normal or High). Defaults to Normal.</summary>
    [EnumDataType(typeof(TodoPriority), ErrorMessage = "Invalid priority value.")]
    public TodoPriority Priority { get; init; } = TodoPriority.Normal;
}
