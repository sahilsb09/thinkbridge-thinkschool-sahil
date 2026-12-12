# Day 3 -- Task 6: Integration Tests with WebApplicationFactory

## 1. What was the goal?

Build the middle of the testing pyramid: a `Quotes.Tests.Integration` project
that boots the **real** QuotesApi (`Program.cs`) in memory and sends real HTTP
requests through the full pipeline.

Requirements from the task:

-   Use `WebApplicationFactory<Program>` from `Microsoft.AspNetCore.Mvc.Testing`.
-   Override the `DbContext` with in-memory SQLite via `ConfigureWebHost`.
-   Override `IClock` with a fake. **Everything else stays real.**
-   10+ tests covering every endpoint, success and failure paths,
    auth-required endpoints with and without tokens, validation returning
    ProblemDetails, and EF migrations applied.
-   Each test gets its own `HttpClient` and a **fresh database**. Never share
    state between tests.

Deliverable: the factory subclass, 2 tests (one happy, one error path) and the
test run output.

## 2. Why this concept matters

Unit tests (Task 4) prove the **logic** is right. They cannot tell you whether
the app is **wired** correctly:

| Bug | Unit test catches it? | Integration test catches it? |
|---|---|---|
| Forgot to register a service in DI | No | Yes: 500 at runtime |
| Endpoint missing `.RequireAuthorization(...)` | No | Yes: "no token" test gets 200, not 401 |
| A LINQ query EF cannot translate to SQL | No | Yes: real SQLite runs it |
| A migration missing for a new column | No | Yes: migration test fails |
| JSON property named `author` vs. `access_token` | No | Yes: client cannot read the response |
| Validation not returning ProblemDetails | No | Yes: content type is checked |

This is the **middle of the pyramid**: fewer tests than the unit layer,
slower (~150 ms each), and focused on wiring rather than rules.

## 3. `WebApplicationFactory<Program>`: what it does

-   Runs your real `Program.cs`: same DI, middleware, auth, routing, migrations.
-   Hosts it on an **in-memory test server**: no port, no network.
-   `factory.CreateClient()` returns an `HttpClient` wired straight into the
    pipeline.
-   `factory.Services` gives access to the app's DI container (for seeding
    data and checking the database).

### Real `Program` vs. a hand-built host

The older `QuotesApi.Tests` project (piece 3) built a **small app by hand**
with selected services. That tests pieces, not the real app, and it can
**drift**: add middleware to `Program.cs` and those tests never see it.
`WebApplicationFactory<Program>` always tests the real thing.

In .NET 10 the generated `Program` class is public, so no
`public partial class Program { }` was needed.

## 4. The factory: what gets replaced and why

```csharp
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public QuotesApiFactory() { _connection.Open(); }

    public FakeClock Clock { get; } = new(DateTimeOffset.UtcNow);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", JwtSigningKey);

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);

            services.PostConfigure<JwtBearerOptions>("EntraJwt", options =>
                options.ConfigurationManager =
                    new StaticConfigurationManager<OpenIdConnectConfiguration>(
                        new OpenIdConnectConfiguration()));
        });
    }
}
```

| Replaced | With | Why |
|---|---|---|
| File database `quotes.db` | In-memory SQLite, one per factory | Fast, isolated, no leftover files |
| `IClock` | `FakeClock` | Time-based rules become testable |
| Entra OpenID metadata | Static empty configuration | Tests must never call `login.microsoftonline.com` |
| Environment | `"Testing"` | `"Development"` runs the user seeder, which needs a secret |
| `Jwt:Key` | A test key via `UseSetting` | The real key lives in user secrets, which tests don't load |

**Stays real:** middleware, the `InternalJwt` scheme, authorization policies,
the owner handler, validation, EF Core, repositories, migrations.

## 5. Lessons from the snags

### 5.1 In-memory SQLite lives only while its connection is open

