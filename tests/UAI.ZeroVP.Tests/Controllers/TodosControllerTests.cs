using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using UAI.ZeroVP.API.Controllers;
using UAI.ZeroVP.Data.InMemory;
using UAI.ZeroVP.DTO;

namespace UAI.ZeroVP.Tests.Controllers;

public class TodosControllerTests
{
    private static TodosController CreateController()
    {
        var repository = new InMemoryTodoRepository(
            new InMemoryTodoOptions
            {
                SeedSampleData = false
            });

        return new TodosController(
            repository,
            TimeProvider.System,
            NullLogger<TodosController>.Instance);
    }

    [Fact]
    public async Task GetAll_EmptyRepository_ReturnsOkWithEmptyList()
    {
        // Arrange
        var controller = CreateController();

        // Act
            var result = await controller.GetAll(
            isCompleted: null,
            userId: null,
            priority: null,
            cancellationToken: CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var items = Assert.IsAssignableFrom<IReadOnlyList<TodoItemDto>>(okResult.Value);

        Assert.Empty(items);
    }

    [Fact]
    public async Task GetAll_PriorityFilter_ReturnsOnlyMatchingPriority()
    {
        // Arrange
        var controller = CreateController();

        await controller.Create(
            new CreateTodoItemRequest
            {
                Title = "High task",
                UserId = "test-user",
                Priority = TodoPriority.High
            },
            CancellationToken.None);

        await controller.Create(
            new CreateTodoItemRequest
            {
                Title = "Low task",
                UserId = "test-user",
                Priority = TodoPriority.Low
            },
            CancellationToken.None);

        // Act
        var result = await controller.GetAll(
            isCompleted: null,
            userId: null,
            priority: TodoPriority.High,
            cancellationToken: CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var items = Assert.IsAssignableFrom<IReadOnlyList<TodoItemDto>>(okResult.Value);

        var item = Assert.Single(items);
        Assert.Equal("High task", item.Title);
        Assert.Equal(TodoPriority.High, item.Priority);
    }

    [Fact]
    public async Task Create_ValidRequest_ReturnsCreatedTodo()
    {
        // Arrange
        var controller = CreateController();

        var request = new CreateTodoItemRequest
        {
            Title = "  New task  ",
            UserId = "test-user",
            Description = "  Test description  ",
            Priority = TodoPriority.High
        };

        // Act
        var result = await controller.Create(
            request,
            CancellationToken.None);

        // Assert
        var createdResult = Assert.IsType<CreatedAtRouteResult>(result.Result);
        var todo = Assert.IsType<TodoItemDto>(createdResult.Value);

        Assert.Equal(nameof(TodosController.GetById), createdResult.RouteName);
        Assert.NotEqual(Guid.Empty, todo.Id);
        Assert.Equal("New task", todo.Title);
        Assert.Equal("Test description", todo.Description);
        Assert.Equal(TodoPriority.High, todo.Priority);
        Assert.False(todo.IsCompleted);
        Assert.Null(todo.CompletedAtUtc);
        Assert.Null(todo.DueAtUtc);
    }

    [Fact]
    public async Task GetById_UnknownId_ReturnsNotFound()
    {
        // Arrange
        var controller = CreateController();
        var id = Guid.NewGuid();

        // Act
        var result = await controller.GetById(
            id,
            CancellationToken.None);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result.Result);

        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
    }

    [Fact]
    public async Task Delete_ExistingTodo_ReturnsNoContent()
    {
        // Arrange
        var repository = new InMemoryTodoRepository(
            new InMemoryTodoOptions
            {
                SeedSampleData = false
            });

        var controller = new TodosController(
            repository,
            TimeProvider.System,
            NullLogger<TodosController>.Instance);

        var item = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Delete me",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await repository.AddAsync(item);

        // Act
        var result = await controller.Delete(
            item.Id,
            CancellationToken.None);

        // Assert
        Assert.IsType<NoContentResult>(result);
        Assert.Null(await repository.GetByIdAsync(item.Id));
    }

    [Fact]
    public async Task Delete_UnknownTodo_ReturnsNotFound()
    {
        // Arrange
        var controller = CreateController();
        var id = Guid.NewGuid();

        // Act
        var result = await controller.Delete(
            id,
            CancellationToken.None);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result);

        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
    }

    [Fact]
    public async Task Complete_ExistingTodo_ReturnsCompletedTodo()
    {
        // Arrange
        var repository = new InMemoryTodoRepository(
            new InMemoryTodoOptions
            {
                SeedSampleData = false
            });

        var controller = new TodosController(
            repository,
            TimeProvider.System,
            NullLogger<TodosController>.Instance);

        var item = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Complete me",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await repository.AddAsync(item);

        // Act
        var result = await controller.Complete(
            item.Id,
            CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var todo = Assert.IsType<TodoItemDto>(okResult.Value);

        Assert.True(todo.IsCompleted);
        Assert.NotNull(todo.CompletedAtUtc);
    }

    [Fact]
    public async Task Complete_UnknownTodo_ReturnsNotFound()
    {
        // Arrange
        var controller = CreateController();
        var id = Guid.NewGuid();

        // Act
        var result = await controller.Complete(
            id,
            CancellationToken.None);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result.Result);

        Assert.Equal(StatusCodes.Status404NotFound, objectResult.StatusCode);
    }

    [Fact]
    public async Task Complete_AlreadyCompletedTodo_ReturnsTodoWithoutChangingVersion()
    {
        // Arrange
        var repository = new InMemoryTodoRepository(
            new InMemoryTodoOptions
            {
                SeedSampleData = false
            });

        var controller = new TodosController(
            repository,
            TimeProvider.System,
            NullLogger<TodosController>.Instance);

        var completedAtUtc = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);

        var item = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Already done",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = true,
            CreatedAtUtc = completedAtUtc.AddDays(-1),
            CompletedAtUtc = completedAtUtc,
            UpdatedAtUtc = completedAtUtc
        };

        await repository.AddAsync(item);

        // Act
        var result = await controller.Complete(
            item.Id,
            CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var todo = Assert.IsType<TodoItemDto>(okResult.Value);

        Assert.True(todo.IsCompleted);
        Assert.Equal(completedAtUtc, todo.CompletedAtUtc);
        Assert.Equal(1L, todo.Version);

        var stored = await repository.GetByIdAsync(item.Id);
        Assert.NotNull(stored);
        Assert.Equal(1L, stored.Version);
        Assert.Equal(completedAtUtc, stored.UpdatedAtUtc);
    }

    [Fact]
    public async Task Complete_OpenTodo_IncrementsVersion()
    {
        // Arrange
        var repository = new InMemoryTodoRepository(
            new InMemoryTodoOptions
            {
                SeedSampleData = false
            });

        var controller = new TodosController(
            repository,
            TimeProvider.System,
            NullLogger<TodosController>.Instance);

        var item = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Open todo",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await repository.AddAsync(item);

        // Act
        var result = await controller.Complete(
            item.Id,
            CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var todo = Assert.IsType<TodoItemDto>(okResult.Value);

        Assert.Equal(2L, todo.Version);
    }
}
