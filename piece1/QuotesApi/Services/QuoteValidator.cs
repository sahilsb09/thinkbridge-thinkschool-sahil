using System.ComponentModel.DataAnnotations;
using QuotesApi.Contracts;
using QuotesApi.Validation;

namespace QuotesApi.Services;

public class QuoteValidator : IQuoteValidator
{
    public Dictionary<string, string[]> Validate(CreateQuoteRequest request)
    {
        var validationResults = new List<ValidationResult>();

        Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            validationResults,
            validateAllProperties: true);

        var errors = validationResults
            .SelectMany(result => result.MemberNames.Select(member =>
                new { Member = member, Error = result.ErrorMessage! }))
            .GroupBy(item => item.Member)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item => item.Error).ToArray());

        if (string.IsNullOrWhiteSpace(request.Author))
            errors["Author"] = ["Author cannot be empty or whitespace."];

        if (string.IsNullOrWhiteSpace(request.Text))
            errors["Text"] = ["Quote text cannot be empty or whitespace."];

        return errors;
    }
}