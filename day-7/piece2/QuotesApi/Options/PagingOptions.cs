using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Options;

// "Paging" section. Read through IOptionsSnapshot in the quotes endpoint, so a
// changed MaxPageSize in appsettings.json applies from the next request on,
// without a restart.
//
// Validated with data annotations ([Range]) instead of a hand-written
// validator: fine for simple rules like this one.
public sealed record PagingOptions
{
    public const string SectionName = "Paging";

    [Range(1, 1000)]
    public int MaxPageSize { get; init; } = 100;
}
