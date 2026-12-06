using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using UAI.ZeroVP.Data.Entities;
using UAI.ZeroVP.Data.Json;
using UAI.ZeroVP.DTO;

namespace UAI.ZeroVP.Tests.Data;

public sealed class JsonFileTodoRepositoryTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _tempFilePath;

    public JsonFileTodoRepositoryTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "ZeroVPTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _tempFilePath = Path.Combine(_tempDirectory, "todos.json");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task Tasks_PersistAcrossRepositoryInstances()
    {
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repo1 = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);

        var item = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Persistent Task",
            UserId = "test-user",
            Priority = TodoPriority.High,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await repo1.AddAsync(item);

        // Act - create a second repository instance targeting the same file
        var repo2 = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);
        var loaded = await repo2.GetByIdAsync(item.Id);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Persistent Task", loaded.Title);
        Assert.Equal(1, await repo2.CountAsync());
    }

    [Fact]
    public async Task NonExistingFile_InitializesCleanStateWithoutCrashing()
    {
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repo = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);

        Assert.Equal(0, await repo.CountAsync());
        var all = await repo.GetAllAsync();
        Assert.Empty(all);
    }

    [Fact]
    public async Task AddRangeAsync_PersistsAllItemsAcrossInstances()
    {
        var options = new JsonFileTodoOptions
        {
            FilePath = _tempFilePath,
            SeedSampleData = false
        };

        var repository = new JsonFileTodoRepository(options);
        var now = DateTimeOffset.UtcNow;

        var items = Enumerable.Range(1, 3)
            .Select(index => new TodoItem
            {
                Id = Guid.NewGuid(),
                Title = $"Batch task {index}",
                UserId = "test-user",
                Priority = TodoPriority.Normal,
                IsCompleted = false,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            })
            .ToList();

        var created = await repository.AddRangeAsync(items);

        Assert.Equal(3, created.Count);

        var anotherRepository = new JsonFileTodoRepository(options);
        var stored = await anotherRepository.GetAllAsync();

        Assert.Equal(3, stored.Count);

        foreach (var item in items)
        {
            Assert.Contains(stored, storedItem =>
                storedItem.Id == item.Id &&
                storedItem.Title == item.Title);
        }
    }

    [Fact]
    public async Task AddRangeAsync_WithExistingId_DoesNotPersistPartialBatch()
    {
        var options = new JsonFileTodoOptions
        {
            FilePath = _tempFilePath,
            SeedSampleData = false
        };

        var repository = new JsonFileTodoRepository(options);
        var now = DateTimeOffset.UtcNow;

        var existing = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Existing task",
            UserId = "test-user",
            Priority = TodoPriority.High,
            IsCompleted = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await repository.AddAsync(existing);

        var newItem = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Should not be persisted",
            UserId = "test-user",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await repository.AddRangeAsync(
                new[] { newItem, existing.Clone() }));

        var anotherRepository = new JsonFileTodoRepository(options);
        var stored = await anotherRepository.GetAllAsync();

        Assert.Single(stored);
        Assert.Equal(existing.Id, stored[0].Id);
        Assert.Null(await anotherRepository.GetByIdAsync(newItem.Id));
    }

    [Fact]
    public async Task CorruptedJsonFile_LogsErrorAndStartsCleanWithoutThrowing()
    {
        const string corruptedContent = "{ corrupted invalid json content [[[";

        await File.WriteAllTextAsync(_tempFilePath, corruptedContent);

        var options = new JsonFileTodoOptions
        {
            FilePath = _tempFilePath,
            SeedSampleData = false
        };

        var logger = new RecordingLogger();

        var repository = new JsonFileTodoRepository(
            options,
            TimeProvider.System,
            logger);

        // The repository must recover with an empty valid state.
        Assert.Equal(0, await repository.CountAsync());
        Assert.Empty(await repository.GetAllAsync());

        // The corrupted file must be preserved as a backup.
        var backups = Directory.GetFiles(
            _tempDirectory,
            "todos.json.corrupt-*.bak");

        var backupPath = Assert.Single(backups);

        Assert.Equal(
            corruptedContent,
            await File.ReadAllTextAsync(backupPath));

        // The replacement storage must contain valid JSON.
        using var document = JsonDocument.Parse(
            await File.ReadAllTextAsync(_tempFilePath));

        Assert.Equal(
            JsonValueKind.Array,
            document.RootElement.ValueKind);

        Assert.Equal(0, document.RootElement.GetArrayLength());

        // A real error log must be emitted.
        Assert.Contains(
            logger.Entries,
            entry =>
                entry.Level == LogLevel.Error &&
                entry.Exception is JsonException &&
                entry.Message.Contains(
                    "Corrupted JSON storage copied",
                    StringComparison.Ordinal));
    }

    private sealed class RecordingLogger : ILogger<JsonFileTodoRepository>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)>
            Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((
                logLevel,
                formatter(state, exception),
                exception));
        }
    }

    [Fact]
    public async Task UserId_PersistsAcrossRepositoryInstances()
    {
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repo1 = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);

        var item = new TodoItem
        {
            Id = Guid.NewGuid(),
            Title = "Karel task",
            UserId = "karel",
            Priority = TodoPriority.Normal,
            IsCompleted = false,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        await repo1.AddAsync(item);

        // Act - a second instance reads the same file
        var repo2 = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);
        var filtered = await repo2.GetAllAsync(userId: "karel");

        // Assert
        var loaded = Assert.Single(filtered);
        Assert.Equal(item.Id, loaded.Id);
        Assert.Equal("karel", loaded.UserId);
    }

    [Fact]
    public async Task LegacyFileWithoutUserId_IsRejectedWithoutModification()
    {
        // Arrange - storage file created before the UserId field existed
        var legacyId = Guid.NewGuid();
        var legacyJson = $$"""
        [
          {
            "Id": "{{legacyId}}",
            "Title": "Legacy task",
            "Priority": "Normal",
            "IsCompleted": false,
            "CreatedAtUtc": "2026-10-01T10:00:00+00:00",
            "UpdatedAtUtc": "2026-10-01T10:00:00+00:00",
            "Version": 1
          }
        ]
        """;
        await File.WriteAllTextAsync(_tempFilePath, legacyJson);

        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repository = new JsonFileTodoRepository(options);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => repository.CountAsync());
        Assert.Contains("UserId", error.Message, StringComparison.Ordinal);
        Assert.Equal(legacyJson, await File.ReadAllTextAsync(_tempFilePath));
        Assert.Empty(Directory.GetFiles(_tempDirectory, "*.bak"));
    }

    [Fact]
    public async Task GetAllAsync_ReturnsItemsByPriorityThenCreationTime()
    {
        // Arrange
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repository = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);
        var baseTime = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

        await repository.AddAsync(CreateOrderedItem("Normal old", TodoPriority.Normal, baseTime));
        await repository.AddAsync(CreateOrderedItem("Low", TodoPriority.Low, baseTime.AddHours(-2)));
        await repository.AddAsync(CreateOrderedItem("High new", TodoPriority.High, baseTime.AddHours(1)));
        await repository.AddAsync(CreateOrderedItem("High old", TodoPriority.High, baseTime.AddHours(-1)));

        // Act - a second instance reads the persisted file
        var reloaded = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);
        var items = await reloaded.GetAllAsync();

        // Assert
        Assert.Equal(
            new[] { "High old", "High new", "Normal old", "Low" },
            items.Select(item => item.Title));
    }

    private static TodoItem CreateOrderedItem(string title, TodoPriority priority, DateTimeOffset createdAtUtc) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        UserId = "test-user",
        Priority = priority,
        CreatedAtUtc = createdAtUtc,
        UpdatedAtUtc = createdAtUtc
    };

    [Fact]
    public async Task GetAllAsync_FilterByPriority_ReturnsOnlyItemsWithThatPriority()
    {
        // Arrange
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repository = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);

        await repository.AddAsync(CreateFilterItem("Low task", "karel", TodoPriority.Low));
        await repository.AddAsync(CreateFilterItem("Normal task", "karel", TodoPriority.Normal));
        await repository.AddAsync(CreateFilterItem("High task 1", "karel", TodoPriority.High));
        await repository.AddAsync(CreateFilterItem("High task 2", "jana", TodoPriority.High));

        // Act - a second instance reads the persisted file
        var reloaded = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);
        var items = await reloaded.GetAllAsync(priority: TodoPriority.High);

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
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repository = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);

        await repository.AddAsync(CreateFilterItem("Karel high open", "karel", TodoPriority.High));
        await repository.AddAsync(CreateFilterItem("Karel high done", "karel", TodoPriority.High, isCompleted: true));
        await repository.AddAsync(CreateFilterItem("Karel low open", "karel", TodoPriority.Low));
        await repository.AddAsync(CreateFilterItem("Jana high open", "jana", TodoPriority.High));

        // Act - a second instance reads the persisted file
        var reloaded = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);
        var openKarelHigh = await reloaded.GetAllAsync(
            isCompleted: false,
            userId: "karel",
            priority: TodoPriority.High);
        var doneKarelHigh = await reloaded.GetAllAsync(
            isCompleted: true,
            userId: "karel",
            priority: TodoPriority.High);
        var karelHigh = await reloaded.GetAllAsync(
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
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repository = new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance);
        await repository.AddAsync(CreateFilterItem("Normal task", "karel", TodoPriority.Normal));

        // Act
        var items = await repository.GetAllAsync(priority: TodoPriority.Low);

        // Assert
        Assert.Empty(items);
    }

    private static TodoItem CreateFilterItem(
        string title,
        string userId,
        TodoPriority priority,
        bool isCompleted = false) => new()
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

    [Theory]
    [InlineData("\"Title\": null, \"Version\": 1")]
    [InlineData("\"Title\": \"   \", \"Version\": 1")]
    [InlineData("\"Title\": \"Valid title\", \"Version\": 0")]
    public async Task StoredItemViolatingInvariants_IsRejectedWithoutModification(string fields)
    {
        // Arrange - an entity that the API could never have created
        var invalidJson = $$"""
        [
          {
            "Id": "{{Guid.NewGuid()}}",
            {{fields}},
            "UserId": "test-user",
            "Priority": "Normal",
            "IsCompleted": false,
            "CreatedAtUtc": "2026-10-01T10:00:00+00:00",
            "UpdatedAtUtc": "2026-10-01T10:00:00+00:00"
          }
        ]
        """;
        await File.WriteAllTextAsync(_tempFilePath, invalidJson);

        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };

        var repository = new JsonFileTodoRepository(options);
        await Assert.ThrowsAsync<InvalidDataException>(() => repository.CountAsync());
        Assert.Equal(invalidJson, await File.ReadAllTextAsync(_tempFilePath));
        Assert.Empty(Directory.GetFiles(_tempDirectory, "*.bak"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_EmptyFilePath_ThrowsArgumentException(string filePath)
    {
        // Arrange
        var options = new JsonFileTodoOptions { FilePath = filePath, SeedSampleData = false };

        // Act & Assert
        var exception = Assert.Throws<ArgumentException>(
            () => new JsonFileTodoRepository(options, TimeProvider.System, NullLogger<JsonFileTodoRepository>.Instance));

        Assert.Contains("TodoStorage:FilePath", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SeedSampleData_CreatesSameItemsAsInMemoryRepository()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = true };

        // Act
        var jsonItems = await new JsonFileTodoRepository(options, timeProvider, NullLogger<JsonFileTodoRepository>.Instance)
            .GetAllAsync();
        var memoryItems = await new UAI.ZeroVP.Data.InMemory.InMemoryTodoRepository(
                new UAI.ZeroVP.Data.InMemory.InMemoryTodoOptions { SeedSampleData = true },
                timeProvider)
            .GetAllAsync();

        // Assert
        Assert.Equal(4, jsonItems.Count);
        Assert.Equal(
            memoryItems.Select(item => (item.Title, item.Priority, item.IsCompleted, item.CreatedAtUtc)),
            jsonItems.Select(item => (item.Title, item.Priority, item.IsCompleted, item.CreatedAtUtc)));
    }

    [Fact]
    public async Task Constructor_DoesNotAccessStorageBeforeFirstOperation()
    {
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = true };
        var repository = new JsonFileTodoRepository(options);

        Assert.False(File.Exists(_tempFilePath));
        Assert.False(File.Exists(_tempFilePath + ".lock"));
        Assert.Equal(4, await repository.CountAsync());
        Assert.True(File.Exists(_tempFilePath));
    }

    [Fact]
    public async Task CancelledLockAcquisition_PreservesStoreAndReleasesProcessGate()
    {
        var options = new JsonFileTodoOptions { FilePath = _tempFilePath, SeedSampleData = false };
        var repository = new JsonFileTodoRepository(options);
        var existing = await repository.AddAsync(CreateOrderedItem("Existing", TodoPriority.Normal, DateTimeOffset.UtcNow));
        var original = await File.ReadAllTextAsync(_tempFilePath);

        using (var heldLock = new FileStream(_tempFilePath + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None))
        {
            using var cancellation = new CancellationTokenSource();
            var pending = repository.AddAsync(
                CreateOrderedItem("Cancelled", TodoPriority.Normal, DateTimeOffset.UtcNow), cancellation.Token);
            Assert.False(pending.IsCompleted);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        }

        Assert.Equal(original, await File.ReadAllTextAsync(_tempFilePath));
        var restored = await repository.GetByIdAsync(existing.Id);
        Assert.NotNull(restored);
        Assert.Equal(1, await repository.CountAsync());
    }

    [Fact]
    public async Task PreCancelledOperation_DoesNotInitializeOrModifyStorage()
    {
        var repository = new JsonFileTodoRepository(new JsonFileTodoOptions
        {
            FilePath = _tempFilePath,
            SeedSampleData = true
        });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repository.CountAsync(cancellation.Token));
        Assert.False(File.Exists(_tempFilePath));
        Assert.False(File.Exists(_tempFilePath + ".lock"));
        Assert.Equal(4, await repository.CountAsync());
    }

    [Fact]
    public async Task InvalidLockPath_PropagatesFailureWithoutModifyingStore()
    {
        var repository = new JsonFileTodoRepository(
            new JsonFileTodoOptions
            {
                FilePath = _tempFilePath,
                SeedSampleData = false
            });

        await repository.AddAsync(
            CreateOrderedItem(
                "Existing",
                TodoPriority.Normal,
                DateTimeOffset.UtcNow));

        var original = await File.ReadAllTextAsync(_tempFilePath);
        var lockPath = _tempFilePath + ".lock";

        File.Delete(lockPath);
        Directory.CreateDirectory(lockPath);

        var error = await Record.ExceptionAsync(
            () => repository.CountAsync());

        Assert.True(
            error is IOException or UnauthorizedAccessException,
            error?.ToString());

        Assert.Equal(
            original,
            await File.ReadAllTextAsync(_tempFilePath));

        Directory.Delete(lockPath);

        Assert.Equal(1, await repository.CountAsync());
    }

    [Fact]
    public async Task CancelledRecovery_PreservesOriginalFile()
    {
        const string corruptedJson = "{ invalid json";
        await File.WriteAllTextAsync(_tempFilePath, corruptedJson);

        using var cancellation = new CancellationTokenSource();

        var repository = new JsonFileTodoRepository(
            new JsonFileTodoOptions
            {
                FilePath = _tempFilePath,
                SeedSampleData = true
            },
            new CancellingTimeProvider(cancellation));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => repository.CountAsync(cancellation.Token));

        Assert.Equal(
            corruptedJson,
            await File.ReadAllTextAsync(_tempFilePath));

        var backup = Assert.Single(
            Directory.GetFiles(_tempDirectory, "*.bak"));

        Assert.Equal(
            corruptedJson,
            await File.ReadAllTextAsync(backup));

        Assert.Empty(
            Directory.GetFiles(_tempDirectory, "*.tmp"));
    }

    private sealed class CancellingTimeProvider(
        CancellationTokenSource cancellation) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            cancellation.Cancel();
            return DateTimeOffset.UtcNow;
        }
    }

    [Fact]
    public async Task FailedAtomicReplacement_PreservesOriginalStore()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var repository = new JsonFileTodoRepository(
            new JsonFileTodoOptions
            {
                FilePath = _tempFilePath,
                SeedSampleData = false
            });

        var existing = await repository.AddAsync(
            CreateOrderedItem(
                "Original",
                TodoPriority.Normal,
                DateTimeOffset.UtcNow));

        var original = await File.ReadAllTextAsync(_tempFilePath);
        var replacement = existing.Clone();
        replacement.Title = "Uncommitted update";

        using (var heldFile = new FileStream(
            _tempFilePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read))
        {
            var error = await Record.ExceptionAsync(
                () => repository.UpdateAsync(replacement));

            Assert.True(
                error is IOException or UnauthorizedAccessException,
                error?.ToString());
        }

        Assert.Equal(
            original,
            await File.ReadAllTextAsync(_tempFilePath));

        Assert.Equal(existing.Version, replacement.Version);

        Assert.Empty(
            Directory.GetFiles(_tempDirectory, "*.tmp"));

        var stored = await repository.GetByIdAsync(existing.Id);

        Assert.NotNull(stored);
        Assert.Equal("Original", stored.Title);
        Assert.Equal(existing.Version, stored.Version);

        Assert.True(await repository.UpdateAsync(replacement));
        Assert.Equal(existing.Version + 1, replacement.Version);
    }

    [Fact]
    public async Task CorruptedJsonAfterInitialization_IsRejectedWithoutModification()
    {
        var repository = new JsonFileTodoRepository(new JsonFileTodoOptions
        {
            FilePath = _tempFilePath,
            SeedSampleData = false
        });

        var existing = await repository.AddAsync(
            CreateOrderedItem("Existing task", TodoPriority.Normal, DateTimeOffset.UtcNow));
        var validJson = await File.ReadAllTextAsync(_tempFilePath);

        const string corruptedJson = "{ invalid json";
        await File.WriteAllTextAsync(_tempFilePath, corruptedJson);

        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => repository.CountAsync());

        Assert.IsAssignableFrom<JsonException>(error.InnerException);
        Assert.Contains("Original preserved", error.Message, StringComparison.Ordinal);
        Assert.Equal(corruptedJson, await File.ReadAllTextAsync(_tempFilePath));
        Assert.Empty(Directory.GetFiles(_tempDirectory, "*.bak"));
        Assert.Empty(Directory.GetFiles(_tempDirectory, "*.tmp"));

        await File.WriteAllTextAsync(_tempFilePath, validJson);
        Assert.NotNull(await repository.GetByIdAsync(existing.Id));
        Assert.Equal(1, await repository.CountAsync());
    }

    [Fact]
    public async Task LockAcquisitionTimeout_PreservesStoreAndReleasesGate()
    {
        var repository = new JsonFileTodoRepository(new JsonFileTodoOptions
        {
            FilePath = _tempFilePath,
            SeedSampleData = false
        });

        await repository.AddAsync(
            CreateOrderedItem("Existing task", TodoPriority.Normal, DateTimeOffset.UtcNow));
        var original = await File.ReadAllTextAsync(_tempFilePath);

        using (var heldLock = new FileStream(_tempFilePath + ".lock",
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var error = await Assert.ThrowsAsync<TimeoutException>(
                () => repository.CountAsync());
            Assert.IsAssignableFrom<IOException>(error.InnerException);
        }

        Assert.Equal(original, await File.ReadAllTextAsync(_tempFilePath));
        Assert.Equal(1, await repository.CountAsync());
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
