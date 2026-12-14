using QuotesApi.Models;

namespace Quotes.Tests.Unit.Models;

public sealed class QuoteTests
{
    [Fact]
    public void Create_WithValidInput_ReturnsSuccessWithGivenValues()
    {
        // Arrange
        var author = "Seneca";
        var text = "Luck is what happens when preparation meets opportunity.";
        var ownerId = "user-1";

        // Act
        var result = Quote.Create(author, text, ownerId);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Errors.Should().BeEmpty();
        result.Value!.Author.Should().Be(author);
        // result.Value!.Author.Should().Be(author + "BROKEN");
        result.Value.Text.Should().Be(text);
        result.Value.OwnerId.Should().Be(ownerId);
    }

    [Fact]
    public void Create_WithSurroundingWhitespace_TrimsAuthorAndText()
    {
        // Arrange
        var author = "  Seneca  ";
        var text = "\tWe suffer more in imagination than in reality.\n";

        // Act
        var result = Quote.Create(author, text, "user-1");

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value!.Author.Should().Be("Seneca");
        result.Value.Text.Should().Be("We suffer more in imagination than in reality.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithMissingAuthor_ReturnsAuthorRequiredError(string? author)
    {
        // Arrange
        var text = "A memorable quote.";

        // Act
        var result = Quote.Create(author, text, "user-1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Errors.Should().ContainSingle().Which.Should().Be("Author is required.");
    }

    [Fact]
    public void Create_WithAuthorAtMaxLength_ReturnsSuccess()
    {
        // Arrange
        var author = new string('a', Quote.MaxAuthorLength);

        // Act
        var result = Quote.Create(author, "A memorable quote.", "user-1");

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Create_WithAuthorOverMaxLength_ReturnsAuthorLengthError()
    {
        // Arrange
        var author = new string('a', Quote.MaxAuthorLength + 1);

        // Act
        var result = Quote.Create(author, "A memorable quote.", "user-1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle()
            .Which.Should().Be("Author cannot exceed 100 characters.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithMissingText_ReturnsTextRequiredError(string? text)
    {
        // Arrange
        var author = "Seneca";

        // Act
        var result = Quote.Create(author, text, "user-1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.Should().Be("Text is required.");
    }

    [Fact]
    public void Create_WithTextOverMaxLength_ReturnsTextLengthError()
    {
        // Arrange
        var text = new string('t', Quote.MaxTextLength + 1);

        // Act
        var result = Quote.Create("Seneca", text, "user-1");

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle()
            .Which.Should().Be("Text cannot exceed 1000 characters.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithMissingOwner_ReturnsOwnerRequiredError(string? ownerId)
    {
        // Arrange
        var author = "Seneca";
        var text = "A memorable quote.";

        // Act
        var result = Quote.Create(author, text, ownerId);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.Should().Be("Owner is required.");
    }

    [Fact]
    public void Create_WithEverythingMissing_ReturnsAllErrors()
    {
        // Arrange
        string? author = null;
        string? text = null;
        string? ownerId = null;

        // Act
        var result = Quote.Create(author, text, ownerId);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().BeEquivalentTo(
            "Author is required.",
            "Text is required.",
            "Owner is required.");
    }
}
