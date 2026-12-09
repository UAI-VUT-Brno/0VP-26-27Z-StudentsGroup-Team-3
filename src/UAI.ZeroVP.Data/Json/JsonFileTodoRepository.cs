using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UAI.ZeroVP.Data.Abstractions;
using UAI.ZeroVP.Data.Entities;

namespace UAI.ZeroVP.Data.Json;

/// <summary>Persistent file-based repository that stores todo items in JSON.</summary>
/// <remarks>
/// A process-wide asynchronous gate and an exclusive lock file protect the entire
/// load, operation and commit sequence. Each operation owns its own snapshot.
/// All participating processes must use the same lock file on a filesystem that
/// supports exclusive file sharing. The lock file must not be deleted while in use.
/// </remarks>
public sealed class JsonFileTodoRepository : ITodoRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly SemaphoreSlim FileGate = new(1, 1);
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LockRetryInterval = TimeSpan.FromMilliseconds(50);

    private readonly string _filePath;
    private readonly bool _seedSampleData;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<JsonFileTodoRepository> _logger;
    private bool _initialized;

    /// <summary>Creates a repository; storage is initialized on the first operation.</summary>
    /// <param name="options">Configuration options for persistent JSON storage.</param>
    /// <param name="timeProvider">Time provider abstraction for testability.</param>
    /// <param name="logger">Logger instance for storage diagnostic events.</param>
    public JsonFileTodoRepository(
        JsonFileTodoOptions? options = null,
        TimeProvider? timeProvider = null,
        ILogger<JsonFileTodoRepository>? logger = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<JsonFileTodoRepository>.Instance;

        var opt = options ?? new JsonFileTodoOptions();
        if (string.IsNullOrWhiteSpace(opt.FilePath))
        {
            throw new ArgumentException(
                "The JSON storage file path (TodoStorage:FilePath) must not be empty.",
                nameof(options));
        }

        _filePath = Path.GetFullPath(opt.FilePath);
        _seedSampleData = opt.SeedSampleData;
    }

    /// <summary>Acquires the exclusive lock used by cooperating processes.</summary>
    private async Task<FileStream> AcquireCrossProcessLockAsync(CancellationToken cancellationToken)
    {
        var lockPath = _filePath + ".lock";
        Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
        var stopwatch = Stopwatch.StartNew();

        while (true)
        {
            try
            {
                // Opening a file handle has no asynchronous FileStream equivalent.
                return new FileStream(lockPath, FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when (IsLockContention(ex))
            {
                var remaining = LockTimeout - stopwatch.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    throw new TimeoutException(
                        $"Could not acquire storage lock for '{_filePath}'.", ex);
                }

                // Approved exception: await only a genuine cross-process lock collision.
                await Task.Delay(remaining < LockRetryInterval ? remaining : LockRetryInterval,
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static bool IsLockContention(IOException exception)
    {
        // Windows sharing/lock violation HRESULTs; Unix flock EWOULDBLOCK errno.
        if (OperatingSystem.IsWindows())
        {
            const int sharingViolation = unchecked((int)0x80070020);
            const int lockViolation = unchecked((int)0x80070021);
            return exception.HResult is sharingViolation or lockViolation;
        }

        return (OperatingSystem.IsLinux() && exception.HResult == 11)
            || (OperatingSystem.IsMacOS() && exception.HResult == 35);
    }

    /// <summary>Reads and validates one snapshot while holding both storage locks.</summary>
    private async Task<Dictionary<Guid, TodoItem>> LoadSnapshotAsync(CancellationToken cancellationToken)
    {
        JsonDocument? document;
        try
        {
            document = await ReadDocumentAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException ex) when (!_initialized)
        {
            // Recover only syntactically malformed JSON on first access, never invalid
            // domain data. Preserve the original until the replacement is committed.
            var backupPath = _filePath + ".corrupt-" + Guid.NewGuid().ToString("N") + ".bak";
            await BackUpCorruptFileAsync(backupPath, cancellationToken).ConfigureAwait(false);
            var recovered = CreateInitialSnapshot();
            await PersistToFileAsync(recovered, cancellationToken).ConfigureAwait(false);
            _initialized = true;
            _logger.LogError(ex,
                "Corrupted JSON storage copied from '{FilePath}' to '{BackupPath}' before replacement.",
                _filePath, backupPath);
            return recovered;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(
                $"Corrupted JSON storage at '{_filePath}'. " +
                "Original preserved; restore or repair the file before retrying.", ex);
        }

        if (document is null)
        {
            // Seed only on first access. A later missing file retains the previous
            // behavior of an empty snapshot without reseeding.
            var items = _initialized ? new Dictionary<Guid, TodoItem>() : CreateInitialSnapshot();
            if (!_initialized && _seedSampleData)
            {
                await PersistToFileAsync(items, cancellationToken).ConfigureAwait(false);
            }
            _initialized = true;
            return items;
        }

        using (document)
        {
            // Mapping the already loaded JSON element is CPU work and performs
            // no synchronous file I/O.
            var items = ValidateSnapshot(document.RootElement);
            _initialized = true;
            return items;
        }
    }

    private async Task<JsonDocument?> ReadDocumentAsync(CancellationToken cancellationToken)
    {
        string json;
        try
        {
            // Preserve the text reader's BOM handling for existing stores.
            json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            // Do not confuse an inaccessible store with an absent file.
            return null;
        }

        // Parsing is CPU work over the already loaded text. Keeping it separate
        // from entity deserialization distinguishes syntax errors from invalid data.
        return JsonDocument.Parse(json);
    }

    private Dictionary<Guid, TodoItem> ValidateSnapshot(JsonElement root)
    {
        List<TodoItem> items;
        try
        {
            items = root.Deserialize<List<TodoItem>>(JsonOptions)
                ?? throw new JsonException("JSON storage contains null.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(
                $"Invalid JSON storage at '{_filePath}'. Original preserved; inspect schema and explicit UserId ownership before retrying.", ex);
        }

        var loaded = new Dictionary<Guid, TodoItem>();
        foreach (var item in items)
        {
            if (item is null)
                throw new InvalidDataException("JSON storage contains a null todo item. Original preserved.");
            TodoItemValidation.Validate(item);
            if (!loaded.TryAdd(item.Id, item))
                throw new InvalidDataException($"JSON storage contains duplicate ID {item.Id}. Original preserved.");
        }
        return loaded;
    }

    private Dictionary<Guid, TodoItem> CreateInitialSnapshot() => _seedSampleData
        ? TodoSampleData.Create(_timeProvider.GetUtcNow()).ToDictionary(item => item.Id)
        : new Dictionary<Guid, TodoItem>();

    private async Task BackUpCorruptFileAsync(string backupPath, CancellationToken cancellationToken)
    {
        var tempPath = backupPath + ".tmp";
        try
        {
            await using (var source = new FileStream(_filePath, FileMode.Open, FileAccess.Read,
                FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var destination = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
                await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, backupPath);
        }
        finally
        {
            DeleteTemporaryFile(tempPath);
        }
    }

    /// <summary>Executes one operation under both locks, using a private snapshot.</summary>
    private async Task<TResult> ExecuteAsync<TResult>(
        Func<Dictionary<Guid, TodoItem>, (TResult Result, bool Changed)> operation,
        CancellationToken cancellationToken)
    {
        await FileGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var processLock = await AcquireCrossProcessLockAsync(cancellationToken)
                .ConfigureAwait(false);
            var items = await LoadSnapshotAsync(cancellationToken).ConfigureAwait(false);

            var (result, changed) = operation(items);
            if (changed)
            {
                await PersistToFileAsync(items, cancellationToken).ConfigureAwait(false);
            }

            // No cancellation check after commit: a successful mutation stays successful.
            // Failed operations simply discard their private snapshot.
            return result;
        }
        finally
        {
            FileGate.Release();
        }
    }

    /// <summary>Writes a temporary snapshot and atomically replaces the storage file.</summary>
    private async Task PersistToFileAsync(
        Dictionary<Guid, TodoItem> items, CancellationToken cancellationToken)
    {
        var tempFilePath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(tempFilePath, FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(stream, items.Values.ToList(), JsonOptions,
                    cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            // Same-directory rename is the commit point. There is no async File.Move API.
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(tempFilePath, _filePath, overwrite: true);
        }
        finally
        {
            DeleteTemporaryFile(tempFilePath);
        }
    }

    private void DeleteTemporaryFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not delete temporary JSON file '{FilePath}'.", path);
        }
    }

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAllAsync(CancellationToken cancellationToken = default) =>
        QueryAsync(_ => true, cancellationToken);

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAsync(bool isCompleted, CancellationToken cancellationToken = default) =>
        QueryAsync(item => item.IsCompleted == isCompleted, cancellationToken);

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAsync(Guid userId, CancellationToken cancellationToken = default) =>
        QueryAsync(item => item.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public Task<IList<TodoItem>> GetAsync(
        bool isCompleted,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        QueryAsync(item => item.IsCompleted == isCompleted && item.UserId == userId, cancellationToken);

    /// <summary>Shared implementation of all list methods.</summary>
    private Task<IList<TodoItem>> QueryAsync(
        Func<TodoItem, bool> predicate, CancellationToken cancellationToken) =>
        ExecuteAsync(items => (items.Values.ApplyListQuery(predicate), false), cancellationToken);

    /// <inheritdoc />
    public Task<TodoItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExecuteAsync<TodoItem?>(items =>
            (items.TryGetValue(id, out var item) ? item.Clone() : null, false), cancellationToken);

    /// <inheritdoc />
    public async Task<TodoItem> AddAsync(TodoItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        var stored = item.Clone();
        TodoItemValidation.Validate(stored);

        return await ExecuteAsync(items =>
        {
            if (!items.TryAdd(stored.Id, stored))
            {
                throw new InvalidOperationException($"A todo item with ID {stored.Id} already exists.");
            }
            return (stored.Clone(), true);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TodoItem>> AddRangeAsync(
        IReadOnlyList<TodoItem> items, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        var stored = items.Select(item =>
        {
            ArgumentNullException.ThrowIfNull(item);
            var snapshot = item.Clone();
            TodoItemValidation.Validate(snapshot);
            return snapshot;
        }).ToList();

        return await ExecuteAsync<IReadOnlyList<TodoItem>>(snapshot =>
        {
            var ids = new HashSet<Guid>();
            foreach (var item in stored)
            {
                if (!ids.Add(item.Id) || snapshot.ContainsKey(item.Id))
                {
                    throw new InvalidOperationException($"A todo item with ID {item.Id} already exists.");
                }
            }

            foreach (var item in stored)
            {
                snapshot[item.Id] = item;
            }

            return (stored.Select(item => item.Clone()).ToList(), stored.Count > 0);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> UpdateAsync(TodoItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        var replacement = item.Clone();
        TodoItemValidation.Validate(replacement);

        var updated = await ExecuteAsync(items =>
        {
            if (!items.TryGetValue(replacement.Id, out var existing))
                return (false, false);
            if (existing.Version != replacement.Version)
            {
                throw new TodoConcurrencyException(replacement.Id, replacement.Version, existing.Version);
            }

            replacement.Version = checked(existing.Version + 1);
            items[replacement.Id] = replacement;
            return (true, true);
        }, cancellationToken).ConfigureAwait(false);

        if (updated)
        {
            item.Version = replacement.Version;
        }
        return updated;
    }

    /// <inheritdoc />
    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        ExecuteAsync(items =>
        {
            var removed = items.Remove(id);
            return (removed, removed);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(items => (items.Count, false), cancellationToken);
}
