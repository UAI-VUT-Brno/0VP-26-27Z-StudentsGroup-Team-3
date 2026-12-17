using System.ComponentModel.DataAnnotations;

namespace UAI.ZeroVP.DTO.Validation;

/// <summary>
/// Requires a <see cref="Guid"/> value other than <see cref="Guid.Empty"/>.
/// A missing JSON property deserializes to <see cref="Guid.Empty"/>, so it is rejected as well.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NonEmptyGuidAttribute : RequiredAttribute
{
    /// <inheritdoc />
    public override bool IsValid(object? value) => value is Guid guid && guid != Guid.Empty;
}
