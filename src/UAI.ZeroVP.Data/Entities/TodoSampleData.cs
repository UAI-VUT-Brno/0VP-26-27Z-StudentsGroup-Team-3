using UAI.ZeroVP.DTO.Enums;

namespace UAI.ZeroVP.Data.Entities;

/// <summary>
/// Sample todo items used by all repositories when a new store is seeded,
/// so the API does not return an empty collection on first startup.
/// </summary>
internal static class TodoSampleData
{
    /// <summary>Fixed owner of all sample todo items.</summary>
    public static readonly Guid SampleUserId = new("5a3c1e0b-7d2f-4b8a-9c61-2e4f8d7a1b30");

    /// <summary>Creates the sample todo items relative to the supplied time.</summary>
    /// <param name="nowUtc">Current time; creation times of the samples are derived from it.</param>
    /// <returns>New todo items with unique identifiers.</returns>
    public static IReadOnlyList<TodoItem> Create(DateTimeOffset nowUtc) =>
    [
        CreateItem("Prepare sample API", "Three projects: DTO, Data, API.", TodoPriority.High, isCompleted: true, nowUtc.AddDays(-2)),
        CreateItem("Write Dockerfile", "Multi-stage build using SDK and runtime images.", TodoPriority.High, isCompleted: false, nowUtc.AddDays(-1)),
        CreateItem("Test docker compose", "Run the API in two replicas.", TodoPriority.Normal, isCompleted: false, nowUtc.AddHours(-3)),
        CreateItem("Clean up unused images", "docker image prune", TodoPriority.Low, isCompleted: false, nowUtc.AddMinutes(-30))
    ];

    private static TodoItem CreateItem(
        string title,
        string description,
        TodoPriority priority,
        bool isCompleted,
        DateTimeOffset createdAtUtc) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        UserId = SampleUserId,
        Description = description,
        Priority = priority,
        IsCompleted = isCompleted,
        CreatedAtUtc = createdAtUtc,
        CompletedAtUtc = isCompleted ? createdAtUtc.AddHours(1) : null,
        UpdatedAtUtc = isCompleted ? createdAtUtc.AddHours(1) : createdAtUtc
    };
}
