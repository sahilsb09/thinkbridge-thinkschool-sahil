using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace QuotesApi.Data;

// Used only by `dotnet ef` (migrations). Lets the tools build the DbContext
// without running Program.cs, which needs JWT secrets. No connection is opened
// when adding a migration.
public sealed class AppDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost,1433;Database=QuotesDb;Trusted_Connection=False;TrustServerCertificate=True")
            .Options;

        return new AppDbContext(options);
    }
}
