
using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Contracts;

public class CreateQuoteRequest
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string Author { get; set; } = string.Empty;

    [Required]
    [StringLength(1000, MinimumLength = 5)]
    public string Text { get; set; } = string.Empty;
}
