using Microsoft.AspNetCore.Mvc;
using UAI.ZeroVP.API.Hosting;
using UAI.ZeroVP.Data.Abstractions;
using UAI.ZeroVP.DTO.Responses;

namespace UAI.ZeroVP.API.Controllers;

/// <summary>
/// Provides diagnostic information about the running API instance.
/// </summary>
[ApiController]
[Route("api/info")]
[Produces("application/json")]
public sealed class InfoController : ControllerBase
{
    private readonly ITodoRepository _repository;
    private readonly IHostEnvironment _environment;
    private readonly TimeProvider _timeProvider;
    private readonly ApplicationRuntimeInfo _runtimeInfo;
    private static readonly Guid InstanceId = Guid.NewGuid();

    /// <summary>Initializes the controller with dependencies from DI container.</summary>
    public InfoController(ITodoRepository repository, IHostEnvironment environment,
        TimeProvider timeProvider, ApplicationRuntimeInfo runtimeInfo)
    {
        _repository = repository;
        _environment = environment;
        _timeProvider = timeProvider;
        _runtimeInfo = runtimeInfo;
    }

    /// <summary>Returns information about the running API instance.</summary>
    /// <remarks>
    /// Provides diagnostic information including the unique instance
    /// identifier, machine name, environment, API version,
    /// current UTC time, application uptime, and stored todo count.
    /// The instance identifier can be used to distinguish API replicas.
    /// </remarks>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">
    /// Instance description including the count of stored todos.
    /// </response>
    [HttpGet]
    [ProducesResponseType(
        typeof(InstanceInfoDto),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<InstanceInfoDto>> Get(CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();

        return Ok(new InstanceInfoDto
        {
            InstanceId = InstanceId,
            MachineName = Environment.MachineName,
            Environment = _environment.EnvironmentName,
            Version = _runtimeInfo.Version,
            UtcNow = nowUtc,
            Uptime = nowUtc - _runtimeInfo.StartedAtUtc,
            TodoCount = await _repository.CountAsync(cancellationToken)
        });
    }
}
