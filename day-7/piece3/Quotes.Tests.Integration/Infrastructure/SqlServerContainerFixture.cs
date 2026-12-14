using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Quotes.Tests.Integration.Infrastructure;

// Starts ONE SQL Server 2022 container before the first test in the
// "SqlServer" collection runs, and removes it after the last one finishes.
// Each test still gets its own database inside this container.
public sealed class SqlServerContainerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    // A connection string to a brand-new, not-yet-created database.
    // The app's startup migrations create it.
    public string CreateDatabaseConnectionString()
    {
        var builder = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"quotes_{Guid.NewGuid():N}"
        };

        return builder.ConnectionString;
    }
}

// Every test class marked [Collection(SqlServerCollection.Name)] shares
// the one container above. xUnit runs the classes in a collection one
// after another, never in parallel.
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerContainerFixture>
{
    public const string Name = "SqlServer";
}
