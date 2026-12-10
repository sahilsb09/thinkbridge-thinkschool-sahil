# Task 7 – Refresh Token Rotation & Reuse Detection
## Learning and Revision Notes

### 1. Problem Statement

Implement a secure refresh-token authentication system in the Quotes API.

Requirements:
- Access token expires in **15 minutes**.
- Refresh token expires in **7 days**.
- Refresh tokens are stored server-side as hashes.
- Every successful refresh generates a new refresh token.
- Previous refresh tokens become invalid.
- Reusing an old refresh token triggers reuse detection.
- All active tokens in the same token family must be revoked.
- Logout revokes the refresh token.

---

### 2. Access Token vs Refresh Token

| Access Token | Refresh Token |
|---|---|
| Used to access protected APIs | Used to obtain a new access token |
| Expires in 15 minutes | Expires in 7 days |
| JWT format | Random secure string |
| Validated using JWT signature and claims | Validated using database |
| Not stored in our database | Stored as SHA-256 hash |

**Remember:** Access tokens provide API access. Refresh tokens maintain the user's login session.

### 3. What is Refresh Token Rotation?

Refresh token rotation means issuing a new refresh token every time the existing token is successfully used.

Example:

```text
Login
  |
  v
Refresh Token A
  |
  | Refresh request
  v
Refresh Token A revoked
  |
  v
Refresh Token B issued
  |
  | Next refresh request
  v
Refresh Token B revoked
  |
  v
Refresh Token C issued
```

Only the latest active refresh token should be usable.

### 4. Database Design

We created a `RefreshTokens` table.

| Column | Purpose |
|---|---|
| Id | Primary key |
| Token | SHA-256 hash of refresh token |
| UserId | Owner of the token |
| FamilyId | Groups tokens from one login session |
| ExpiresAt | Expiration timestamp |
| RevokedAt | When token was revoked |
| ReplacedByToken | Hash of the replacement token |

**Why FamilyId?**

Imagine a user logs in and receives Token A.

After rotation:

- Token A is revoked.
- Token B is issued.
- Both tokens belong to the same family.

If someone reuses Token A, the server can identify the family and revoke all its active tokens.

A family represents one login session, not necessarily every session belonging to that user.

### 5. Why Store a Hash Instead of the Raw Token?

We generate a secure random token:

```csharp
var rawToken = Base64UrlEncoder.Encode(
    RandomNumberGenerator.GetBytes(64));
```

Then calculate its SHA-256 hash:

```csharp
var hash = SHA256.HashData(
    Encoding.UTF8.GetBytes(rawToken));

var tokenHash = Convert.ToHexString(hash);
```

The database stores `tokenHash`, not `rawToken`.

**Why?**

If the database is compromised, an attacker should not immediately obtain usable refresh tokens.

The raw token is returned to the client only when it is issued.

### 6. Refresh Token Lifecycle

#### Step 1: Login

1. Find the user by email.
2. Verify the password using BCrypt.
3. Generate an access token.
4. Generate a new FamilyId.
5. Generate a refresh token.
6. Store its hash in the database.
7. Return both tokens.

#### Step 2: Refresh

1. Client sends its refresh token.
2. Server hashes the received token.
3. Server searches for the matching database record.
4. Check whether the token exists.
5. Check whether it is expired.
6. Check whether it has already been revoked.
7. If valid, revoke the old token.
8. Generate a replacement token.
9. Store its hash with the same FamilyId.
10. Return the new access and refresh tokens.

#### Step 3: Reuse Detection

Suppose the original token was already rotated:

```text
Token A -> Token B -> Token C
```

Someone sends Token A again.

The server discovers:

- Token A exists.
- Token A is revoked.
- Token A has a ReplacedByToken value.

This indicates possible token theft.

The server revokes all active tokens with the same FamilyId.

```text
Token A: Revoked
Token B: Revoked
Token C: Revoked
```

The user must authenticate again.

#### Step 4: Logout

1. Client sends its refresh token.
2. Server hashes it.
3. Server finds the corresponding record.
4. Server sets RevokedAt.
5. The refresh token can no longer be used.

---

### 7. Important Code Components

**RefreshToken.cs**

Represents a refresh-token database record.

**RefreshTokenService.cs**

Contains the main business logic:

- `GenerateRawToken()` – generates a secure random token.
- `HashToken()` – hashes the token using SHA-256.
- `CreateAsync()` – creates and stores a refresh token.
- `RotateAsync()` – validates and rotates a refresh token, including reuse detection.
- `RevokeAsync()` – revokes a refresh token.

**TokenService.cs**

