using QuotesApi.Contracts;
using QuotesApi.Validation;

namespace Quotes.Tests.Unit.Validation;

public sealed class CreateQuoteRequestValidatorTests
{
    [Fact]
    public void Validate_WithValidRequest_ReturnsNoErrors()
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest { Author = "Seneca", Text = "A memorable quote." };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithBlankAuthor_ReturnsAuthorEmptyError(string author)
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest { Author = author, Text = "A memorable quote." };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().ContainKey("Author")
            .WhoseValue.Should().Equal("Author cannot be empty or whitespace.");
        errors.Should().NotContainKey("Text");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(101)]
    public void Validate_WithAuthorOutsideLengthRange_ReturnsAuthorLengthError(int length)
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest
        {
            Author = new string('a', length),
            Text = "A memorable quote."
        };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().ContainKey("Author")
            .WhoseValue.Should().Equal("Author must be between 2 and 100 characters.");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(100)]
    public void Validate_WithAuthorAtLengthBoundary_ReturnsNoErrors(int length)
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest
        {
            Author = new string('a', length),
            Text = "A memorable quote."
        };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_WithAuthorShortAfterTrimming_ReturnsAuthorLengthError()
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest { Author = "   A   ", Text = "A memorable quote." };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().ContainKey("Author")
            .WhoseValue.Should().Equal("Author must be between 2 and 100 characters.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithBlankText_ReturnsTextEmptyError(string text)
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest { Author = "Seneca", Text = text };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().ContainKey("Text")
            .WhoseValue.Should().Equal("Text cannot be empty or whitespace.");
        errors.Should().NotContainKey("Author");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(1001)]
    public void Validate_WithTextOutsideLengthRange_ReturnsTextLengthError(int length)
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest { Author = "Seneca", Text = new string('t', length) };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().ContainKey("Text")
            .WhoseValue.Should().Equal("Text must be between 5 and 1000 characters.");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(1000)]
    public void Validate_WithTextAtLengthBoundary_ReturnsNoErrors(int length)
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest { Author = "Seneca", Text = new string('t', length) };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_WithAuthorAndTextInvalid_ReturnsErrorsForBoth()
    {
        // Arrange
        var validator = new CreateQuoteRequestValidator();
        var request = new CreateQuoteRequest { Author = "", Text = "" };

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Keys.Should().BeEquivalentTo("Author", "Text");
    }
}
