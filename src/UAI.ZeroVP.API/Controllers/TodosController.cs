
using Microsoft.AspNetCore.Mvc;
using UAI.ZeroVP.API.Mapping;
using UAI.ZeroVP.Data.Abstractions;
using UAI.ZeroVP.Data.Entities;
using UAI.ZeroVP.DTO;

namespace UAI.ZeroVP.API.Controllers;

/// <summary>
/// REST API endpoints for managing todo items.
/// The controller depends strictly on ITodoRepository,
/// without knowledge of the underlying storage implementation.
/// </summary>
[ApiController]
[Route("api/todos")]
public sealed class TodosController : ControllerBase
{
    private readonly ITodoRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TodosController> _logger;

    /// <summary>
    /// Initializes the controller with dependencies from the DI container.
    /// </summary>
    public TodosController(
        ITodoRepository repository,
        TimeProvider timeProvider,
        ILogger<TodosController> logger)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Returns a list of todos, optionally filtered by completion status and user.
    /// </summary>
    /// <remarks>
    /// Both filters are optional and can be combined.
    /// A malformed or empty (all zeros) user identifier is rejected.
    /// </remarks>
    /// <param name="isCompleted">
    /// Optional completion status filter; omit for all items.
    /// </param>
    /// <param name="userId">
    /// Optional user identifier (GUID, "My Tasks"); omit for todos of all users.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">
    /// List of todos sorted by priority and creation date.
    /// </response>
    /// <response code="400">Invalid query parameter value.</response>
    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyList<TodoItemDto>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<TodoItemDto>>> GetAll(
        [FromQuery] bool? isCompleted,
        [FromQuery] Guid? userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            ModelState.AddModelError(nameof(userId), "User ID must not be empty.");
            return ValidationProblem(ModelState);
        }

        var items = await ((isCompleted, userId) switch
        {
            ({ } completed, { } owner) => _repository.GetAsync(completed, owner, cancellationToken),
            ({ } completed, null) => _repository.GetAsync(completed, cancellationToken),
            (null, { } owner) => _repository.GetAsync(owner, cancellationToken),
            _ => _repository.GetAllAsync(cancellationToken)
        });

