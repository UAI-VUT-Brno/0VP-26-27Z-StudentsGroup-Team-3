using UAI.ZeroVP.Data.Entities;
using UAI.ZeroVP.Data.InMemory;
using UAI.ZeroVP.DTO;

namespace UAI.ZeroVP.Tests.Data;

public class InMemoryTodoRepositoryTests
{
    private static InMemoryTodoRepository CreateEmptyRepository()
    {
        return new InMemoryTodoRepository(
            new InMemoryTodoOptions
            {
                SeedSampleData = false
            });
    }

    [Fact]
    public async Task AddAsync_AddsTodoItem()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        var item = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Test task",
            UserId = "test-user",
            Description = "Test description",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        // Act
        var result = await repository.AddAsync(item);

        // Assert
        Assert.Equal(item.Id, result.Id);
        Assert.Equal("Test task", result.Title);
        Assert.Equal(1, await repository.CountAsync());
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsExistingTodoItem()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        var item = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Find me",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await repository.AddAsync(item);

        // Act
        var result = await repository.GetByIdAsync(item.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(item.Id, result.Id);
        Assert.Equal("Find me", result.Title);
    }

    [Fact]
    public async Task GetByIdAsync_ReturnsNullForUnknownId()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        // Act
        var result = await repository.GetByIdAsync(Guid.NewGuid());

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task DeleteAsync_RemovesExistingTodoItem()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        var item = new TodoItem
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
        var deleted = await repository.DeleteAsync(item.Id);

        // Assert
        Assert.True(deleted);
        Assert.Null(await repository.GetByIdAsync(item.Id));
        Assert.Equal(0, await repository.CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_UpdatesExistingTodoItem()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        var item = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Original title",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await repository.AddAsync(item);

        item.Title = "Updated title";
        item.IsCompleted = true;
        item.CompletedAtUtc = DateTimeOffset.UtcNow;
        item.UpdatedAtUtc = item.CompletedAtUtc.Value;

        // Act
        var updated = await repository.UpdateAsync(item);

        // Assert
        Assert.True(updated);

        var result = await repository.GetByIdAsync(item.Id);

        Assert.NotNull(result);
        Assert.Equal("Updated title", result.Title);
        Assert.True(result.IsCompleted);
    }

    [Fact]
    public async Task UpdateAsync_ReturnsFalseForUnknownTodoItem()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        var item = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Does not exist",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        // Act
        var updated = await repository.UpdateAsync(item);

