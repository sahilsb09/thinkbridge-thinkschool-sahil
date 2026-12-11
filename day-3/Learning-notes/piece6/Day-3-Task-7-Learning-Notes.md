# Day 3 -- Task 7: Real SQL Server in CI with Testcontainers

## 1. What was the goal?

Run the integration tests against a **real SQL Server 2022** in a Docker
container, both locally and in GitHub Actions, in place of in-memory SQLite.

Requirements from the task:

-   Add the `Testcontainers.MsSql` package.
-   A test fixture starts a SQL Server 2022 container **before any tests run**
    and removes it **after** they finish.
-   The connection string comes from the container.
-   The `WebApplicationFactory` uses that connection string.
-   Migrations are applied on startup; each test seeds its own data.
-   Locally this needs Docker running; GitHub Actions runners already have Docker.

Deliverable: the Testcontainers fixture and the GitHub Actions /
docker-compose snippet that runs it.

## 2. Why this concept matters

In-memory SQLite (Task 6) is fast, but **SQLite is not the database you
deploy to**. Code that passes on SQLite can fail on SQL Server:

| Difference | SQLite | SQL Server |
|---|---|---|
| Transaction isolation | Locks the whole database; writers wait in line | Row and range locks; `Serializable` can **deadlock** |
| Collation | Case-sensitive by default | **Case-insensitive** by default |
| Dates | Stored as text | `datetime2(7)`; `DateTimeKind` is not stored |
| Types and limits | Loose typing, `TEXT` everywhere | Strict: `nvarchar(64)` vs. `nvarchar(max)`; `nvarchar(max)` cannot be indexed |
| SQL translation | EF's SQLite translator | EF's SQL Server translator |

The win: **catch database-specific bugs in CI, before deploy**.

## 3. How Testcontainers works

**Testcontainers** is a library that starts and stops Docker containers from
test code.

```
Test run starts
  -> fixture starts a SQL Server 2022 container (once)
  -> container reports its connection string
  -> each test creates a new database name inside the container
  -> WebApplicationFactory points the app at it
  -> app's startup migrations create the database and tables
  -> test seeds its own data and runs
  -> test's database is deleted
Test run ends
  -> fixture stops and removes the container
```

Testcontainers also starts a small helper container ("Ryuk") that removes
leftover containers even if the test run crashes. After the run, no SQL
Server container was left behind.

## 4. The app had to change first

The biggest surprise: this was **not only a test change**. The app was built
for SQLite, and its migrations were SQLite-specific:

```csharp
Id = table.Column<int>(type: "INTEGER", nullable: false)
    .Annotation("Sqlite:Autoincrement", true),
Author = table.Column<string>(type: "TEXT", nullable: false),
```

These cannot run on SQL Server. Changes in piece 6:

| Change | Why |
|---|---|
| `Microsoft.EntityFrameworkCore.Sqlite` → `.SqlServer`, `UseSqlite` → `UseSqlServer` | The app now targets the production database |
| Deleted the SQLite migrations, generated a new SQL Server `InitialCreate` | Column types are now `int`, `nvarchar`, `datetime2`, `uniqueidentifier` |
| Missing connection string now **throws** at startup | Before, it quietly fell back to `quotes.db`; a silent fallback hides configuration mistakes |
| Connection string removed from `appsettings.json`, added to `appsettings.Development.json` | Each environment supplies its own; tests supply theirs |
| `docker-compose.yml` for local development | `dotnet run` needs a SQL Server: `docker compose up -d` |
| `AppDbContextDesignTimeFactory` | Lets `dotnet ef migrations add` build the DbContext without running `Program.cs`, which needs JWT secrets |

Piece 5 keeps the SQLite version unchanged.

## 5. The fixture

```csharp
public sealed class SqlServerContainerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public Task InitializeAsync() => _container.StartAsync();
    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public string CreateDatabaseConnectionString()
    {
        var builder = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"quotes_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerContainerFixture>
{
    public const string Name = "SqlServer";
}
```

### Key ideas

-   **`IAsyncLifetime`**: xUnit calls `InitializeAsync` before the first test
    and `DisposeAsync` after the last one. That gives "start before any tests,
    tear down after".
