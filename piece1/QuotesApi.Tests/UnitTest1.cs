using QuotesApi.Models;

namespace QuotesApi.Tests;

public class CollectionTests
{
    [Fact]
    public void AddItem_UsesTimeProvidedByFakeClock()
    {
        // Arrange
        var fixedTime = new DateTimeOffset(
            2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

        var clock = new FakeClock(fixedTime);

        var collection = new Collection("My Favorites", 1);

        // Act
        collection.AddItem(10, clock.UtcNow.UtcDateTime);

        // Assert
        var addedItem = Assert.Single(collection.Items);

        Assert.Equal(fixedTime.UtcDateTime, addedItem.AddedAt);
    }
}