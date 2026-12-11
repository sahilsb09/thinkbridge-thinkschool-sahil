# Day 3 -- Task 4: Unit Tests with xUnit, FluentAssertions and NSubstitute

## 1. What was the goal?

Build the base of the testing pyramid: a separate `Quotes.Tests.Unit` project
with 20+ fast unit tests (no database, no HTTP, no `WebApplicationFactory`).

Requirements from the task:

-   xUnit + FluentAssertions + NSubstitute (or Moq).
-   One test class per production class.
-   Naming: `Method_StateUnderTest_ExpectedBehavior`.
-   Cover: validators (every branch), the `Quote.Create` factory (success +
    every failure mode), refresh-token reuse detection, and `IClock`-using
    services with a fake clock.
-   Every test follows AAA (Arrange, Act, Assert).
-   No SetUp methods that hide arrangement; be explicit in each test.
-   `[Theory]` + `[InlineData]` for parameterized cases.

Deliverable: 3 sample tests, an all-green run, and the total time.

## 2. The core lesson: testable code is designed, not added later

A unit test needs code that is:

1.  **Free of I/O**: no database, network or files.
2.  **Deterministic**: same input, same result, every run.
3.  **Fast**: milliseconds.

Piece 3's code failed this in exactly the places the task wanted tested:

```csharp
// piece3 RefreshTokenService: the reuse logic was buried in here
var refreshToken = await _dbContext.RefreshTokens...   // needs a database
if (refreshToken.ExpiresAt <= DateTime.UtcNow)          // depends on real time
```

So most of the work was **refactoring to make the code testable**. Writing the
tests afterward was the easy part.

| What was missing in piece 3 | What piece 4 added |
|---|---|
| No `Quote.Create`; `Quote` was a plain class | `Quote.Create(...)` returning `Result<Quote>` |
| Validation written inline in the endpoint lambda | `CreateQuoteRequestValidator` class |
| `DateTime.UtcNow` called directly | `IClock` + `SystemClock`, injected via DI |
| Reuse detection mixed with EF, transactions, logging | Pure `RefreshTokenPolicy` class |

## 3. `IClock`: controlling time

**Problem:** `DateTime.UtcNow` is a hidden input. You cannot test "a token
expiring exactly now is expired" against a real clock, and a test that passes
at 11:59 may fail at 12:00.

**Fix:** make time an explicit dependency.

```csharp
public interface IClock { DateTimeOffset UtcNow { get; } }

public sealed class SystemClock : IClock            // production: real time
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
```

```csharp
public TokenService(IOptions<JwtOptions> jwtOptions, IClock clock) { ... }
var now = _clock.UtcNow.UtcDateTime;
```

-   Production code registers it: `services.AddSingleton<IClock, SystemClock>()`.
-   Tests pass in a fake clock frozen at a chosen moment.

> **Concept: dependency injection as a test seam.** Anything your code
> *reaches out to grab* (time, random numbers, the database) is hard to test.
> Anything it *receives* can be replaced in a test.

## 4. `RefreshTokenPolicy`: separating decisions from I/O

The most important refactor. `RotateAsync` mixed two kinds of code:

| Decisions (pure logic) | Side effects (I/O) |
|---|---|
| Is the token missing, revoked, reused, expired or active? | Begin a transaction |
| Which tokens in the family get revoked? | Query the database |
| What does the replacement token look like? | Save, commit, log |

The **decisions** moved into a static class that works only on plain objects:

```csharp
public static RefreshTokenStatus Evaluate(RefreshToken? token, DateTime nowUtc)
{
    if (token is null)               return NotFound;
    if (token.RevokedAt is not null)
        return token.ReplacedByToken is null ? Revoked : Reused;
    if (token.ExpiresAt <= nowUtc)   return Expired;
    return Active;
}
```

`nowUtc` is a **parameter**, not even an `IClock`. A function whose output
depends only on its inputs is a **pure function**, the easiest code to test.

The service is now a thin layer: load data, ask the policy, save.

