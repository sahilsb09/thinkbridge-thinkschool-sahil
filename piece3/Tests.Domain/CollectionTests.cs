
using FluentAssertions;
using QuotesApi.Models;

namespace Tests.Domain;

public class CollectionTests
{
    [Fact]
    public void Constructor_WhenNameIsEmpty_ThrowsException()
    {
        Action act = () => new Collection("", 1);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Constructor_WhenNameExceeds80Characters_ThrowsException()
    {
        var longName = new string('A', 81);

        Action act = () => new Collection(longName, 1);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddItem_WhenAdding51stItem_ThrowsException()
    {
        var collection = new Collection("My Collection", 1);

        for (int i = 1; i <= 50; i++)
            collection.AddItem(i);

        Action act = () => collection.AddItem(51);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void AddItem_WhenQuoteIdAlreadyExists_ThrowsException()
    {
        var collection = new Collection("My Collection", 1);
        collection.AddItem(1);

        Action act = () => collection.AddItem(1);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void RemoveItem_WhenQuoteDoesNotExist_ThrowsException()
    {
        var collection = new Collection("My Collection", 1);

        Action act = () => collection.RemoveItem(99);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void AddThenRemove_WhenItemIsRemoved_LeavesZeroItems()
    {
        var collection = new Collection("My Collection", 1);

        collection.AddItem(1);
        collection.RemoveItem(1);

        collection.Items.Should().BeEmpty();
    }
}
