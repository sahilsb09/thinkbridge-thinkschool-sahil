# Day 4 -- Task 2: Drive the Day 3 Auth Code to 80% Coverage

## 1. What was the goal?

Get the Day 3 **auth code** to **80%+ line coverage**, honestly.

Rules from the task:

-   Run `dotnet test --collect:"XPlat Code Coverage"` and read the report.
-   For every uncovered branch: **add a test that would catch a real
    regression**, or **delete the code if it's dead**.
-   No tests written just to turn lines green.
-   If 80% needs fake tests, **find the architecture problem instead**:
    hard-to-test code is usually wrongly-coupled code.

Code lives in `day-4/piece2` (a copy of `piece1`). CI now points there and
the coverage gate went from 70% to **80%**.

## 2. Result

| Scope | Before | After |
|---|---|---|
| **Auth code, lines** | 79.8% | **99.2%** |
| **Auth code, branches** | 69.7% | **98.5%** |
| Whole project, lines | 90.5% | 96.6% |
| Whole project, branches | 77.5% | 94.1% |

Tests: 96 → **150** (87 unit, 19 API, 44 integration). All green.

## 3. The first lesson: the overall number lies

The whole project was **already at 90%** before I wrote a single test.
The auth code, the part the task is about, was **below 80%**.

The quotes and collections code is well tested and pulled the average up.
**Always measure the code you care about, not just the total.**

## 4. How I worked through the gaps

For each uncovered spot I asked one question: **"If someone broke this,
would anyone notice?"**

| Gap | What it was | Decision | Why |
|---|---|---|---|
| `ExceptionHandlingMiddleware` (17.6%) | No test ever caused a 500 | **Test** | Error paths are never clicked by hand. If they break, users see stack traces or wrong responses |
| Startup config checks (10 half-covered branches) | Missing/weak JWT key, missing issuer, audience, Entra settings | **Refactor, then test** | They were buried inside DI registration. Testing them meant booting the whole app |
| Scheme selector `catch` blocks (4) | Never reached | **Probe, then delete 3** | A probe test proved they could never run |
| `RefreshTokenService.RevokeAsync` | Logout twice / unknown token | **Test** | Logout must stay harmless and must not rewrite the audit time |
| `QuoteOwnerAuthorizationHandler` (1 branch) | Blank user ID vs blank owner | **Test** | Security: "blank equals blank" must never mean "owner" |
| `DevelopmentUserSeeder` (0%) | Only runs in Development | **Test** | Real logic: hashing, run-twice safety, missing secret |
| `RefreshTokenService` lines 88-89 | Two requests reuse a token at the same instant | **Left uncovered** | Only a race can reach it. A flaky test is worse than no test |
| `RefreshToken.Id` getter | Plain property | **Left uncovered** | A test would check nothing useful |

## 5. What I learned (practical points)

### Finding a real bug

1.  **The first middleware test failed, and the code was wrong, not the test.**
    The middleware set `Content-Type: application/problem+json`, then called
    `WriteAsJsonAsync`, which **silently replaced it with `application/json`**.
    Every 500 response had the wrong content type.
2.  **Fix:** pass the content type into the write call itself:
    ```csharp
    await context.Response.WriteAsJsonAsync(problem, options: null,
        contentType: "application/problem+json", cancellationToken: ...);
    ```
3.  **Error paths need tests most.** Nobody tests them by clicking around,
    and they only run when something has already gone wrong.

### Fixing hard-to-test code (the architecture lesson)

1.  **Symptom:** to test "the app refuses a 31-byte key" I'd have had to
    start the whole web host with bad config.
2.  **Cause:** validation was mixed into `AddJwtAuthentication` (DI wiring).
    Two jobs in one method.
3.  **Fix:** moved the checks into `AuthOptionsValidator`, a static class with
    plain methods: `ValidateJwt(options)` and `ValidateEntra(options)`.
    Now each rule is a one-line unit test.
4.  **Same idea for the scheme selector:** it took `HttpContext` but only
    used one header. Now `AuthSchemeSelector.Select(header, issuer)` takes a
    string. **Ask for what you need, not the whole object.**
5.  Behaviour didn't change. Same checks, same error messages, same routing.

### Deleting dead code (with evidence)

1.  Four `catch` blocks: `ArgumentException`, `FormatException`,
    `JsonException`, `SecurityTokenException`.
2.  I wrote a **throwaway probe test** that fed 12 kinds of broken tokens to
    the JWT library and printed the exception types.
3.  Result: once `CanReadToken` passes, the library **only ever throws
    `ArgumentException`**. Even its own `SecurityTokenMalformedException`
    inherits from `ArgumentException`.
4.  So the other three catches could never run. **Deleted**, with a comment
    explaining why, so nobody adds them back.
5.  **Don't guess that code is dead. Prove it, then delete it.**