-   **Collection fixture**: every test class marked
    `[Collection(SqlServerCollection.Name)]` shares **one** container. Starting
    a container per test would cost 10+ seconds each.
-   **xUnit injects the fixture** through the test class constructor:
    `public sealed class QuoteEndpointsTests(SqlServerContainerFixture sqlServer)`.
-   Classes in one collection run **one after another**, never in parallel.
-   In Testcontainers 4.17 the parameterless `new MsSqlBuilder()` is obsolete;
    the image is now passed to the constructor.

## 6. Isolation: one container, a fresh database per test

```csharp
await using var factory = new QuotesApiFactory(sqlServer.CreateDatabaseConnectionString());
```

-   Each test gets a new database name (`quotes_<guid>`).
-   The app's existing `ApplyMigrationsAsync` creates the database and tables
    on startup, which satisfies "apply migrations on startup".
-   The factory deletes the database in `DisposeAsync`
    (`EnsureDeletedAsync`), so the container stays small.

**Trade-off:** creating a SQL Server database is slow (~1 s per test). The
faster alternative is to migrate once and reset table data between tests with
the `Respawn` library. That's worth it when the suite grows.

## 7. The factory became simpler

Task 6 removed the app's `DbContext` registration and added a test one.
Now the factory only overrides the **connection string**:

```csharp
builder.UseSetting("ConnectionStrings:QuotesDb", connectionString);
```

So the app's **real** `AddDbContext` / `UseSqlServer` registration runs
unchanged. Fewer replacements means more of the real app is tested.

Still replaced: `IClock` (`FakeClock`) and Entra's OpenID metadata (no
network calls). Still set: the `"Testing"` environment and the test JWT key.

## 8. The bug SQL Server found (the main lesson)

A new test sends **two refreshes of the same token at the same moment**:

```csharp
var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
    client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = tokens!.RefreshToken })));

statuses.Should().NotContain(HttpStatusCode.InternalServerError);
statuses.Should().ContainSingle(s => s == HttpStatusCode.OK);
```

Result on SQL Server:

```
SqlException: Transaction (Process ID 78) was deadlocked on lock resources
with another process and has been chosen as the deadlock victim.
Expected statuses {500, 200} to not contain 500
```

### Why it deadlocked

`RotateAsync` used `IsolationLevel.Serializable`:

1.  Request A reads the token → takes a **shared range lock** and holds it.
2.  Request B reads the same token → takes a **shared range lock** too.
3.  A tries to update the row → needs an exclusive lock → waits for B.
4.  B tries to update the row → needs an exclusive lock → waits for A.
5.  SQL Server detects the cycle and kills one: **error 1205 → 500**.

SQLite never shows this, because it locks the **whole database** and makes
the second writer wait. The bug would have reached production.

### The fix: optimistic concurrency

```csharp
// AppDbContext
entity.Property(rt => rt.RevokedAt).IsConcurrencyToken();
```

-   EF now adds `AND RevokedAt IS NULL` to the UPDATE.
-   The transaction uses the default isolation level (READ COMMITTED), not
    `Serializable`.
-   The first request updates the row. The second request's UPDATE finds
    `RevokedAt` already set, so it updates **0 rows**, and EF throws
    `DbUpdateConcurrencyException`.
-   `RefreshTokenService` catches that and returns `null` → a clean **401**.

```csharp
private async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
{
    try { await _dbContext.SaveChangesAsync(cancellationToken); return true; }
    catch (DbUpdateConcurrencyException) { return false; }
}
```

