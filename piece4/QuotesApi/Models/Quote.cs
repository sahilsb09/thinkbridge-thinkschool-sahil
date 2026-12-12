using System.Text.Json.Serialization;

namespace QuotesApi.Models;

public class Quote
{
    public const int AuthorMaxLength = 200;
    public const int TextMaxLength = 1000;

    public int Id { get; private set; }

    public string Author { get; private set; } = string.Empty;

    // No method changes Text after creation; it is set only by Create().
    public string Text { get; private set; } = string.Empty;

    [JsonIgnore]
    public bool IsDeleted { get; private set; }

    // Required by EF Core
    private Quote()
    {
    }

    public static QuoteCreateResult Create(string? author, string? text)
    {
        var trimmedAuthor = author?.Trim() ?? string.Empty;
        var trimmedText = text?.Trim() ?? string.Empty;

        var errors = new List<DomainError>();

        if (trimmedAuthor.Length is < 1 or > AuthorMaxLength)
            errors.Add(new DomainError(
                nameof(Author),
                $"Author must be between 1 and {AuthorMaxLength} characters."));

        if (trimmedText.Length is < 1 or > TextMaxLength)
            errors.Add(new DomainError(
                nameof(Text),
                $"Text must be between 1 and {TextMaxLength} characters."));

        if (errors.Count > 0)
            return QuoteCreateResult.Failure(errors);

        var quote = new Quote
        {
            Author = trimmedAuthor,
            Text = trimmedText
        };

        return QuoteCreateResult.Success(quote);
    }

    public void MarkAsDeleted()
    {
        IsDeleted = true;
    }
}
