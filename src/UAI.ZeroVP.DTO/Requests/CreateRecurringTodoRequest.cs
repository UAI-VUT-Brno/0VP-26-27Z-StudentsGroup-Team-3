using System.ComponentModel.DataAnnotations;
using UAI.ZeroVP.DTO.Enums;
using UAI.ZeroVP.DTO.Validation;

namespace UAI.ZeroVP.DTO.Requests;

/// <summary>
/// Request for creating a weekly sequence of independent todo items.
/// The total number of items is RepeatCount + 1.
/// </summary>
public sealed record CreateRecurringTodoRequest : IValidatableObject
{
    /// <summary>Required todo title, 1–200 characters.</summary>
    [Required(AllowEmptyStrings = false, ErrorMessage = "Title is required.")]
    [StringLength(200, MinimumLength = 1,
        ErrorMessage = "Title must be between 1 and 200 characters.")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Optional description, maximum 1000 characters.</summary>
    [StringLength(1000, ErrorMessage = "Description cannot exceed 1000 characters.")]
    public string? Description { get; init; }

    /// <summary>
    /// Required non-empty user identifier (GUID).
    /// Applied to every created occurrence. Not an authentication credential.
    /// </summary>
    [NonEmptyGuid(ErrorMessage = "User ID is required.")]
    public Guid UserId { get; init; }

    /// <summary>Todo priority (Low, Normal or High). Defaults to Normal.</summary>
    [EnumDataType(typeof(TodoPriority), ErrorMessage = "Invalid priority value.")]
    public TodoPriority Priority { get; init; } = TodoPriority.Normal;

    /// <summary>
    /// Required UTC due date of the first occurrence.
    /// The timezone offset must be zero.
    /// </summary>
    [Required(ErrorMessage = "First due date is required.")]
    public DateTimeOffset? FirstDueAtUtc { get; init; }

    /// <summary>
    /// Required number of additional weekly occurrences (1–52).
    /// The total number of created items is this value plus one.
    /// </summary>
    [Range(1, 52, ErrorMessage = "Repeat count must be between 1 and 52.")]
    public int RepeatCount { get; init; }

    /// <summary>
    /// Validates the UTC timezone requirement and the supported recurrence date range.
    /// </summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FirstDueAtUtc.HasValue &&
            FirstDueAtUtc.Value.Offset != TimeSpan.Zero)
        {
            yield return new ValidationResult(
                "First due date must be in UTC.",
                new[] { nameof(FirstDueAtUtc) });
        }

        if (FirstDueAtUtc.HasValue &&
            RepeatCount is >= 1 and <= 52 &&
            FirstDueAtUtc.Value > DateTimeOffset.MaxValue.AddDays(-7 * RepeatCount))
        {
            yield return new ValidationResult(
                "The recurrence sequence exceeds the supported date range.",
                new[] { nameof(FirstDueAtUtc) });
        }
    }
}