`DataSource=:memory:` creates a database that **disappears when the
connection closes**. So the factory opens one connection in its constructor,
passes that *connection object* (not a connection string) to `UseSqlite`, and
closes it in `DisposeAsync`. Every `DbContext` in that factory shares the
same database.

### 5.2 Removing the real DbContext registration (EF Core 9/10)

`AddDbContext` registers two things: `DbContextOptions<AppDbContext>` and an
`IDbContextOptionsConfiguration<AppDbContext>`. Remove **both** before adding
the test one, otherwise the real `UseSqlite("Data Source=quotes.db")` still
runs. Proof it worked: no `quotes.db` file appeared after the run.

### 5.3 `ConfigureTestServices` vs. `ConfigureServices`

`ConfigureTestServices` runs **after** `Program.cs` has registered its
services, so removals and replacements win. `ConfigureServices` can run
before, and the app would then overwrite the test registrations.

### 5.4 `UseSetting` for configuration Program reads early

`AddJwtAuthentication` reads `Jwt:Key` from `builder.Configuration` before
`Build()`, and throws if it's missing. `builder.UseSetting(...)` is applied
early enough for that. Configuration added through
`ConfigureAppConfiguration` can arrive too late for code that runs before
`Build()`.

### 5.5 The fake clock vs. JWT expiry (important)

`TokenService` uses `IClock` to set token expiry, but the **JWT middleware
checks expiry against real time**. A fake clock frozen in the past (e.g.
2026-01-15) would make every issued token already expired → 401 everywhere.

Fix: a fake clock that **starts at the real current time** and can be moved
forward:

```csharp
public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = start;
    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}
```

This also lets a test check refresh-token expiry without waiting 7 days:

```csharp
factory.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromSeconds(1));
var response = await client.PostAsJsonAsync("/api/auth/refresh", ...);
response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
```

### 5.6 Login tokens have no scope claim

`POST /api/quotes` requires the claim `scope: quotes.write`, but
`TokenService` only adds the user id and email. So a logged-in user cannot
create quotes through the real login flow.

Fix for tests: `TestAuth.CreateAccessToken(factory, userId, scopes)` mints a
JWT signed with the app's own configured key, issuer and audience. The real
`InternalJwt` scheme still validates the signature, issuer, audience and
lifetime, so authentication is tested for real. One separate test
(`Login_ThenCallProtectedEndpoint_AcceptsIssuedAccessToken`) uses a real
`/login` token from start to finish.

## 6. Isolation: a fresh app and database per test

```csharp
await using var factory = new QuotesApiFactory();   // new app + new DB
var client = factory.CreateClient();                // new HttpClient
```

-   Every test creates its own factory. `await using` disposes the app and
    closes the connection, so the database is deleted.
-   Trade-off: simplest and fully isolated, but each test pays app startup
    (~100-200 ms). A shared factory with a fresh database per test is faster
    but more complex. The next piece (Testcontainers) is where startup cost
    starts to matter.
-   Proven by `EachFactory_StartsWithEmptyDatabase`: seeds a quote in one
    factory, then checks a second factory's database is empty.

### Seeding through DI

```csharp
await using var scope = factory.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
db.Users.Add(user);
await db.SaveChangesAsync();
```

Passwords are hashed with `BCrypt.HashPassword(password, workFactor: 4)`: a
low work factor keeps tests fast, and `Verify` accepts any cost.

### Response DTOs live in the test project

The tests read responses into their own records (`QuoteDto`, `TokensDto`),
not the app's classes. If the API renames a JSON property, the tests break,
just as a real client would.

## 7. What the 31 tests cover

