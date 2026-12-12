namespace QuotesApi.Models;

public class Quote
{
    public const int MaxAuthorLength = 100;
    public const int MaxTextLength = 1000;

    public int Id { get; set; }
    public string Author { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string OwnerId { get; set; } = string.Empty;

    public static Result<Quote> Create(string? author, string? text, string? ownerId)
    {
        var errors = new List<string>();

        var trimmedAuthor = author?.Trim() ?? string.Empty;
        var trimmedText = text?.Trim() ?? string.Empty;

        if (trimmedAuthor.Length == 0)
            errors.Add("Author is required.");
        else if (trimmedAuthor.Length > MaxAuthorLength)
            errors.Add($"Author cannot exceed {MaxAuthorLength} characters.");

        if (trimmedText.Length == 0)
            errors.Add("Text is required.");
        else if (trimmedText.Length > MaxTextLength)
            errors.Add($"Text cannot exceed {MaxTextLength} characters.");

        if (string.IsNullOrWhiteSpace(ownerId))
            errors.Add("Owner is required.");

        if (errors.Count > 0)
            return Result<Quote>.Failure(errors);

        return Result<Quote>.Success(new Quote
        {
            Author = trimmedAuthor,
            Text = trimmedText,
            OwnerId = ownerId!
        });
    }
}
