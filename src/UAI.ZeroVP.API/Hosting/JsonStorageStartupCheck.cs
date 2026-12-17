using UAI.ZeroVP.Data.Abstractions;

namespace UAI.ZeroVP.API.Hosting;

/// <summary>
/// Loads and validates the JSON file storage once when the application starts.
/// A non-writable data directory or an invalid storage file stops the application
/// instead of failing on the first request. The storage file is never overwritten here.
/// </summary>
public sealed class JsonStorageStartupCheck : IHostedService
{
    private readonly ITodoRepository _repository;
    private readonly ILogger<JsonStorageStartupCheck> _logger;

    /// <summary>Initializes the check with dependencies from the DI container.</summary>
    public JsonStorageStartupCheck(ITodoRepository repository, ILogger<JsonStorageStartupCheck> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var count = await _repository.CountAsync(cancellationToken);
            _logger.LogInformation("JSON storage loaded with {TodoCount} todo items.", count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogCritical(ex,
                "JSON storage could not be loaded at startup. Check that the data directory is writable " +
                "and the storage file contains valid todo items. The application will stop.");
            throw;
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
