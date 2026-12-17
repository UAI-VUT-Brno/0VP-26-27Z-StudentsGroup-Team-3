using UAI.ZeroVP.Data.Entities;
using UAI.ZeroVP.DTO.Enums;

namespace UAI.ZeroVP.Tests.Data;

public class TodoItemListOrderComparerTests
{
    private static readonly DateTimeOffset BaseTime =
        new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static TodoItem CreateItem(TodoPriority priority, DateTimeOffset createdAtUtc) => new()
    {
        Id = Guid.NewGuid(),
        Title = "Ordering test",
        UserId = TestUsers.Default,
        Priority = priority,
        CreatedAtUtc = createdAtUtc,
        UpdatedAtUtc = createdAtUtc
    };

    [Fact]
    public void Compare_HigherPriority_IsListedFirst()
    {
        // Arrange
        var high = CreateItem(TodoPriority.High, BaseTime.AddHours(1));
        var low = CreateItem(TodoPriority.Low, BaseTime);

        // Act
        var result = TodoItemListOrderComparer.Instance.Compare(high, low);

        // Assert
        Assert.True(result < 0);
        Assert.True(TodoItemListOrderComparer.Instance.Compare(low, high) > 0);
    }

    [Fact]
    public void Compare_SamePriority_OlderItemIsListedFirst()
    {
        // Arrange
        var older = CreateItem(TodoPriority.Normal, BaseTime);
        var newer = CreateItem(TodoPriority.Normal, BaseTime.AddMinutes(1));

        // Act
        var result = TodoItemListOrderComparer.Instance.Compare(older, newer);

        // Assert
        Assert.True(result < 0);
        Assert.True(TodoItemListOrderComparer.Instance.Compare(newer, older) > 0);
    }

    [Fact]
    public void Compare_SamePriorityAndCreationTime_ReturnsZero()
    {
        // Arrange
        var first = CreateItem(TodoPriority.High, BaseTime);
        var second = CreateItem(TodoPriority.High, BaseTime);

        // Act
        var result = TodoItemListOrderComparer.Instance.Compare(first, second);

        // Assert
        Assert.Equal(0, result);
    }

    [Fact]
    public void Compare_NullArguments_NullIsListedFirst()
    {
        // Arrange
        var item = CreateItem(TodoPriority.Normal, BaseTime);
        var comparer = TodoItemListOrderComparer.Instance;

        // Act & Assert
        Assert.Equal(0, comparer.Compare(null, null));
        Assert.True(comparer.Compare(null, item) < 0);
        Assert.True(comparer.Compare(item, null) > 0);
    }

    [Fact]
    public void Order_MixedItems_SortsByPriorityThenCreationTime()
    {
        // Arrange
        var normalOld = CreateItem(TodoPriority.Normal, BaseTime);
        var highNew = CreateItem(TodoPriority.High, BaseTime.AddHours(2));
        var lowOld = CreateItem(TodoPriority.Low, BaseTime.AddHours(-1));
        var highOld = CreateItem(TodoPriority.High, BaseTime.AddHours(-2));
        var normalNew = CreateItem(TodoPriority.Normal, BaseTime.AddHours(1));

        // Act
        var ordered = new[] { normalOld, highNew, lowOld, highOld, normalNew }
            .Order(TodoItemListOrderComparer.Instance)
            .ToList();

        // Assert
        Assert.Equal(
            new[] { highOld, highNew, normalOld, normalNew, lowOld },
            ordered);
    }
}