```csharp
var status = RefreshTokenPolicy.Evaluate(refreshToken, now);      // decide
if (status == RefreshTokenStatus.Reused)
{
    var family = await _dbContext.RefreshTokens.Where(...).ToListAsync(); // load
    RefreshTokenPolicy.RevokeFamily(family, now);                         // decide
    await _dbContext.SaveChangesAsync();                                  // save
}
```

> **Concept: functional core, imperative shell.** Keep the logic pure and
> push I/O to the edges. Unit test the core with many fast tests; integration
> test the shell with a few slow ones. This is what produces the pyramid shape.

**Why the order of checks matters:** the revoked/reused check runs *before*
the expiry check. If an attacker replays an old stolen token that has also
expired, we still want to detect the reuse and revoke the whole family, not
just reply "expired". The test
`Evaluate_WithRotatedTokenThatHasAlsoExpired_ReturnsReused` locks this in, so
a future refactor cannot change the order silently.

## 5. `Quote.Create` and `Result<T>`: a factory with explicit failure

Before, any code could build an invalid quote with `new Quote { Author = "" }`.
A **factory method** puts the rules in one place:

```csharp
public static Result<Quote> Create(string? author, string? text, string? ownerId)
{
    var errors = new List<string>();
    if (trimmedAuthor.Length == 0) errors.Add("Author is required.");
    ...
    return errors.Count > 0 ? Result<Quote>.Failure(errors)
                            : Result<Quote>.Success(new Quote { ... });
}
```

Why return `Result<T>` instead of throwing an exception?

-   Invalid user input is *expected*, not exceptional.
-   The caller is forced to check `IsSuccess`.
-   It collects **all** errors at once, not one at a time.
-   Tests are simple: assert on `result.Errors`; no `Assert.Throws` needed.

Known trade-off: `Quote` still has public setters, because the existing
authorization tests build quotes with `new Quote { Id = 1, OwnerId = "alice" }`.
So `Create` is the intended way to make a valid quote, but nothing forces it.

## 6. `CreateQuoteRequestValidator`: logic out of the endpoint

Piece 3 had about 25 lines of validation inside the `MapPost` lambda. Code
inside an endpoint lambda can only be tested over HTTP (an integration test).
In its own class it can be tested in about 1 ms:

```csharp
var errors = validator.Validate(request);
if (errors.Count > 0) return Results.ValidationProblem(errors, ...);
```

**Validator vs. factory: why both?**

| | Validator | `Quote.Create` |
|---|---|---|
| Serves | The API client | The domain |
| Example rule | "Author must be 2-100 chars" (UX rule) | "Author can't be empty" (invariant) |
| Output | Field-keyed errors for a 400 response | `Result<Quote>` |

## 7. How the tests are built

### Anatomy of one test

```csharp
[Fact]                                                       // one case
public void Evaluate_WithExpiryExactlyNow_ReturnsExpired()   // Method_State_Expected
{
    // Arrange: build everything here, visibly
    var now = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
    var token = new RefreshToken { ExpiresAt = now };

    // Act: exactly ONE call
    var status = RefreshTokenPolicy.Evaluate(token, now);

    // Assert: check the outcome
    status.Should().Be(RefreshTokenStatus.Expired);
}
```

-   **The name** is the documentation. When it fails in CI you know what broke
    without opening the file.
-   **The fixed date** makes it deterministic. Never use `DateTime.Now` in a test.
-   **One Act line.** If you call two methods, you are probably testing two things.

### `[Theory]` + `[InlineData]`: one method, many cases

```csharp
[Theory]
[InlineData(null)]
[InlineData("")]
[InlineData("   ")]
public void Create_WithMissingAuthor_ReturnsAuthorRequiredError(string? author)
```

xUnit runs this 3 times and reports each run separately. Use it when **only
the input changes and the expected result stays the same**.

### Boundary value testing

For "2 to 100 characters", bugs hide at the edges (`<` vs `<=`), so test both
sides of each edge:

| Length | 1 | **2** | **100** | 101 |
|---|---|---|---|---|
| Expected | invalid | valid | valid | invalid |

