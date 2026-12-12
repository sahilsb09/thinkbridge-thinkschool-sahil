# Day 2 — Implement JWT auth (own issuer): resubmission

This addresses each point in the mentor note.

| Mentor point | Resolution |
|---|---|
| No `Jwt:Key` in config, app crashes | A development-only `Jwt:Key` (and seed-user password) is now in `QuotesApi/appsettings.Development.json`. A fresh clone starts and logs in with no extra setup. See section 1. |
| `TokenService.cs` not in the repo | It is in the repo at [`piece6/QuotesApi/Services/TokenService.cs`](QuotesApi/Services/TokenService.cs) (added in commit `ceb8945`). Full code in section 2. |
| curl tests don't show the login request or real tokens | Section 3 shows the exact login command and the full response, including the real `access_token`. |
| Need the full `POST /api/quotes` curl with the real token | Section 4 uses the exact token from section 3, plus the negative cases. |

All output below was captured on 2026-12-10 against a **fresh SQLite database
with user secrets disabled**, so the app ran using only the configuration
committed in this repo.

---

## 1. Configuration

### `QuotesApi/appsettings.json`

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "ConnectionStrings": {
    "QuotesDb": "Data Source=quotes.db"
  },
  "AllowedHosts": "*",
  "Jwt": {
    "Issuer": "QuotesApi",
    "Audience": "QuotesApiClient",
    "AccessTokenMinutes": 15
  }
}
```

### `QuotesApi/appsettings.Development.json`

```json
{
  // DEVELOPMENT-ONLY values so a fresh clone can start and log in.
  // They are throwaway values: never reuse them outside local development.
  // In any other environment, supply Jwt:Key and SeedUser:Password from
  // user secrets or environment variables (Jwt__Key, SeedUser__Password).
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Jwt": {
    "Key": "O6k+4xo+TccNW5w+rCAal8tQMBnMMD2SFUXfsRM5zIU="
  },
  "SeedUser": {
    "Password": "DevOnly-Passw0rd!"
  }
}
```

In Development, ASP.NET Core merges the two files, so the effective `Jwt`
section is:

| Setting | Value |
|---|---|
| `Jwt:Key` | `O6k+4xo+TccNW5w+rCAal8tQMBnMMD2SFUXfsRM5zIU=` (Base64, 32 random bytes = 256-bit HMAC key) |
| `Jwt:Issuer` | `QuotesApi` |
| `Jwt:Audience` | `QuotesApiClient` |
| `Jwt:AccessTokenMinutes` | `15` |

**Why the key is in `appsettings.Development.json` and not `appsettings.json`:**
`appsettings.json` applies to every environment, so a key there would also be
the production key. The development file only loads when
`ASPNETCORE_ENVIRONMENT=Development`. Outside Development, the real key comes
from user secrets or the `Jwt__Key` environment variable. Both override the
JSON files, so the dev key is never used there. If the key is missing,
`AuthenticationExtensions` fails fast at startup with
`"Jwt:Key configuration is required."` instead of running unsigned.

The same key is used to **sign** tokens (`TokenService`) and to **validate**
them (`AuthenticationExtensions`):

```csharp
// AuthenticationExtensions.AddJwtAuthentication
options.TokenValidationParameters = new TokenValidationParameters
{
    ValidateIssuer = true,
    ValidIssuer = jwtOptions.Issuer,
    ValidateAudience = true,
    ValidAudience = jwtOptions.Audience,
    ValidateLifetime = true,
    ValidateIssuerSigningKey = true,
    IssuerSigningKey = signingKey,
    ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
    ClockSkew = TimeSpan.Zero
};
```

---

## 2. `QuotesApi/Services/TokenService.cs`

```csharp
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Models;
using QuotesApi.Options;

namespace QuotesApi.Services;

public interface ITokenService
{
    (string AccessToken, string RefreshToken, int ExpiresIn)
        GenerateTokens(User user);
}

public sealed class TokenService : ITokenService
{
    private readonly JwtOptions _jwtOptions;

    public TokenService(IOptions<JwtOptions> jwtOptions)
    {
        _jwtOptions = jwtOptions.Value;
    }

    public (string AccessToken, string RefreshToken, int ExpiresIn)
        GenerateTokens(User user)
    {
        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(_jwtOptions.AccessTokenMinutes);
        var signingKey = new SymmetricSecurityKey(
            Convert.FromBase64String(_jwtOptions.Key));
        var signingCredentials = new SigningCredentials(
            signingKey,
            SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email)
        };

