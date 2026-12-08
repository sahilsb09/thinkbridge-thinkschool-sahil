
namespace QuotesApi.Models;

public sealed class QuoteCreateResult
{
    private QuoteCreateResult(Quote? quote, IReadOnlyList<DomainError> errors)
    {
        Quote = quote;
        Errors = errors;
    }

    public Quote? Quote { get; }

    public IReadOnlyList<DomainError> Errors { get; }

    public bool IsSuccess => Quote is not null;

    internal static QuoteCreateResult Success(Quote quote) =>
        new(quote, []);

    internal static QuoteCreateResult Failure(IReadOnlyList<DomainError> errors) =>
        new(null, errors);
}