> **Concept: pessimistic vs. optimistic concurrency.** Pessimistic locks rows
> up front (`Serializable`, `UPDLOCK`) and can deadlock. Optimistic assumes
> conflicts are rare and checks at write time ("update only if nobody changed
> it"). EF Core's concurrency tokens are optimistic.

**Behavior choice:** the request that loses the race gets a 401 but does
**not** revoke the token family. A real replay of an already-rotated token
(the existing reuse test) still revokes the whole family.

**Race tests can pass by luck**, so the test was run 4 times after the fix.
It passed every time.

### Changing the model means a new migration

`IsConcurrencyToken()` changes the EF model (not the table structure).
EF Core 9+ refuses to migrate when the model and the migrations disagree, so
the migration snapshot was regenerated. Rule: **after any model change, run
`dotnet ef migrations add`**.

## 9. The other two SQL Server tests

| Test | What it shows |
|---|---|
| `Login_WithEmailInDifferentCase_Succeeds` | Login works regardless of letter case (the code lowercases, and SQL Server's collation is case-insensitive anyway) |
| `RefreshToken_ExpiresAt_RoundTripsWithFullPrecision` | `datetime2(7)` keeps every tick (the legacy `datetime` type rounds to ~3 ms), but `DateTimeKind` comes back `Unspecified`, so "always UTC" must be a convention |

Other test change: the migration test read SQLite's `sqlite_master`; it now
reads `INFORMATION_SCHEMA.TABLES`.

## 10. GitHub Actions

```yaml
jobs:
  sqlserver-integration-tests:
    runs-on: ubuntu-latest      # has Docker, which Testcontainers needs
    timeout-minutes: 20
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: 10.0.x
      - run: docker pull mcr.microsoft.com/mssql/server:2022-latest
      - run: dotnet restore day-3/piece6/Quotes.Tests.Integration/Quotes.Tests.Integration.csproj
      - run: dotnet test day-3/piece6/Quotes.Tests.Unit/Quotes.Tests.Unit.csproj --configuration Release
      - run: dotnet test day-3/piece6/Quotes.Tests.Integration/Quotes.Tests.Integration.csproj --configuration Release --no-restore
```

-   **No database service in the workflow.** The fixture starts SQL Server
    itself, so the same tests run identically locally and in CI.
-   **`paths` filter:** the workflow runs only when `day-3/piece6/**` or the
    workflow file changes.
-   **`workflow_dispatch`** allows starting it by hand from the Actions tab.
-   The separate `docker pull` step shows the download time in the log.
-   **Image caching:** GitHub-hosted runners start fresh each run, so the
    ~1.5 GB image is downloaded every time (roughly 30-90 s), not cached.
-   **Result:** the workflow ran successfully on GitHub Actions, and the PR
    was merged into `master`.

## 11. Local setup lessons

-   Docker Desktop must be **running**, not only installed. The first error
    was "failed to connect to the docker API".
-   Docker must use **Linux containers**, with ~2 GB+ memory for SQL Server
    (this machine had 4 GB).
-   Pulling the image ahead of time (`docker pull`) avoids a long first run.
-   To run the app locally: `docker compose up -d` in `day-3/piece6`, then
    `dotnet run`.
-   The docker-compose password is for the local container only. Never reuse
    it for a real server.

## 12. Result: the pyramid, measured

| Suite | Database | Tests | Time | Per test |
|---|---|---|---|---|
| Unit | none | 43 | ~1 s | ~7 ms |
| Integration (piece 5) | in-memory SQLite | 31 | ~5 s | ~150 ms |
| Integration (piece 6) | SQL Server container | 34 | ~1 min | ~1 s |

Each layer is slower and catches bugs the faster layers cannot. The SQL
Server layer found a deadlock that 31 SQLite tests had missed.

## 13. Practice exercises

1.  Remove `.IsConcurrencyToken()` and put `IsolationLevel.Serializable` back.
    Run `Refresh_WithSameTokenSentConcurrently_NeverReturnsServerError` and
    read the deadlock message.
2.  Run the same concurrency test against piece 5 (SQLite). Why does it not
    deadlock there?
3.  Change a `HasMaxLength(64)` to no limit on an indexed column, add a
    migration, and run the tests. What does SQL Server say?
4.  Replace "a new database per test" with the `Respawn` library and compare
    the total run time.

## 14. Key takeaways

-   **Test against the database you deploy to.** SQLite hid a production bug.
-   Switching databases means switching **providers and migrations**, not
    just a connection string.
-   One container per run (collection fixture), **a fresh database per test**.
-   Override as little as possible: here, only the connection string.
-   `Serializable` on SQL Server can deadlock; prefer **optimistic
    concurrency** (concurrency tokens) for "only one request may win" rules.
-   Every EF model change needs a migration, even with no table change.
-   Testcontainers makes CI simple: the same tests, no database setup in the
    workflow.
