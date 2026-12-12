
namespace QuotesApi.Contracts;

public record CreateCollectionRequest(
    string Name,
    int OwnerId
);