| Endpoint | Tests |
|---|---|
| `GET /api/quotes` | Valid paging returns page 2; invalid paging → 400 ProblemDetails |
| `GET /api/quotes/{id}` | Exists → 200; missing → 404 |
| `POST /api/quotes` | Scope + valid → 200 and saved; no token → 401; no scope → 403; invalid body → 400 ProblemDetails |
| `DELETE /api/quotes/{id}` | Owner → 204; no token → 401; non-owner → 403 and quote kept; missing → 404 |
| `POST /api/auth/login` | Valid → tokens; wrong password → 401; issued token works on a protected endpoint |
| `POST /api/auth/refresh` | Active → rotated; reused → 401 and family revoked; expired (clock advanced) → 401 |
| `POST /api/auth/logout` | 204, then refresh fails |
| `POST /api/collections` | Valid → 201 + Location; short name → 400 |
| `GET /api/collections/{id}` | Exists with items; missing → 404 |
| `POST /api/collections/{id}/items` | Adds item; unknown quote → 404; duplicate → 400 ProblemDetails |
| `DELETE /api/collections/{id}/items/{quoteId}` | Removes → 204; not in collection → 404 |
| Migrations | All applied, none pending; every table exists; databases are isolated |

## 8. Checking that the tests can fail

A test that can never fail proves nothing. Two experiments:

| Change made to the app | Result | Lesson |
|---|---|---|
| Removed `.RequireAuthorization("can-edit-quotes")` from `POST /api/quotes` | `CreateQuote_WithTokenMissingWriteScope_ReturnsForbidden` failed: *expected 403, found 200* | The tests really guard the policy |
| Removed `app.UseAuthentication()` | Nothing failed | Since .NET 7, ASP.NET Core adds auth middleware automatically when auth services are registered. The line was never needed. |

## 9. Result: the pyramid, measured

| Suite | Tests | Time | Per test |
|---|---|---|---|
| Unit (`Quotes.Tests.Unit`) | 43 | ~0.3-1 s | ~7 ms |
| Integration (`Quotes.Tests.Integration`) | 31 | ~4-5 s | ~150 ms |
| Older hand-built host (`QuotesApi.Tests`) | 19 | ~9-11 s | ~500 ms |

```
Passed!  - Failed: 0, Passed: 31, Skipped: 0, Total: 31, Duration: 4 s - Quotes.Tests.Integration.dll (net10.0)
```

Run them:

```
dotnet test day-3/piece5/Quotes.Tests.Integration
dotnet test day-3/piece5/Quotes.Tests.Unit
dotnet test day-3/piece5/QuotesApi.Tests
```

## 10. Findings about the app

-   **Collection endpoints have no authentication.** Anyone can create a
    collection with any `ownerId`. The tests document current behavior; they
    don't fix it.
-   **Login tokens never carry `quotes.write`**, so real logged-in users
    cannot create quotes.
-   `Collection.AddItem` still uses `DateTime.UtcNow`, so the fake clock does
    not control collection timestamps.
-   The older `QuotesApi.Tests` overlaps with the new project; only the new
    one boots the real `Program`.

## 11. Practice exercises

1.  Remove the `IDbContextOptionsConfiguration` removal line from the factory
    and run the tests. Does a `quotes.db` file appear?
2.  Change `FakeClock` to start at `2026-01-15` and run
    `Login_ThenCallProtectedEndpoint_AcceptsIssuedAccessToken`. Explain the 401.
3.  Remove `.RequireAuthorization()` from `DELETE /api/quotes/{id}`. Which
    tests fail?
4.  Add `[Authorize]`-style protection to `POST /api/collections` and write
    the "without token → 401" test first.

## 12. Key takeaways

-   Unit tests check **rules**; integration tests check **wiring**.
-   Boot the **real** `Program`; replace only the boundaries (database, clock,
    external identity provider).
-   In-memory SQLite needs one **open connection** for its lifetime.
-   Use `ConfigureTestServices` so test registrations win, and `UseSetting`
    for configuration read before `Build()`.
-   A fake clock must agree with anything still using **real** time (JWT
    validation).
-   One factory per test gives full isolation at the cost of startup time.
-   Break the code on purpose to prove the tests can fail.
