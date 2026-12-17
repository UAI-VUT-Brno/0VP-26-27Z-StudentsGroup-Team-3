using System.ComponentModel.DataAnnotations;

namespace UAI.ZeroVP.DTO.Validation;

/// <summary>
/// Allows a missing (<c>null</c>) <see cref="Guid"/> but rejects <see cref="Guid.Empty"/>.
/// Unlike <see cref="NonEmptyGuidAttribute"/> it does not make the value required,
/// so it suits optional filters such as a query parameter.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class OptionalNonEmptyGuidAttribute : ValidationAttribute
{
    /// <inheritdoc />
    public override bool IsValid(object? value) => value is not Guid guid || guid != Guid.Empty;
}
