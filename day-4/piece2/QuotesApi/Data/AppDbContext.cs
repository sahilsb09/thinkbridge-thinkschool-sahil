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

    public DbSet<User> Users => Set<User>();

    public DbSet<Collection> Collections => Set<Collection>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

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

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(rt => rt.Id);

            entity.Property(rt => rt.Token)
                .IsRequired()
                .HasMaxLength(64);

            entity.HasIndex(rt => rt.Token)
                .IsUnique();

            entity.Property(rt => rt.ReplacedByToken)
                .HasMaxLength(64);

            // Optimistic concurrency: EF adds "AND RevokedAt IS NULL" to the
            // UPDATE, so if two requests rotate the same token at once,
            // the loser updates 0 rows and gets DbUpdateConcurrencyException.
            entity.Property(rt => rt.RevokedAt)
                .IsConcurrencyToken();

            entity.HasIndex(rt => rt.FamilyId);

            entity.HasOne(rt => rt.User)
                .WithMany()
                .HasForeignKey(rt => rt.UserId)
                .IsRequired();
        });
    }
}
