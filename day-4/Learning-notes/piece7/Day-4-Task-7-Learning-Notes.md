# Day 4 -- Task 7: Configuration done right

## 1. What was the goal?

Every app reads settings: token lifetimes, issuer names, page limits,
connection strings. This task was about reading them **the proper .NET way**:

-   Know **where settings come from** and **which source wins**.
-   Use **typed classes** (`JwtOptions`) instead of raw strings like
    `configuration["Jwt:Key"]`.
-   Pick the right injection type: **`IOptions`**, **`IOptionsSnapshot`** or
    **`IOptionsMonitor`**.
-   **Secrets never in `appsettings.json`.**

Exercise: paste the `JwtOptions` class, the appsettings section, the DI
registration, and how it is injected into a service (section 13).

Code: `day-4/piece6`. CI now tests `piece6`.

## 2. Key terms, simply

| Term | Meaning |
|---|---|
| **Configuration source** | One place settings are read from: a JSON file, user secrets, environment variables, Key Vault, the command line |
| **Section** | A group of keys, e.g. everything under `"Jwt"` |
| **Options class** | A C# class (here a `record`) whose properties match a section's keys |
| **Binding** | Copying values from a section into an options object, converting `"00:15:00"` to a `TimeSpan` on the way |
| **`IOptions<T>`** | Gives the options object; built once, never changes |
| **`IOptionsSnapshot<T>`** | Built once **per request**; picks up file changes on the next request |
| **`IOptionsMonitor<T>`** | Always the latest value (`CurrentValue`) plus an `OnChange` event |
| **`IValidateOptions<T>`** | A class with the rules for one section |
| **`ValidateOnStart()`** | Run those rules when the app starts, not on first use |
| **User secrets** | A JSON file in my user profile, outside the repo, used only in Development |
| **Key Vault reference** | In App Service, an app setting whose value is `@Microsoft.KeyVault(SecretUri=...)`; Azure fills in the secret |
| **Captive dependency** | A long-lived service (singleton) holding on to a short-lived one (scoped). A bug, see section 6 |

## 3. Where settings come from (the last source wins)

```
appsettings.json                 defaults, committed to git
appsettings.{Environment}.json   e.g. Development overrides
User secrets                     Development only, outside the repo
Environment variables            Jwt__AccessTokenLifetime=00:05:00
Command-line arguments           --Jwt:AccessTokenLifetime=00:05:00
Key Vault                        added last in my Program.cs, so it beats everything
```

-   A later source only overrides the **keys it contains**. If
    `appsettings.Development.json` sets just `AccessTokenLifetime`, the
    `Issuer` from `appsettings.json` stays.
-   In environment variables, **`__` (double underscore) means `:`**, because
    `:` is not allowed in variable names on every OS.
-   In Azure App Service, **app settings are environment variables**. That is
    how production overrides `appsettings.json` without changing the file.

My test `ConfigurationPrecedenceTests` builds the sources in this order and
checks all three rules.

## 4. Before and after

| Before (piece5) | After (piece6) | Why it matters |
|---|---|---|
| `JwtOptions` was a class with `get; set;` | A `record` with `init` | Nothing can change config at runtime by accident |
| `int AccessTokenMinutes = -1` | `TimeSpan AccessTokenLifetime` (`"00:15:00"`) | The unit is part of the type; no magic `-1` |
| Refresh token lifetime hard-coded (7 days) | `Jwt:RefreshTokenLifetime` (`"7.00:00:00"`) | Changeable without a code change |
| Page limit `100` hard-coded in the endpoint | `Paging:MaxPageSize` | Changeable live (section 6) |
| `SeedUser:Password` read as a raw string | `SeedUserOptions` | Typed like everything else |
| `Jwt` section read **twice**: `Configure<JwtOptions>` and `GetSection().Get<JwtOptions>()` in the auth setup | Read **once**; the auth setup gets it through `IOptions<JwtOptions>` | Two copies can drift apart |
| Validation was a method I had to remember to call | `IValidateOptions<T>` + `ValidateOnStart()` | The options system runs it for me |
| SQL password in `appsettings.Development.json` | User secrets | Secrets never in appsettings |
| Key named `Jwt:Key` | `Jwt:SigningKey` | Clearer, and the name the task uses |

