// using Microsoft.EntityFrameworkCore;
// using QuotesApi.Models;

// namespace QuotesApi.Data;

// public class AppDbContext : DbContext
// {
//     public AppDbContext(DbContextOptions<AppDbContext> options)
//         : base(options)
//     {
//     }
//     public DbSet<Quote> Quotes => Set<Quote>();
// }





using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<Collection> Collections => Set<Collection>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Quote>(quote =>
        {
            quote.HasKey(q => q.Id);

            quote.Property(q => q.Author)
                .IsRequired()
                .HasMaxLength(Quote.AuthorMaxLength);

            quote.Property(q => q.Text)
                .IsRequired()
                .HasMaxLength(Quote.TextMaxLength);

            quote.Property(q => q.IsDeleted)
                .IsRequired()
                .HasDefaultValue(false);

            // Soft-deleted quotes are excluded from normal queries.
            quote.HasQueryFilter(q => !q.IsDeleted);
        });

        modelBuilder.Entity<Collection>(collection =>
        {
            collection.HasKey(c => c.Id);

            collection.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(80);

           collection.OwnsMany(c => c.Items, item =>
{
    item.ToTable("CollectionItems");

    item.WithOwner()
        .HasForeignKey("CollectionId");

    item.Property<int>("CollectionId")
        .ValueGeneratedNever();

    item.Property(i => i.QuoteId)
        .IsRequired()
        .ValueGeneratedNever();

    item.Property(i => i.AddedAt)
        .IsRequired();

    item.HasKey("CollectionId", "QuoteId");
});

            collection.Navigation(c => c.Items)
                .UsePropertyAccessMode(PropertyAccessMode.Field);
        });
    }
}
