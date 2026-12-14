using QuotesApi.Contracts;

namespace QuotesApi.Validation;

public sealed class CreateQuoteRequestValidator
{
    public const int MinAuthorLength = 2;
    public const int MaxAuthorLength = 100;
    public const int MinTextLength = 5;
    public const int MaxTextLength = 1000;

    public Dictionary<string, string[]> Validate(CreateQuoteRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        var authorError = ValidateLength(
            request.Author, "Author", MinAuthorLength, MaxAuthorLength);
        if (authorError is not null)
            errors["Author"] = [authorError];

        var textError = ValidateLength(
            request.Text, "Text", MinTextLength, MaxTextLength);
        if (textError is not null)
            errors["Text"] = [textError];

        return errors;
    }

    private static string? ValidateLength(string? value, string name, int min, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
            return $"{name} cannot be empty or whitespace.";

        var length = value.Trim().Length;

        if (length < min || length > max)
            return $"{name} must be between {min} and {max} characters.";

        return null;
    }
}