## 5. The setup

### The options record

```csharp
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";

    public string SigningKey { get; init; } = string.Empty;   // a secret: never in appsettings

    public string Issuer
    {
        get;
        init => field = value?.Trim() ?? string.Empty;          // C# 14 `field`
    } = string.Empty;

    public string Audience { get; init => field = value?.Trim() ?? string.Empty; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; init; }
    public TimeSpan RefreshTokenLifetime { get; init; }

    public byte[] GetSigningKeyBytes() => Convert.FromBase64String(SigningKey);
}
```

### The appsettings section (no secret in it)

```json
"Jwt": {
  "Issuer": "QuotesApi",
  "Audience": "QuotesApiClient",
  "AccessTokenLifetime": "00:15:00",
  "RefreshTokenLifetime": "7.00:00:00"
},
"Paging": {
  "MaxPageSize": 100
}
```

`TimeSpan` format: `"hh:mm:ss"`, or `"d.hh:mm:ss"` with days.
`"7.00:00:00"` is 7 days. `"00:07:00"` is 7 **minutes** (an easy typo, which
my validator catches; see section 7).

### The registration

```csharp
services.AddOptions<JwtOptions>()
    .Bind(configuration.GetSection(JwtOptions.SectionName))
    .ValidateOnStart();
services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

services.AddOptions<PagingOptions>()
    .Bind(configuration.GetSection(PagingOptions.SectionName))
    .ValidateDataAnnotations()        // [Range(1, 1000)] on MaxPageSize
    .ValidateOnStart();
```

The task text shows `services.Configure<JwtOptions>(section)`. That works,
but `AddOptions<T>().Bind(...)` is the same thing plus a place to chain
validation.

All sections are registered in one file:
`QuotesApi/Extensions/OptionsExtensions.cs`.

### The auth setup reads the same options

Before, `AddJwtAuthentication` read the `Jwt` section a second time while
registering services. Now it configures the bearer handler **from DI**:

```csharp
services.AddOptions<JwtBearerOptions>(AuthSchemeSelector.InternalJwtScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
    {
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Value.Issuer,
            ValidAudience = jwt.Value.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(jwt.Value.GetSigningKeyBytes()),
            ...
        };
    });
```

`.Configure<TDep>(...)` means "when you build these options, give me
`TDep` from DI". One source, one set of validation rules.

## 6. IOptions vs IOptionsSnapshot vs IOptionsMonitor

| Interface | Reads config | Where I use it | Why there |
|---|---|---|---|
| **`IOptions<JwtOptions>`** | Once, never again | JWT **validation** (issuer, audience, signing key) | Changing the key must need a restart, otherwise tokens are checked against a different key than the one that signed them |
| **`IOptionsSnapshot<PagingOptions>`** | Once **per request** | Quotes endpoint: `MaxPageSize` | Can be tuned live; one request sees one consistent value |
| **`IOptionsSnapshot<JwtOptions>`** | Once per request | `RefreshTokenService` (scoped) | Scoped service, so snapshot is allowed |
| **`IOptionsMonitor<JwtOptions>`** | Always current, plus `OnChange` | `TokenService`, now a **singleton** | A singleton lives forever; the monitor is the only way it sees changes |

### What each one sees after `appsettings.json` is edited

My `OptionsLifetimeTests` prove this:

-   `IOptions`: still the **old** value, until restart.
-   `IOptionsSnapshot`: the request **already running** keeps the old value;
    the **next** request gets the new one.
-   `IOptionsMonitor`: `CurrentValue` is the **new** value, and `OnChange`
    fires.