        return Ok(items.Select(item => item.ToDto()).ToList());
    }

    /// <summary>Returns a single todo item by ID.</summary>
    /// <remarks>
    /// Retrieves the current state and version of an existing todo item.
    /// Use the returned version when submitting a full update.
    /// </remarks>
    /// <param name="id">Unique identifier of the todo item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">The requested todo item.</response>
    /// <response code="404">Todo item was not found or the ID is malformed.</response>
    [HttpGet("{id:guid}", Name = nameof(GetById))]
    [ProducesResponseType(
        typeof(TodoItemDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TodoItemDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var item = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        return item is null
            ? NotFoundTodo(id)
            : Ok(item.ToDto());
    }

    /// <summary>Creates a new todo item.</summary>
    /// <remarks>
    /// Creates an independent todo item with a unique ID and an initial
    /// version of 1. The item starts incomplete.
    /// The Location header identifies the newly created resource.
    /// </remarks>
    /// <param name="request">Todo creation parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="201">Todo created successfully.</response>
    /// <response code="400">Request validation failed.</response>
    /// <response code="415">Unsupported request media type.</response>
    [HttpPost]
    [ProducesResponseType(
        typeof(TodoItemDto),
        StatusCodes.Status201Created)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<TodoItemDto>> Create(
        [FromBody] CreateTodoItemRequest request,
        CancellationToken cancellationToken)
    {
        var entity = request.ToEntity(_timeProvider.GetUtcNow());

        var created = await _repository.AddAsync(
            entity,
            cancellationToken);

        // Log only the identifier: titles are user content and do not belong in log files.
        _logger.LogInformation(
            "Created todo item {TodoId}.",
            created.Id);

        return CreatedAtRoute(
            nameof(GetById),
            new { id = created.Id },
            created.ToDto());
    }

    /// <summary>
    /// Creates a weekly sequence of independent todo items.
    /// </summary>
    /// <remarks>
    /// Creates the first occurrence and RepeatCount additional
    /// occurrences, each exactly seven days apart.
    /// The total number of created items is RepeatCount + 1.
    /// Every occurrence has a unique ID, an initial version of 1,
    /// and its own UTC due date.
    /// All occurrences are created atomically and can be managed independently.
    /// </remarks>
    /// <param name="request">Weekly recurrence creation parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="201">
    /// All weekly occurrences created successfully.
    /// </response>
    /// <response code="400">Request validation failed.</response>
    /// <response code="415">Unsupported request media type.</response>
    [HttpPost("repeat")]
    [ProducesResponseType(
        typeof(IReadOnlyList<TodoItemDto>),
        StatusCodes.Status201Created)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<IReadOnlyList<TodoItemDto>>> Repeat(
        [FromBody] CreateRecurringTodoRequest request,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var firstDueAtUtc = request.FirstDueAtUtc!.Value;

        var occurrences = new List<TodoItem>(
            request.RepeatCount + 1);

        for (var i = 0; i <= request.RepeatCount; i++)
        {
            occurrences.Add(request.ToOccurrence(
                nowUtc,
                firstDueAtUtc.AddDays(i * 7)));
        }

        var created = await _repository.AddRangeAsync(
            occurrences,
            cancellationToken);

        var result = created
            .Select(item => item.ToDto())
            .ToList();

        _logger.LogInformation(
            "Created {Count} weekly todo occurrences starting at {FirstDueAtUtc}.",
            result.Count,
            firstDueAtUtc);

        return StatusCode(
            StatusCodes.Status201Created,
            result);
    }

    /// <summary>
    /// Updates an existing todo item using optimistic concurrency control.
    /// </summary>
    /// <remarks>
    /// Performs a full update of the todo item.
    /// The client must supply the current version obtained from the API.
    /// A successful update increments the version by one.
    /// A stale version results in a conflict without modifying stored data.
    /// Omitted optional properties are overwritten with their default values.
    /// </remarks>
    /// <param name="id">Unique identifier of the todo item.</param>
    /// <param name="request">Updated todo values and expected version.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">Updated todo item.</response>
    /// <response code="400">Request validation failed.</response>
    /// <response code="404">Todo item was not found or the ID is malformed.</response>
    /// <response code="409">
    /// The supplied todo version is outdated.
    /// </response>
    /// <response code="415">Unsupported request media type.</response>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(
        typeof(TodoItemDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ValidationProblemDetails),
        StatusCodes.Status400BadRequest)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status404NotFound)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status409Conflict)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<TodoItemDto>> Update(
        Guid id,
        [FromBody] UpdateTodoItemRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        if (entity is null)
        {
            return NotFoundTodo(id);
        }

        // The client must refer to the snapshot used to compute this update.
        // The repository independently checks that snapshot version at commit.
        if (request.Version != entity.Version)
        {
            return VersionConflict(new TodoConcurrencyException(
                id, request.Version, entity.Version));
        }

        request.ApplyTo(
            entity,
            _timeProvider.GetUtcNow());

        try
        {
            var updated = await _repository.UpdateAsync(
                entity,
                cancellationToken);

            return updated
                ? Ok(entity.ToDto())
                : NotFoundTodo(id);
        }
        catch (TodoConcurrencyException ex)
        {
            return VersionConflict(ex);
        }
    }

    /// <summary>
    /// Marks a todo item as completed using optimistic concurrency control.
    /// </summary>
    /// <remarks>
    /// Sets the completion state and maintains the completion timestamp.
    /// No request body or client-supplied version is required.
    /// The operation uses the current stored version and returns a conflict
    /// if another operation modifies the item before the update completes.
    /// </remarks>
    /// <param name="id">Unique identifier of the todo item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="200">
    /// Todo item with updated completion state.
    /// </response>
    /// <response code="404">Todo item was not found or the ID is malformed.</response>
    /// <response code="409">
    /// The todo was modified by another operation.
    /// </response>
    [HttpPost("{id:guid}/complete")]
    [ProducesResponseType(
        typeof(TodoItemDto),
        StatusCodes.Status200OK)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status404NotFound)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TodoItemDto>> Complete(
        Guid id,
        CancellationToken cancellationToken)
    {
        var entity = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        if (entity is null)
        {
            return NotFoundTodo(id);
        }

        // Completing an already completed todo changes nothing. Skipping the update
        // keeps its version, so other clients holding that version do not get a
        // spurious 409 Conflict on their next update.
        if (entity.IsCompleted)
        {
            return Ok(entity.ToDto());
        }

        entity.SetCompletionState(
            isCompleted: true,
            _timeProvider.GetUtcNow());

        try
        {
            var updated = await _repository.UpdateAsync(
                entity,
                cancellationToken);

            return updated
                ? Ok(entity.ToDto())
                : NotFoundTodo(id);
        }
        catch (TodoConcurrencyException ex)
        {
            return VersionConflict(ex);
        }
    }

    /// <summary>Deletes a todo item.</summary>
    /// <remarks>
    /// Permanently removes the specified todo item from storage.
    /// No request body or version parameter is required.
    /// A successful deletion returns no response body.
    /// </remarks>
    /// <param name="id">Unique identifier of the todo item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <response code="204">Todo item deleted successfully.</response>
    /// <response code="404">Todo item was not found or the ID is malformed.</response>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(
        typeof(ProblemDetails),
        StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await _repository.DeleteAsync(
            id,
            cancellationToken))
        {
            return NotFoundTodo(id);
        }

        _logger.LogInformation(
            "Deleted todo item {TodoId}.",
            id);

        return NoContent();
    }

    /// <summary>
    /// Returns a standardized HTTP 404 ProblemDetails response.
    /// </summary>
    private ObjectResult NotFoundTodo(Guid id) =>
        Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Todo Not Found",
            detail: $"Todo item with ID {id} does not exist.");

    /// <summary>
    /// Returns HTTP 409 when a stale update is detected.
    /// </summary>
    private ObjectResult VersionConflict(
        TodoConcurrencyException ex) =>
        Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Todo Version Conflict",
            detail: ex.Message);
}
