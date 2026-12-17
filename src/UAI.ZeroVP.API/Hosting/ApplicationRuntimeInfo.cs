namespace UAI.ZeroVP.API.Hosting;

/// <summary>
/// Facts about the running application captured once at startup.
/// Registered as a singleton and resolved before the host starts,
/// so <see cref="StartedAtUtc"/> is the application start time.
/// </summary>
/// <param name="StartedAtUtc">Start time taken from <see cref="TimeProvider"/>.</param>
/// <param name="Version">API version from configuration key <c>Api:Version</c>.</param>
public sealed record ApplicationRuntimeInfo(DateTimeOffset StartedAtUtc, string Version);