### The captive dependency trap

`IOptionsSnapshot` is **scoped** (one per request). A **singleton** that
takes it would keep the **first** request's snapshot forever, which silently
defeats the point. With scope validation on (it is on in Development), DI
refuses:

```
Cannot consume scoped service 'IOptionsSnapshot<...>' from singleton '...'
```

Rule: **singleton → `IOptionsMonitor`**. **scoped/transient →
`IOptionsSnapshot` is fine.**

### Proven on the real app

With the API running, I changed `"MaxPageSize": 100` to `5` in
`appsettings.json` and saved the file. **No restart.** The next request
with `size=6` got:

```
400  "Size must be between 1 and 5."
```

After putting 100 back, `size=6` was allowed again.

## 7. Validation

### What `JwtOptionsValidator` checks

-   `SigningKey` is present, is Base64, and decodes to **at least 32 bytes**
    (HS256 needs 256 bits).
-   `Issuer` and `Audience` are not blank.
-   Both lifetimes are greater than zero.
-   `RefreshTokenLifetime` is **longer** than `AccessTokenLifetime`. That
    catches `"00:07:00"` (7 minutes) typed for 7 days.

It reports **every** failure at once. One startup error listing five problems
is faster to fix than five restarts.

The missing-key message says how to fix it:

```
Jwt:SigningKey is required. Set it with
'dotnet user-secrets set Jwt:SigningKey <base64-key>' locally, or in Key Vault in Azure.
```

### Two ways to write rules

| Way | Used for | Example |
|---|---|---|
| `IValidateOptions<T>` class | Rules that need code | Key length, lifetime comparison |
| Data annotations + `ValidateDataAnnotations()` | Simple rules | `[Range(1, 1000)] int MaxPageSize` |

### When the rules run

1.  **At startup**, because of `ValidateOnStart()`. I also call this right
    after `builder.Build()`:

    ```csharp
    app.Services.GetRequiredService<IStartupValidator>().Validate();
    ```

    Without it, the checks only run inside `app.Run()`, **after** my database
    migrations. A missing signing key should stop the app **before** it
    touches the database.

2.  **Every time the options are rebuilt** after a config change. A bad edit
    to `appsettings.json` while the app runs is **not** silently accepted:
    the reload reports the error, reads keep failing until the file is
    fixed, and fixing it recovers **without a restart** (tested in
    `InvalidValueAfterReload_IsNotSilentlyAccepted`).

## 8. Secrets

| Where | How |
|---|---|
| `appsettings*.json` | **Never.** Committed to git, so anyone with the repo has them |
| Local dev | **User secrets**: `dotnet user-secrets set "Jwt:SigningKey" "..."` |
| Azure | **Key Vault**, either as a configuration source (Task 6) or a **Key Vault reference** in an App Service setting |

### My user secrets for piece6

```powershell
cd c:\Thinkschool\day-4\piece6\QuotesApi
dotnet user-secrets set "ConnectionStrings:QuotesDb" "Server=localhost,1433;Database=QuotesDb;User Id=sa;Password=Local_Dev_Only_Pa55;TrustServerCertificate=True"
dotnet user-secrets set "Jwt:SigningKey" "<a real Base64 key of 32+ bytes>"
dotnet user-secrets set "SeedUser:Password" "<dev password>"
dotnet user-secrets list
```

-   They are stored at
    `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json`, outside
    the repo.
-   **Not encrypted.** They keep secrets out of git, but they're not a vault.
-   Only loaded when the environment is **Development**.
-   Every piece I copied shares the same `UserSecretsId`, so they share one
    secrets file. Older pieces still use `Jwt:Key`; I kept it.

### Mistake I made

I first set `Jwt:SigningKey` to the **placeholder text** from the
instructions (`<your existing Jwt:Key value...>`). The validator would have
stopped the app with "must be a valid Base64-encoded signing key". It was
fixed by copying the real `Jwt:Key` value. Lesson: `<...>` in instructions
means "replace this".

