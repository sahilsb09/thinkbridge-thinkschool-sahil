# Day 3 – ASP.NET Core Authorization
## Learning Notes: Claims, Policies and Custom Authorization

### 1. Authentication vs Authorization

**Authentication** answers: Who are you?

**Authorization** answers: What are you allowed to do?

Example:
- Authentication verifies that Alice is logged in.
- Authorization checks whether Alice has permission to create or delete a quote.

HTTP status codes:
- `200 OK` – Request succeeded.
- `401 Unauthorized` – User is not authenticated.
- `403 Forbidden` – User is authenticated but doesn't have permission.
- `404 Not Found` – Requested resource doesn't exist.

### 2. What is a Claim?

A claim is a piece of information about an authenticated user.

Examples:
- User ID
- Email
- Role
- Permission or scope

In our project, we used:

```csharp
new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())
```

This stores the user's ID in the JWT.

We also used a `scope` claim to represent permission:

```text
scope = quotes.write
```

### 3. What is Policy-Based Authorization?

A policy defines a rule that a user must satisfy to access an endpoint.

We created the `can-edit-quotes` policy in `Program.cs`:

```csharp
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("can-edit-quotes", policy =>
        policy.RequireClaim("scope", "quotes.write"));
});
```

**Understanding:**

- `AddPolicy()` defines an authorization policy.
- `RequireClaim()` checks whether the user has a specific claim.
- `"scope"` is the claim name.
- `"quotes.write"` is the required claim value.

We applied the policy to the POST endpoint:

```csharp
}).RequireAuthorization("can-edit-quotes");
```

Now, the user must be authenticated and possess the required scope.

### 4. What is IAuthorizationRequirement?

`IAuthorizationRequirement` represents a condition that must be satisfied for authorization to succeed.

We created:

**QuoteOwnerRequirement.cs**

```csharp
using Microsoft.AspNetCore.Authorization;

namespace QuotesApi.Authorization;

public sealed class QuoteOwnerRequirement : IAuthorizationRequirement
{
}
```

This requirement represents the rule:

> A user can delete a quote only if they own it.

The requirement defines the condition. It does not implement the checking logic itself.

### 5. What is AuthorizationHandler?

An `AuthorizationHandler` contains the logic to evaluate a requirement.

We created:

**QuoteOwnerAuthorizationHandler.cs**

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using QuotesApi.Models;

namespace QuotesApi.Authorization;

public sealed class QuoteOwnerAuthorizationHandler
    : AuthorizationHandler<QuoteOwnerRequirement, Quote>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        QuoteOwnerRequirement requirement,
        Quote resource)
    {
        var userId = context.User
            .FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!string.IsNullOrWhiteSpace(userId)
            && !string.IsNullOrWhiteSpace(resource.OwnerId)
            && string.Equals(
                userId,
                resource.OwnerId,
                StringComparison.Ordinal))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
```

**Important concepts:**

- `context.User` – Currently authenticated user.
- `resource` – The quote being accessed.
- `resource.OwnerId` – ID of the quote owner.
- `context.Succeed(requirement)` – Marks the requirement as satisfied.
- If the IDs don't match, the requirement remains unsatisfied and authorization fails.

### 6. Dependency Injection Registration

We registered the custom handler in `Program.cs`:

```csharp
builder.Services.AddScoped<
    IAuthorizationHandler,
    QuoteOwnerAuthorizationHandler>();
```

This allows ASP.NET Core's authorization system to resolve the handler through Dependency Injection.

### 7. How We Applied Resource-Based Authorization

In the DELETE endpoint, we first retrieve the quote:

```csharp
var quote = await repository.GetByIdAsync(
    id, cancellationToken);

if (quote is null)
    return Results.NotFound();
```

Then we check ownership:

```csharp
var authorizationResult =
    await authorizationService.AuthorizeAsync(
        httpContext.User,
        quote,
        new QuoteOwnerRequirement());