        // Assert
        Assert.False(updated);
    }

    [Fact]
    public async Task GetAllAsync_FiltersByCompletionStatus()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        await repository.AddAsync(new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Completed task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = true,
            CreatedAtUtc = DateTimeOffset.UnixEpoch,
            CompletedAtUtc = DateTimeOffset.UnixEpoch,
            UpdatedAtUtc = DateTimeOffset.UnixEpoch
        });

        await repository.AddAsync(new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Open task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        });

        // Act
        var completedItems = await repository.GetAllAsync(true);
        var openItems = await repository.GetAllAsync(false);

        // Assert
        Assert.Single(completedItems);
        Assert.Equal("Completed task", completedItems[0].Title);

        Assert.Single(openItems);
        Assert.Equal("Open task", openItems[0].Title);
    }

    [Fact]
    public async Task GetAllAsync_SortsByPriorityThenCreatedAt()
    {
        // Arrange
        var repository = CreateEmptyRepository();

        var older = DateTimeOffset.UtcNow.AddMinutes(-10);
        var newer = DateTimeOffset.UtcNow;

        await repository.AddAsync(new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Low priority",
            UserId = "test-user",
            Priority = TodoPriority.Low,
            IsCompleted = false,
            CreatedAtUtc = older,
            UpdatedAtUtc = older
        });

        await repository.AddAsync(new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "High priority newer",
            UserId = "test-user",
            Priority = TodoPriority.High,
            IsCompleted = false,
            CreatedAtUtc = newer,
            UpdatedAtUtc = newer
        });

        await repository.AddAsync(new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "High priority older",
            UserId = "test-user",
            Priority = TodoPriority.High,
            IsCompleted = false,
            CreatedAtUtc = older,
            UpdatedAtUtc = older
        });

        // Act
        var items = await repository.GetAllAsync();

        // Assert
        Assert.Equal(3, items.Count);
        Assert.Equal("High priority older", items[0].Title);
        Assert.Equal("High priority newer", items[1].Title);
        Assert.Equal("Low priority", items[2].Title);
    }

    [Fact]
    public async Task AddRangeAsync_ValidItems_PersistsAllItems()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        var now = DateTimeOffset.UtcNow;

        var items = Enumerable.Range(0, 4)
            .Select(i => new TodoItem
            {
                Id = Guid.NewGuid(),
                Title = "Weekly task",
                UserId = "test-user",
                Priority = TodoPriority.Normal,
                IsCompleted = false,
                CreatedAtUtc = now,
                DueAtUtc = now.AddDays(i * 7),
                UpdatedAtUtc = now
            })
            .ToList();

        // Act
        var created = await repository.AddRangeAsync(items);

        // Assert
        Assert.Equal(4, created.Count);
        Assert.Equal(4, await repository.CountAsync());

        foreach (var item in created)
        {
            var stored = await repository.GetByIdAsync(item.Id);

            Assert.NotNull(stored);
            Assert.Equal(item.DueAtUtc, stored.DueAtUtc);
        }
    }

    [Fact]
    public async Task AddRangeAsync_DuplicateExistingId_PersistsNoNewItems()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        var now = DateTimeOffset.UtcNow;

        var existing = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Existing task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await repository.AddAsync(existing);

        var newItem = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "New task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        var duplicate = new TodoItem
        {
            Id = existing.Id,
            Title = "Duplicate task",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.AddRangeAsync([newItem, duplicate]));

        Assert.Equal(1, await repository.CountAsync());
        Assert.Null(await repository.GetByIdAsync(newItem.Id));

        var stored = await repository.GetByIdAsync(existing.Id);
        Assert.NotNull(stored);
        Assert.Equal("Existing task", stored.Title);
    }

    [Fact]
    public async Task AddRangeAsync_DuplicateIdsWithinBatch_PersistsNothing()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        var now = DateTimeOffset.UtcNow;
        var duplicateId = Guid.NewGuid();

        var items = new List<TodoItem>
        {
            new()
            {
                Id = duplicateId,
                Title = "First task",
                UserId = "test-user",
                Priority = TodoPriority.Normal,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            },
            new()
            {
                Id = duplicateId,
                Title = "Second task",
                UserId = "test-user",
                Priority = TodoPriority.Normal,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            }
        };

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.AddRangeAsync(items));

        Assert.Equal(0, await repository.CountAsync());
        Assert.Null(await repository.GetByIdAsync(duplicateId));
    }

    private static TodoItem CreateUserItem(
        string title,
        string userId,
        bool isCompleted = false,
        TodoPriority priority = TodoPriority.Normal) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        UserId = userId,
        Priority = priority,
        IsCompleted = isCompleted,
        CreatedAtUtc = DateTimeOffset.UnixEpoch,
        CompletedAtUtc = isCompleted ? DateTimeOffset.UnixEpoch : null,
        UpdatedAtUtc = DateTimeOffset.UnixEpoch
    };

    [Fact]
    public async Task AddAsync_StoresUserId()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        var item = CreateUserItem("Karel task", "karel");

        // Act
        await repository.AddAsync(item);
        var loaded = await repository.GetByIdAsync(item.Id);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("karel", loaded.UserId);
    }

    [Fact]
    public async Task GetAllAsync_FilterByUserId_ReturnsOnlyItemsOfThatUser()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        await repository.AddAsync(CreateUserItem("Karel task", "karel"));
        await repository.AddAsync(CreateUserItem("Jana task", "jana"));
        await repository.AddAsync(CreateUserItem("Third user task", "third-user"));

        // Act
        var items = await repository.GetAllAsync(userId: "karel");

        // Assert
        var item = Assert.Single(items);
        Assert.Equal("Karel task", item.Title);
    }

    [Fact]
    public async Task GetAllAsync_UserIdAndIsCompleted_CombinesFilters()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        await repository.AddAsync(CreateUserItem("Karel open", "karel"));
        await repository.AddAsync(CreateUserItem("Karel done", "karel", isCompleted: true));
        await repository.AddAsync(CreateUserItem("Jana open", "jana"));

        // Act
        var openKarel = await repository.GetAllAsync(isCompleted: false, userId: "karel");
        var doneKarel = await repository.GetAllAsync(isCompleted: true, userId: "karel");

        // Assert
        Assert.Equal("Karel open", Assert.Single(openKarel).Title);
        Assert.Equal("Karel done", Assert.Single(doneKarel).Title);
    }

    [Fact]
    public async Task GetAllAsync_WithoutUserIdFilter_ReturnsAllItemsAcrossOwners()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        await repository.AddAsync(CreateUserItem("Karel task", "karel"));
        await repository.AddAsync(CreateUserItem("Third user task", "third-user"));

        // Act
        var items = await repository.GetAllAsync();

        // Assert
        Assert.Equal(2, items.Count);
    }

    [Fact]
    public async Task GetAllAsync_UserIdFilter_IsCaseSensitive()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        await repository.AddAsync(CreateUserItem("Karel task", "karel"));

        // Act
        var items = await repository.GetAllAsync(userId: "Karel");

        // Assert
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetAllAsync_FilterByPriority_ReturnsOnlyItemsWithThatPriority()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        await repository.AddAsync(CreateUserItem("Low task", "karel", priority: TodoPriority.Low));
        await repository.AddAsync(CreateUserItem("Normal task", "karel"));
        await repository.AddAsync(CreateUserItem("High task 1", "karel", priority: TodoPriority.High));
        await repository.AddAsync(CreateUserItem("High task 2", "jana", priority: TodoPriority.High));

        // Act
        var items = await repository.GetAllAsync(priority: TodoPriority.High);

        // Assert
        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(TodoPriority.High, item.Priority));
        Assert.Equal(
            new[] { "High task 1", "High task 2" },
            items.Select(item => item.Title).Order());
    }

    [Fact]
    public async Task GetAllAsync_PriorityUserIdAndIsCompleted_CombinesFilters()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        await repository.AddAsync(CreateUserItem("Karel high open", "karel", priority: TodoPriority.High));
        await repository.AddAsync(CreateUserItem("Karel high done", "karel", isCompleted: true, priority: TodoPriority.High));
        await repository.AddAsync(CreateUserItem("Karel low open", "karel", priority: TodoPriority.Low));
        await repository.AddAsync(CreateUserItem("Jana high open", "jana", priority: TodoPriority.High));

        // Act
        var openKarelHigh = await repository.GetAllAsync(
            isCompleted: false,
            userId: "karel",
            priority: TodoPriority.High);
        var doneKarelHigh = await repository.GetAllAsync(
            isCompleted: true,
            userId: "karel",
            priority: TodoPriority.High);
        var karelHigh = await repository.GetAllAsync(
            userId: "karel",
            priority: TodoPriority.High);

        // Assert
        Assert.Equal("Karel high open", Assert.Single(openKarelHigh).Title);
        Assert.Equal("Karel high done", Assert.Single(doneKarelHigh).Title);
        Assert.Equal(2, karelHigh.Count);
        Assert.All(karelHigh, item =>
        {
            Assert.Equal("karel", item.UserId);
            Assert.Equal(TodoPriority.High, item.Priority);
        });
    }

    [Fact]
    public async Task GetAllAsync_PriorityWithNoMatches_ReturnsEmptyList()
    {
        // Arrange
        var repository = CreateEmptyRepository();
        await repository.AddAsync(CreateUserItem("Normal task", "karel"));

        // Act
        var items = await repository.GetAllAsync(priority: TodoPriority.Low);

        // Assert
        Assert.Empty(items);
    }
}