### Generating a signing key

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

### Why `docker-compose.yml` still has a password

Docker needs it to create the local SQL container. It only protects a
throwaway container on my laptop. The **API** no longer reads it from any
committed file; it gets the matching connection string from user secrets.

## 9. C# 14 features used

### Extension blocks

```csharp
public static class OptionsExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddQuotesOptions(IConfiguration configuration) { ... }
    }
}
```

The receiver (`services`) is declared once for every member inside, instead
of `this IServiceCollection services` on each method. It's called exactly
like before: `builder.Services.AddQuotesOptions(builder.Configuration)`.

### The `field` keyword

```csharp
public string Issuer { get; init => field = value?.Trim() ?? string.Empty; } = string.Empty;
```

`field` is the compiler-made backing field. I can add logic to a setter
without writing `private string _issuer;`. Here it trims stray spaces: an
environment variable `Jwt__Issuer="QuotesApi "` would otherwise produce an
issuer no token matches.

## 10. Problems found along the way

### A test that only passed by luck (it broke the Task 6 PR)

`WithAzureMonitor_EachSqlQueryIsRecordedOnce` passed locally, then failed
in CI and in piece6 with **0 SQL spans**.

-   **Cause:** Azure Monitor **samples traces by default** (rate-limited to
    a few traces per second). Startup's migration queries used up the
    budget, so the login trace was dropped.
-   **How I found it:** dumped every captured span. There was only one, with
    a `microsoft.sample_rate` tag.
-   **Fix (in the test only):** `TracesPerSecond = null; SamplingRatio = 1.0F;`
-   **Lesson:** a test that depends on timing will eventually fail on a
    slower machine. In production, sampling is normal and saves cost; just
    remember that **not every request will have a trace in App Insights**.

### Test cleanup after a failed start

The "bad config stops startup" tests crashed in `QuotesApiFactory`'s
cleanup: it tried to delete a database, which restarted the broken app.
Now the factory records whether the app actually started and skips the
cleanup if it didn't.

### JSON property names

My test looked for `expiresIn`; the login response uses `expires_in`
(`[JsonPropertyName]`). Read the contract, don't guess it.

## 11. Tests added (186 total, was 166)

| Test file | What it proves |
|---|---|
| `JwtOptionsValidatorTests` | Each rule from section 7, all failures reported together, `field` trimming |
| `EntraOptionsValidatorTests` | TenantId/ClientId required, authority URL |
| `OptionsLifetimeTests` | IOptions vs Snapshot vs Monitor after a change; singleton + snapshot is rejected; an invalid reload is rejected and recovers |
| `ConfigurationPrecedenceTests` | `"00:15:00"` → TimeSpan; environment file overrides only its keys; environment variable beats both; `__` = `:` |
| `TokenServiceTests` (+1) | A singleton `TokenService` uses a new lifetime after a change, without a new instance |
| `ConfigurationTests` (integration, real `Program`) | Real appsettings binds; a higher source overrides (`expires_in` = 120); 4 kinds of bad config stop startup; `MaxPageSize` from config; Token = singleton, Refresh = scoped |

Coverage: **96.7%** line. Every options class and validator: 100%.

## 12. Checked with the real app

API in Development, all secrets from user secrets, nothing secret in
appsettings:

| Check | Result |
|---|---|
| Start with the secrets | Starts; validation passes |
| Login | 200, `expires_in: 900` (`"00:15:00"` = 15 min) |
| `size=100` / `size=101` | 200 / 400 "between 1 and 100" |
| `MaxPageSize` → 5 while running | Next request: 400 "between 1 and 5" |
| Put 100 back | `size=6` → 200 again |

## 13. Exercise answer

**JwtOptions class:** section 5 (`QuotesApi/Options/JwtOptions.cs`).

**appsettings section:**

