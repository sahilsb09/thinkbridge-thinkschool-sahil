
namespace QuotesApi.Contracts;

// Author and Text rules are enforced by Quote.Create().
public class CreateQuoteRequest
{
    public string Author { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;
}