### Writing tests that mean something

1.  **Test boundaries:** a key of 31 bytes (one short), not just an empty key.
2.  **Test what would hurt:** "the error body doesn't contain the password
    from the exception message" is better than "status is 500".
3.  **Unit test the logic, integration test the wiring.** The middleware has
    unit tests for its behaviour, plus **one** integration test proving the
    real app actually runs it. If someone removes `UseMiddleware`, only that
    integration test catches it.
4.  **Swap one piece, keep the rest real:** a `FailingQuoteRepository` that
    throws like a lost DB connection, injected through the test factory.
5.  **Don't chase 100%.** Two lines stay uncovered on purpose, with a reason.

### Practical gotchas

1.  **Namespace clash:** I named a test folder `Options`, which created the
    namespace `Quotes.Tests.Unit.Options`. That hid
    `Microsoft.Extensions.Options.Options` from older tests (`Options.Create`
    stopped compiling). Renamed it to `Configuration`.
2.  **`DefaultHttpContext.Response.HasStarted` is always `false`.** To test
    "response already started", replace the `IHttpResponseFeature` with one
    that returns `true`.
3.  **`TestResults` has duplicate coverage files** (one per test project plus
    copies). ReportGenerator merges them correctly; don't add them up by hand.

## 6. What would break this?

| If someone... | What happens | What catches it |
|---|---|---|
| Removes `app.UseMiddleware<ExceptionHandlingMiddleware>()` | Errors return raw 500s, maybe with details | `ErrorHandlingTests` (integration) |
| Moves the middleware after `UseAuthentication`/endpoints | Some errors skip the handler | `ErrorHandlingTests` |
| Goes back to setting `Response.ContentType` before `WriteAsJsonAsync` | 500s return `application/json` again | Middleware unit test + integration test |
| Adds `exception.Message` to the error response | Secrets leak to clients | `..._DoesNotLeakExceptionDetails` |
| Lowers the key minimum below 32 bytes | Weak HS256 keys accepted | `ValidateJwt_WhenKeyIsOneByteShortOfMinimum_Throws` |
| Changes the issuer comparison to case-insensitive or trimmed | Look-alike issuers routed to the internal scheme | `AuthSchemeSelectorTests` theory cases |
| Removes the "blank ID" guard in the owner handler | Blank user could "own" blank-owner quotes | `Handle_WhenUserIdAndOwnerAreBothBlank_DoesNotSucceed` |
| Removes the `RevokedAt is not null` check in `RevokeAsync` | Second logout rewrites the revocation time | `Logout_Twice_...KeepsOriginalRevocationTime` |
| Makes the seeder store the raw password | Plain-text password in the DB | `SeedAsync_OnEmptyDatabase_CreatesUserWithHashedPassword` |
| Removes the "user exists" check in the seeder | Duplicate dev users on every restart | `SeedAsync_RunTwice_CreatesOnlyOneUser` |
| Adds a fallback dev password | Missing secret silently ignored | `SeedAsync_WhenPasswordIsNotConfigured_...` |
| Adds code to auth without tests | Coverage drops; below 80% CI fails | CI coverage gate |
| Updates the JWT library to throw a new exception type | Scheme selector could crash on bad tokens | `..._ThatLooksLikeJwtButCannotBeParsed_...` tests |
| Renames a test folder to `Options` again | Old tests stop compiling | The build |

## 7. How to check it yourself

```powershell
cd c:\Thinkschool\day-4\piece2
dotnet test --collect:"XPlat Code Coverage"
```

Then open the CI run's summary page for the merged coverage table, or
download the `coverage-report` artifact and open `index.html`.

## 8. Exercise answer: the branch that surprised me most

The most surprising gap was `ExceptionHandlingMiddleware`, at 17.6%
coverage: no test had ever triggered a 500. My first test for it failed.
The middleware set `Content-Type: application/problem+json`, but
`WriteAsJsonAsync` silently replaced it with `application/json`, so every
error response had the wrong content type. Coverage was 90% overall, but
that number hid a bug in the one path that only runs when something has
already gone wrong. I learned that error paths need tests most, because
nobody exercises them by hand, and that a coverage gap is a question to
investigate, not a number to fill.

## 9. Quick questions to test myself

-   **Why not just test the whole project number?** It was 90% while the
    auth code was below 80%. Averages hide weak spots.
-   **When do I delete code instead of testing it?** When I can prove it can
    never run (probe test, then delete with a comment).
-   **What does "hard to test" usually mean?** One method doing two jobs, or
    taking a big object (`HttpContext`) when it needs one value.
-   **Why one integration test for the middleware if unit tests cover it?**
    Unit tests prove what it does; the integration test proves the app uses it.
-   **Why leave lines 88-89 uncovered?** Only a real race reaches them; a
    timing-based test would be flaky.