```

If authorization fails:

```csharp
if (!authorizationResult.Succeeded)
    return Results.Forbid();
```

If authorization succeeds, the application proceeds with deletion.

**Important distinction:**

`.RequireAuthorization()` checks whether the request is authenticated.

`AuthorizeAsync()` checks whether the current user is allowed to access a particular resource.

### 8. OwnerId in the Quote Model

We added:

```csharp
public string OwnerId { get; set; } = string.Empty;
```

We also created and applied an EF Core migration.

When creating a quote, we extract the authenticated user's ID:

```csharp
var userId = httpContext.User
    .FindFirst(ClaimTypes.NameIdentifier)?.Value;
```

Then assign it:

```csharp
var quote = new Quote
{
    Author = request.Author.Trim(),
    Text = request.Text.Trim(),
    OwnerId = userId
};
```

This makes it possible to identify who owns each quote.

### 9. Automated Testing

We created an xUnit test project using ASP.NET Core TestServer.

We implemented:

- `TestAuthHandler.cs` – Simulates authenticated users and claims for tests.
- `FakeQuoteRepository.cs` – Provides in-memory quote storage.
- `QuoteAuthorizationTestHost.cs` – Configures the test server, authentication, authorization and dependencies.
- `QuoteClaimAuthorizationTests.cs` – Tests claim-based authorization.
- `QuoteOwnerAuthorizationTests.cs` – Tests ownership-based authorization.

The test authentication handler uses request headers:

```text
X-Test-User
X-Test-Scope
```

These are test-only headers. They do not replace production JWT authentication.

### 10. Test Results

Command:

```powershell
dotnet test .\day-3\piece2\QuotesApi.Tests\QuotesApi.Tests.csproj
```

All seven tests passed:

| Test scenario | Expected result |
|---|---:|
| POST with required scope | 200 |
| POST without required scope | 403 |
| POST without authentication | 401 |
| Owner deletes own quote | 204 |
| Non-owner deletes quote | 403 |
| Delete nonexistent quote | 404 |
| DELETE without authentication | 401 |

**Final result:**

```text
Test summary:
total: 7
failed: 0
succeeded: 7
skipped: 0

Build succeeded.
```

### 11. Important Things That Could Break Authorization

1. Missing claims in the JWT.
2. Incorrect claim name or claim value.
3. Incorrect `OwnerId` assignment when creating a quote.
4. Missing handler registration in Dependency Injection.
5. Forgetting to apply authorization to an endpoint.
6. Comparing the wrong user ID with the resource owner ID.

Never trust a user ID supplied directly in the request body for ownership. Derive it from the authenticated identity.

### 12. Interview Questions to Practice

**Q1. What is the difference between authentication and authorization?**

Authentication identifies the user. Authorization determines whether the user has permission to perform an operation.

**Q2. What is a claim?**

A claim is a piece of information about an authenticated user, such as their user ID, email or permission.

**Q3. What is policy-based authorization?**

It defines reusable authorization rules that endpoints can require before allowing access.

**Q4. What is IAuthorizationRequirement?**

It represents a condition that must be satisfied for authorization to succeed.

**Q5. What is AuthorizationHandler?**

It contains the logic that evaluates whether an authorization requirement is satisfied.

**Q6. What is resource-based authorization?**

It checks access using a particular resource. For example, checking whether the current user owns the quote they want to delete.

**Q7. What is the difference between 401 and 403?**

401 means the user is not authenticated. 403 means the user is authenticated but does not have permission.

**Q8. Why did we use a fake repository in tests?**

To test endpoint and authorization behaviour without depending on the actual database.

---

## Final Revision

Remember these five things:

1. Authentication identifies the user.
2. Claims contain information about the user.
3. Policies define authorization rules.
4. Requirements describe conditions; handlers evaluate them.
5. Resource-based authorization checks whether a user can access a particular resource.

**Day 3 takeaway:** We implemented claim-based and resource-based authorization in an ASP.NET Core API and verified both with seven automated tests.