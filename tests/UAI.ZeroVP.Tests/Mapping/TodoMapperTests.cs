using UAI.ZeroVP.API.Mapping;
using UAI.ZeroVP.DTO;

namespace UAI.ZeroVP.Tests.Mapping;

public class TodoMapperTests
{
    [Fact]
    public void ToEntity_TrimsTextAndInitializesNewTodo()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);

        var request = new CreateTodoItemRequest
        {
            Title = "  Test task  ",
            UserId = "test-user",
            Description = "  Test description  ",
            Priority = TodoPriority.High
        };

        // Act
        var entity = request.ToEntity(now);

        // Assert
        Assert.NotEqual(Guid.Empty, entity.Id);
        Assert.Equal("Test task", entity.Title);
        Assert.Equal("Test description", entity.Description);
        Assert.Equal(TodoPriority.High, entity.Priority);
        Assert.False(entity.IsCompleted);
        Assert.Equal(now, entity.CreatedAtUtc);
        Assert.Null(entity.CompletedAtUtc);
        Assert.Equal(now, entity.UpdatedAtUtc);
    }

    [Fact]
    public void ToEntity_ConvertsWhitespaceDescriptionToNull()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);

        var request = new CreateTodoItemRequest
        {
            Title = "Test task",
            UserId = "test-user",
            Description = "   ",
            Priority = TodoPriority.Normal
        };

        // Act
        var entity = request.ToEntity(now);

        // Assert
        Assert.Null(entity.Description);
    }

    [Fact]
    public void SetCompletionState_CompletingTodoSetsCompletedAtUtc()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 6, 13, 0, 0, TimeSpan.Zero);

        var entity = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Test task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = now.AddHours(-1),
            UpdatedAtUtc = now.AddHours(-1),
            CompletedAtUtc = null
        };

        // Act
        entity.SetCompletionState(true, now);

        // Assert
        Assert.True(entity.IsCompleted);
        Assert.Equal(now, entity.CompletedAtUtc);
        Assert.Equal(now, entity.UpdatedAtUtc);
    }

    [Fact]
    public void SetCompletionState_ReopeningTodoClearsCompletedAtUtc()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 6, 14, 0, 0, TimeSpan.Zero);

        var entity = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Completed task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = true,
            CreatedAtUtc = now.AddHours(-2),
            UpdatedAtUtc = now.AddHours(-1),
            CompletedAtUtc = now.AddHours(-1)
        };

        // Act
        entity.SetCompletionState(false, now);

        // Assert
        Assert.False(entity.IsCompleted);
        Assert.Null(entity.CompletedAtUtc);
        Assert.Equal(now, entity.UpdatedAtUtc);
    }

    [Fact]
    public void ApplyTo_UpdatesTodoEntity()
    {
        // Arrange
        var originalTime = new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);
        var updateTime = new DateTimeOffset(2026, 10, 6, 15, 0, 0, TimeSpan.Zero);

        var entity = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Old title",
            UserId = "test-user",
            Description = "Old description",
            Priority = TodoPriority.Low,
            IsCompleted = false,
            CreatedAtUtc = originalTime,
            UpdatedAtUtc = originalTime,
            CompletedAtUtc = null
        };

        var request = new UpdateTodoItemRequest
        {
            Title = "  New title  ",
            UserId = "test-user",
            Description = "  New description  ",
            Priority = TodoPriority.High,
            IsCompleted = true
        };

        // Act
        request.ApplyTo(entity, updateTime);

        // Assert
        Assert.Equal("New title", entity.Title);
        Assert.Equal("New description", entity.Description);
        Assert.Equal(TodoPriority.High, entity.Priority);
        Assert.True(entity.IsCompleted);
        Assert.Equal(updateTime, entity.CompletedAtUtc);
        Assert.Equal(updateTime, entity.UpdatedAtUtc);
    }
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("karel", "karel")]
    [InlineData("  karel  ", "karel")]
    public void NormalizeUserId_TrimsAndConvertsEmptyToNull(string? input, string? expected)
    {
        Assert.Equal(expected, TodoMapper.NormalizeUserId(input));
    }

    [Fact]
    public void ToEntity_MapsNormalizedUserId()
    {
        var request = new CreateTodoItemRequest
        {
            Title = "Task",
            UserId = "  karel  "
        };

        var entity = request.ToEntity(DateTimeOffset.UtcNow);

        Assert.Equal("karel", entity.UserId);
    }

    [Fact]
    public void ToOccurrence_NormalizesTextAndSetsDueDate()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var dueAtUtc = now.AddDays(7);

        var request = new CreateRecurringTodoRequest
        {
            Title = "  Weekly report  ",
            Description = "   ",
            UserId = "  karel  ",
            Priority = TodoPriority.High,
            FirstDueAtUtc = now,
            RepeatCount = 1
        };

        // Act
        var entity = request.ToOccurrence(now, dueAtUtc);

        // Assert
        Assert.NotEqual(Guid.Empty, entity.Id);
        Assert.Equal("Weekly report", entity.Title);
        Assert.Null(entity.Description);
        Assert.Equal("karel", entity.UserId);
        Assert.Equal(TodoPriority.High, entity.Priority);
        Assert.False(entity.IsCompleted);
        Assert.Null(entity.CompletedAtUtc);
        Assert.Equal(now, entity.CreatedAtUtc);
        Assert.Equal(now, entity.UpdatedAtUtc);
        Assert.Equal(dueAtUtc, entity.DueAtUtc);
        Assert.Equal(1L, entity.Version);
    }

    [Fact]
    public void SetCompletionState_CompletingCompletedTodo_KeepsCompletedAtUtc()
    {
        // Arrange
        var completedAtUtc = new DateTimeOffset(2026, 10, 6, 12, 0, 0, TimeSpan.Zero);
        var now = completedAtUtc.AddHours(1);

        var entity = new UAI.ZeroVP.Data.Entities.TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Done task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = true,
            CreatedAtUtc = completedAtUtc.AddHours(-1),
            UpdatedAtUtc = completedAtUtc,
            CompletedAtUtc = completedAtUtc
        };

        // Act
        entity.SetCompletionState(true, now);

        // Assert
        Assert.True(entity.IsCompleted);
        Assert.Equal(completedAtUtc, entity.CompletedAtUtc);
    }
}
