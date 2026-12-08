
using FluentAssertions;
using QuotesApi.Models;

namespace Tests.Domain;

public class QuoteTests
{
    [Fact]
    public void Create_WithValidData_ReturnsQuote()
    {
        var result = Quote.Create(
            "Albert Einstein",
            "Learning never exhausts the mind.");

        result.IsSuccess.Should().BeTrue();
        result.Quote.Should().NotBeNull();
        result.Quote!.Author.Should().Be("Albert Einstein");
        result.Quote.Text.Should().Be("Learning never exhausts the mind.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyAuthor_ReturnsError(string? author)
    {
        var result = Quote.Create(author, "A meaningful quote.");

        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle(
            error => error.Field == nameof(Quote.Author));
    }

    [Fact]
    public void Create_WithAuthorLongerThan200Characters_ReturnsError()
    {
        var author = new string('A', 201);

        var result = Quote.Create(author, "A meaningful quote.");

        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().Contain(
            error => error.Field == nameof(Quote.Author));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyText_ReturnsError(string? quoteText)
    {
        var result = Quote.Create("Albert Einstein", quoteText);

        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle(
            error => error.Field == nameof(Quote.Text));
    }

    [Fact]
    public void Create_WithTextLongerThan1000Characters_ReturnsError()
    {
        var quoteText = new string('A', 1001);

        var result = Quote.Create("Albert Einstein", quoteText);

        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().Contain(
            error => error.Field == nameof(Quote.Text));
    }

    [Fact]
    public void Create_TrimsAuthorAndText()
    {
        var result = Quote.Create(
            "  Albert Einstein  ",
            "  Learning is important.  ");

        result.Quote!.Author.Should().Be("Albert Einstein");
        result.Quote.Text.Should().Be("Learning is important.");
    }

    [Fact]
    public void QuoteProperties_DoNotHavePublicSetters()
    {
        var authorSetter = typeof(Quote)
            .GetProperty(nameof(Quote.Author))!.SetMethod;

        var textSetter = typeof(Quote)
            .GetProperty(nameof(Quote.Text))!.SetMethod;

        authorSetter!.IsPublic.Should().BeFalse();
        textSetter!.IsPublic.Should().BeFalse();
    }

    [Fact]
    public void MarkAsDeleted_SetsIsDeletedToTrue()
    {
        var result = Quote.Create(
            "Albert Einstein",
            "Learning never exhausts the mind.");

        result.Quote!.MarkAsDeleted();

        result.Quote.IsDeleted.Should().BeTrue();
    }
}