        var jwt = new JwtSecurityToken(
            issuer: _jwtOptions.Issuer,
            audience: _jwtOptions.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: signingCredentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwt);
        var refreshToken = Base64UrlEncoder.Encode(
            RandomNumberGenerator.GetBytes(64));
        var expiresIn = _jwtOptions.AccessTokenMinutes * 60;

        return (accessToken, refreshToken, expiresIn);
    }
}
```

How `GenerateTokens()` works:

- **Signing:** HMAC-SHA256 (`HS256`) with the Base64-decoded `Jwt:Key`.
- **Claims:** `nameidentifier` = the user's database ID, `emailaddress` = the
  user's email. The JWT handler adds `iss`, `aud`, `nbf` and `exp`.
- **Expiry:** `nbf` = now, `exp` = now + `Jwt:AccessTokenMinutes` (15 minutes).
  `expires_in` in the response is the same lifetime in seconds (900).
  Validation uses `ClockSkew = TimeSpan.Zero`, so the token is rejected the
  moment it expires.
- **Refresh token:** 64 bytes from a cryptographically secure random number
  generator, Base64Url-encoded. It is an opaque random value, not a JWT.

Registered in `InfrastructureExtensions`:

```csharp
services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
services.AddScoped<ITokenService, TokenService>();
```

---

## 3. Login request and response (real token)

The development seeder creates `test@example.com` with the password from
`SeedUser:Password`.

```bash
curl -i -X POST http://localhost:5115/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"test@example.com","password":"DevOnly-Passw0rd!"}'
```

Response:

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Thu, 10 Dec 2026 17:05:14 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"access_token":"eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9uYW1laWRlbnRpZmllciI6IjEiLCJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9lbWFpbGFkZHJlc3MiOiJ0ZXN0QGV4YW1wbGUuY29tIiwibmJmIjoxNzk2OTIyMzE1LCJleHAiOjE3OTY5MjMyMTUsImlzcyI6IlF1b3Rlc0FwaSIsImF1ZCI6IlF1b3Rlc0FwaUNsaWVudCJ9.lA2pXLpBLW8KambsD9185SnhDRvqlYo-s16Q8TALOTk","refresh_token":"XW_cqpbtXXPZIo6oVUAz7IUfI-ntjA89DStaAewZIqjwvQhGggc6jmbdV5GbzXB-6WbmU93-9xZ7msxSKUPI3g","expires_in":900}
```

Decoded `access_token`.

Header:

```json
{ "alg": "HS256", "typ": "JWT" }
```

Payload:

```json
{
  "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier": "1",
  "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress": "test@example.com",
  "nbf": 1796922315,
  "exp": 1796923215,
  "iss": "QuotesApi",
  "aud": "QuotesApiClient"
}
```

`exp - nbf = 900` seconds = 15 minutes, matching `expires_in`. The signature
can be checked on jwt.io with the `Jwt:Key` from section 1 (secret is
Base64-encoded). This token expired at 17:20:15 UTC, so to reproduce,
log in again for a fresh one.

Wrong password:

```bash
curl -i -X POST http://localhost:5115/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"test@example.com","password":"wrong"}'
```

```http
HTTP/1.1 401 Unauthorized
Content-Length: 0
```

---

## 4. `POST /api/quotes` with the real token

### With the token from section 3 → `200 OK`

```bash
curl -i -X POST http://localhost:5115/api/quotes \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9uYW1laWRlbnRpZmllciI6IjEiLCJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9lbWFpbGFkZHJlc3MiOiJ0ZXN0QGV4YW1wbGUuY29tIiwibmJmIjoxNzk2OTIyMzE1LCJleHAiOjE3OTY5MjMyMTUsImlzcyI6IlF1b3Rlc0FwaSIsImF1ZCI6IlF1b3Rlc0FwaUNsaWVudCJ9.lA2pXLpBLW8KambsD9185SnhDRvqlYo-s16Q8TALOTk" \
  -d '{"author":"Marcus Aurelius","text":"The happiness of your life depends upon the quality of your thoughts."}'
```

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Thu, 10 Dec 2026 17:05:15 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"id":1,"author":"Marcus Aurelius","text":"The happiness of your life depends upon the quality of your thoughts."}
```

### Without a token → `401 Unauthorized`

```bash
curl -i -X POST http://localhost:5115/api/quotes \
  -H "Content-Type: application/json" \
  -d '{"author":"Marcus Aurelius","text":"The happiness of your life depends upon the quality of your thoughts."}'