```json
"Jwt": {
  "Issuer": "QuotesApi",
  "Audience": "QuotesApiClient",
  "AccessTokenLifetime": "00:15:00",
  "RefreshTokenLifetime": "7.00:00:00"
}
```

`Jwt:SigningKey` is not here: user secrets locally, Key Vault in Azure.

**DI registration:**

```csharp
services.AddOptions<JwtOptions>()
    .Bind(configuration.GetSection(JwtOptions.SectionName))
    .ValidateOnStart();
services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
services.AddSingleton<ITokenService, TokenService>();
```

**Injection in a service:**

```csharp
public sealed class TokenService : ITokenService, IDisposable
{
    private readonly IOptionsMonitor<JwtOptions> _jwtOptions;

    public TokenService(IOptionsMonitor<JwtOptions> jwtOptions, IClock clock,
                        ILogger<TokenService> logger)
    {
        _jwtOptions = jwtOptions;
        _changeSubscription = jwtOptions.OnChange(changed =>
            logger.LogInformation(
                "Jwt options reloaded; access token lifetime is now {AccessTokenLifetime}",
                changed.AccessTokenLifetime));
    }

    public (string AccessToken, int ExpiresIn) GenerateAccessToken(User user)
    {
        var jwt = _jwtOptions.CurrentValue;            // latest config, read once per call
        var expiresAt = now.Add(jwt.AccessTokenLifetime);
        ...
    }
}
```

Why `IOptionsMonitor`: `TokenService` is a singleton, and a singleton can't
take the scoped `IOptionsSnapshot`.

## 14. What would break this?

| If someone... | What happens | Caught by |
|---|---|---|
| Puts `"SigningKey"` back into `appsettings.json` | Secret committed to git | Code review; my check: `grep SigningKey appsettings*.json` |
| Removes `ValidateOnStart()` | Bad config only fails on the first request that needs it | `InvalidConfiguration_StopsTheAppAtStartup` |
| Types `"00:07:00"` for a 7-day refresh lifetime | Refresh tokens expire before access tokens | `Validate_WhenRefreshTokenOutlivesNothing_Fails` |
| Injects `IOptionsSnapshot` into a singleton | Stuck on the first request's value forever | DI refuses in Development; `IOptionsSnapshot_InjectedIntoASingleton_IsRejected` |
| Makes `TokenService` take `IOptions` | Lifetime changes ignored until restart | `GenerateAccessToken_AfterConfigurationChange_...` |
| Lets JWT validation follow `IOptionsMonitor` | Key changed live, tokens signed and validated with different keys | Design decision (comment in `AuthenticationExtensions`) |
| Reads `GetSection("Jwt").Get<JwtOptions>()` somewhere again | A second copy that skips validation | Code review |
| Hard-codes 100 in the endpoint again | `MaxPageSize` ignored | `MaxPageSize_ComesFromConfiguration` |
| Renames a key in appsettings but not the record | Property binds to its default (empty / zero) | The validator fails at startup |
| Sets a Key Vault secret with the same name | Overrides even environment variables | Expected: Key Vault is added last |

## 15. Quick questions to test myself

1.  List the sources in order. Which one wins?
2.  How do I write `Jwt:AccessTokenLifetime` as an environment variable?
3.  Why `TimeSpan` instead of `int AccessTokenMinutes`?
4.  `TokenService` is a singleton. Which options interface must it use, and
    why not `IOptionsSnapshot`?
5.  I edit `appsettings.json` while the app runs. What does a request that
    already started see? The next one?
6.  Why does token **validation** use `IOptions` and not `IOptionsMonitor`?
7.  What does `ValidateOnStart()` add, and why do I also call
    `IStartupValidator.Validate()` after `Build()`?
8.  Where does `Jwt:SigningKey` live locally? In Azure?
9.  What is a Key Vault reference in App Service?
10. What do the C# 14 `extension` block and `field` keyword do here?
11. Why did the Azure Monitor SQL test pass locally but fail in CI?
