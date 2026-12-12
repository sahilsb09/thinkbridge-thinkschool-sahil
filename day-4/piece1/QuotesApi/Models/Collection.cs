
namespace QuotesApi.Models;

public class Collection
{
    private readonly List<CollectionItem> _items = new();

    public int Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int OwnerId { get; private set; }

    public IReadOnlyCollection<CollectionItem> Items => _items.AsReadOnly();

    // Required by EF Core
    private Collection()
    {
    }

    public Collection(string name, int ownerId)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 3 || name.Trim().Length > 80)
            throw new ArgumentException("Collection name must be between 3 and 80 characters.");

        if (ownerId <= 0)
            throw new ArgumentException("Owner ID must be valid.");

        Name = name.Trim();
        OwnerId = ownerId;
    }

    public void AddItem(int quoteId)
    {
        if (quoteId <= 0)
            throw new ArgumentException("Quote ID must be valid.");

        if (_items.Count >= 50)
            throw new InvalidOperationException("Collection cannot contain more than 50 items.");

        if (_items.Any(item => item.QuoteId == quoteId))
            throw new InvalidOperationException("Quote already exists in this collection.");

        _items.Add(new CollectionItem(quoteId, DateTime.UtcNow));
    }

    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(item => item.QuoteId == quoteId);

        if (item is null)
            throw new InvalidOperationException("Quote not found in this collection.");

        _items.Remove(item);
    }
}