```

```http
HTTP/1.1 401 Unauthorized
Content-Length: 0
WWW-Authenticate: Bearer
```

### With the signature altered (last character changed) → `401 Unauthorized`

```bash
curl -i -X POST http://localhost:5115/api/quotes \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9uYW1laWRlbnRpZmllciI6IjEiLCJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9lbWFpbGFkZHJlc3MiOiJ0ZXN0QGV4YW1wbGUuY29tIiwibmJmIjoxNzk2OTIyMzE1LCJleHAiOjE3OTY5MjMyMTUsImlzcyI6IlF1b3Rlc0FwaSIsImF1ZCI6IlF1b3Rlc0FwaUNsaWVudCJ9.lA2pXLpBLW8KambsD9185SnhDRvqlYo-s16Q8TALOTx" \
  -d '{"author":"A","text":"Tampered token test."}'
```

```http
HTTP/1.1 401 Unauthorized
Content-Length: 0
WWW-Authenticate: Bearer error="invalid_token", error_description="The signature key was not found"
```

---

## 5. No token / valid token / expired token

Captured in a second run with the same dev configuration.

**No token → 401**

```bash
curl -i -X POST http://localhost:5115/api/quotes \
  -H "Content-Type: application/json" \
  -d '{"author":"Marcus Aurelius","text":"The happiness of your life depends upon the quality of your thoughts."}'
```

```http
HTTP/1.1 401 Unauthorized
Content-Length: 0
Date: Thu, 10 Dec 2026 17:12:50 GMT
Server: Kestrel
WWW-Authenticate: Bearer
```

**Valid token → 200.** This token came from a fresh login at 17:12:52 UTC
(`expires_in: 900`).

```bash
curl -i -X POST http://localhost:5115/api/quotes \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9uYW1laWRlbnRpZmllciI6IjEiLCJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9lbWFpbGFkZHJlc3MiOiJ0ZXN0QGV4YW1wbGUuY29tIiwibmJmIjoxNzk2OTIyNzcyLCJleHAiOjE3OTY5MjM2NzIsImlzcyI6IlF1b3Rlc0FwaSIsImF1ZCI6IlF1b3Rlc0FwaUNsaWVudCJ9.HaarsbRmj_Fo4JwlP3tJvtx9K3wGYfFOyhAXatGBAHI" \
  -d '{"author":"Marcus Aurelius","text":"The happiness of your life depends upon the quality of your thoughts."}'
```

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
Date: Thu, 10 Dec 2026 17:12:53 GMT
Server: Kestrel
Transfer-Encoding: chunked

{"id":2,"author":"Marcus Aurelius","text":"The happiness of your life depends upon the quality of your thoughts."}
```

**Expired token → 401.** This is the real token from section 3, issued at
17:05:15 UTC with `exp` 17:20:15 UTC. It was sent again at 17:20:24 UTC, after
it expired. It was not edited.

```bash
curl -i -X POST http://localhost:5115/api/quotes \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9uYW1laWRlbnRpZmllciI6IjEiLCJodHRwOi8vc2NoZW1hcy54bWxzb2FwLm9yZy93cy8yMDA1LzA1L2lkZW50aXR5L2NsYWltcy9lbWFpbGFkZHJlc3MiOiJ0ZXN0QGV4YW1wbGUuY29tIiwibmJmIjoxNzk2OTIyMzE1LCJleHAiOjE3OTY5MjMyMTUsImlzcyI6IlF1b3Rlc0FwaSIsImF1ZCI6IlF1b3Rlc0FwaUNsaWVudCJ9.lA2pXLpBLW8KambsD9185SnhDRvqlYo-s16Q8TALOTk" \
  -d '{"author":"Marcus Aurelius","text":"The happiness of your life depends upon the quality of your thoughts."}'
```

```http
HTTP/1.1 401 Unauthorized
Content-Length: 0
Date: Thu, 10 Dec 2026 17:20:24 GMT
Server: Kestrel
WWW-Authenticate: Bearer error="invalid_token", error_description="The token expired at '12/10/2026 17:20:15'"
```

---

## How to reproduce from a fresh clone

```bash
cd piece6/QuotesApi
dotnet run --launch-profile http        # Development, http://localhost:5115
```

Then run the commands in sections 3 and 4. Paste the new `access_token` from
the login response into the `Authorization: Bearer ...` header.