Responsible for generating JWT access tokens.

**RefreshTokenRequest.cs**

Receives the refresh token from the request body.

**AuthEndpointExtensions.cs**

Defines the authentication endpoints:

- `POST /api/auth/login`
- `POST /api/auth/refresh`
- `POST /api/auth/logout`

**AppDbContext.cs**

Defines the database configuration, indexes, and relationship between users and refresh tokens.

### 8. Why Use Database Transactions?

Token rotation requires multiple database changes:

1. Revoke the old token.
2. Store the replacement token.
3. Link the old token to its replacement.

These operations should succeed or fail together.

We used a Serializable transaction:

```csharp
await using var transaction =
    await _dbContext.Database.BeginTransactionAsync(
        IsolationLevel.Serializable,
        cancellationToken);
```

After saving:

```csharp
await _dbContext.SaveChangesAsync(cancellationToken);
await transaction.CommitAsync(cancellationToken);
```

**Important:** Transactions help maintain consistency, but they do not automatically solve every concurrency problem. Production systems need appropriate database-level concurrency protection and atomic updates.

### 9. Testing Performed

| Test | Expected result | Actual result |
|---|---|---|
| Login | Both tokens returned | Passed |
| Access token lifetime | 900 seconds | Passed |
| First refresh | New token pair returned | Passed |
| Old token reuse | HTTP 401 | Passed |
| New token after family revocation | HTTP 401 | Passed |
| Logout | HTTP 204 | Passed |
| Refresh after logout | HTTP 401 | Passed |

**Most important test:**

```text
Login -> Token A
Refresh Token A -> Token B
Reuse Token A -> HTTP 401
Use Token B -> HTTP 401
```

This proves that reuse detection revokes the entire token family.

### 10. What Could Break This Implementation?

1. **Concurrent refresh requests:** Two requests may try to rotate the same token simultaneously.
2. **Database failure:** Saving the replacement token or revocation may fail.
3. **Raw token leakage:** Logging or exposing raw refresh tokens could allow session hijacking.
4. **Incorrect family revocation:** Revoking only the reused token would leave other active tokens usable.
5. **Weak JWT signing key:** Attackers could potentially forge access tokens.
6. **Access-token limitation:** Revoking a refresh-token family does not immediately invalidate existing JWT access tokens. They remain valid until expiry unless additional revocation mechanisms are implemented.

### 11. Interview Questions

**Q1. What is refresh token rotation?**

It is a security mechanism where every successful refresh generates a new refresh token and invalidates the previous one.

**Q2. Why do we store refresh tokens as hashes?**

To prevent attackers from directly using refresh tokens if the database is compromised.

**Q3. What is token reuse detection?**

It detects an attempt to use a refresh token that has already been rotated and revoked.

**Q4. What is a token family?**

A group of refresh tokens originating from the same login session, connected through rotation.

**Q5. Why revoke the entire family?**

Because reuse of an old token may indicate that someone has stolen the token chain. Revoking all active tokens in that family prevents continued session use.

**Q6. Why use SHA-256 instead of BCrypt for refresh tokens?**

Refresh tokens are high-entropy random values. SHA-256 is fast and suitable for deterministic lookup. Passwords are human-chosen and require a deliberately slow password-hashing algorithm such as BCrypt.

**Q7. Does logout invalidate an existing access token?**

Not immediately in this implementation. The access token remains valid until its expiration unless a denylist or another revocation mechanism is implemented.

**Q8. Why use a database transaction during rotation?**

To ensure the old token's revocation and new token's creation happen consistently.

### 12. Important Commands to Remember

```powershell
# Build project
dotnet build

# Run API
dotnet run

# List migrations
dotnet ef migrations list

# Check database context
dotnet ef dbcontext info

# Check Git status
git status

# Review latest commit
git log -1 --oneline
```

---

### 13. My Key Learnings

- I learned how refresh-token rotation works.
- I understood secure random token generation and SHA-256 hashing.
- I learned how to store and manage refresh tokens using Entity Framework Core.
- I implemented token-family tracking using GUIDs.
- I understood how reuse detection can identify suspicious session activity.
- I learned why database transactions matter during token rotation.
- I tested successful refresh, token reuse, family revocation, and logout.
- I understood the difference between revoking refresh tokens and revoking already-issued JWT access tokens.

### Final Revision Summary

Remember this sequence:

**Generate → Hash → Store → Validate → Rotate → Revoke → Detect Reuse → Revoke Family**

The main lesson: Refresh-token rotation is not simply about issuing new tokens. It is about maintaining secure sessions and detecting suspicious reuse.