Same idea for `Evaluate_WithExpiryExactlyNow_ReturnsExpired`, which checks
`<=` rather than `<`.

### NSubstitute: a fake made on the spot

```csharp
var clock = Substitute.For<IClock>();   // an object implementing IClock
clock.UtcNow.Returns(now);              // "when asked for UtcNow, return this"
var sut = new TokenService(options, clock);
```

`sut` = **System Under Test**, the object being tested.

### FluentAssertions features used

| Code | Checks |
|---|---|
| `.Should().Be(x)` | Equality |
| `.Should().BeEmpty()` / `.BeNull()` | Empty collection / null |
| `.Should().ContainSingle().Which.Should().Be("...")` | Exactly one item, then checks it |
| `.Should().BeEquivalentTo("a", "b")` | Same items, any order |
| `.Should().ContainKey("Author").WhoseValue.Should()...` | Dictionary key, then its value |
| `.Should().Be(x, "because ...")` | Adds a reason to the failure message |

Note: FluentAssertions 8.x is free only for non-commercial use. For work
projects, teams often pin 7.x or use Shouldly.

### Why no shared setup?

`TokenServiceTests` repeats the `JwtOptions` block three times on purpose.
The task says "no SetUp methods that hide arrangement": when a test fails, you
should understand it from that one method alone. In tests, **clarity matters
more than DRY**.

## 8. What the 43 tests cover

| Test class | Tests | Covers |
|---|---|---|
| `QuoteTests` | 15 | Success, trimming, missing author/text/owner, too-long author/text, all missing |
| `CreateQuoteRequestValidatorTests` | 15 | Valid, blank, too short, too long, exact boundaries, trimmed length, both invalid |
| `RefreshTokenPolicyTests` | 10 | Not found, active, expired, expiring exactly now, reused, reused-and-expired, revoked, family revocation, rotation |
| `TokenServiceTests` | 3 | Validity window from the fake clock, `ExpiresIn` seconds, claims |

## 9. Result: the pyramid, measured

| Suite | Tests | Time | Per test |
|---|---|---|---|
| Unit (`Quotes.Tests.Unit`) | 43 | 309 ms | ~7 ms |
| Integration (`QuotesApi.Tests`) | 19 | 11 s | ~580 ms |

```
Passed!  - Failed: 0, Passed: 43, Skipped: 0, Total: 43, Duration: 309 ms - Quotes.Tests.Unit.dll (net10.0)
```

Run them:

```
dotnet test day-3/piece4/Quotes.Tests.Unit
dotnet test day-3/piece4/QuotesApi.Tests
```

## 10. Known gaps

-   `RefreshTokenService` uses `IClock` but has no unit test with a fake
    clock. Its decisions are unit tested through `RefreshTokenPolicy`; its
    database work is covered by the integration test
    `Refresh_WhenRotatedTokenIsReused_RevokesFamilyAndRejectsActiveToken`.
-   `Collection.AddItem` still calls `DateTime.UtcNow` directly.

## 11. Practice exercises

1.  Open piece 3 and piece 4 `RefreshTokenService.cs` side by side and find
    where each decision moved.
2.  Read `RefreshTokenPolicy.cs`, then `RefreshTokenPolicyTests.cs`, and match
    each test to the line it covers.
3.  **Break things on purpose:** change `<=` to `<` in `Evaluate` and run the
    tests. Which test fails, and what does the message say? Then swap the
    revoked and expired checks and watch the reuse test catch it.
4.  Inject `IClock` into `Collection.AddItem` and write a unit test for it
    using the same pattern.

## 12. Key takeaways

-   Testable code is **designed**: inject what changes (time, I/O), keep
    decisions pure.
-   **Functional core, imperative shell** gives many fast unit tests and few
    slow integration tests: the pyramid.
-   A test name should read like a specification: `Method_State_Expected`.
-   Test the **edges** of every rule, not just the middle.
-   Prefer explicit arrangement in each test over shared setup.
