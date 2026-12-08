
using QuotesApi.Contracts;

namespace QuotesApi.Validation;

public interface IQuoteValidator
{
    Dictionary<string, string[]> Validate(CreateQuoteRequest request);
}
