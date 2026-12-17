namespace UAI.ZeroVP.DTO.Responses;

/// <summary>
/// Diagnostic information about the running API instance.
/// Identifies individual replicas and reports the current todo count
/// from the configured repository.
/// </summary>
public sealed record InstanceInfoDto
{
    /// <summary>Machine name – inside a container, this matches its hostname (short container ID).</summary>
    public required string MachineName { get; init; }

    /// <summary>ASP.NET Core environment name (Development / Production / ...).</summary>
    public required string Environment { get; init; }

    /// <summary>API version from the configuration key <c>Api:Version</c> (default <c>v1</c>).</summary>
    public required string Version { get; init; }

    /// <summary>Current instance timestamp in UTC.</summary>
    public required DateTimeOffset UtcNow { get; init; }

    /// <summary>Time since the application started. Resets when the application restarts.</summary>
    public required TimeSpan Uptime { get; init; }

    /// <summary>Number of todo items in the configured repository.</summary>
    public required int TodoCount { get; init; }

    /// <summary>Unique identifier of the running API instance.</summary>
    public Guid InstanceId { get; init; }
}
