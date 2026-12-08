# Day 2 – Task 1: Dependency Injection Lifetimes and IClock

## 1. What is Dependency Injection (DI)?

Dependency Injection is a design technique in which a class receives the objects it depends on instead of creating those objects itself.

### Without DI

```csharp
public class QuoteService
{
    public void GetQuotes()
    {
        var repository = new QuoteRepository();
    }
}
```

Problems:
- The class creates its own dependency.
- It is tightly coupled to `QuoteRepository`.
- Replacing the repository for testing becomes difficult.

### With DI

```csharp
public class QuoteService
{
    private readonly IQuoteRepository _repository;

    public QuoteService(IQuoteRepository repository)
    {
        _repository = repository;
    }
}
```

Benefits:
- Loose coupling.
- Easier unit testing.
- Easier to replace implementations.
- Better separation of responsibilities.

**Interview definition:** Dependency Injection is a technique where dependencies are provided to a class from outside rather than being created inside the class.

---

## 2. Three DI Lifetimes in .NET

.NET provides three main service lifetimes.

### A. Transient

Registration:

```csharp
services.AddTransient<IQuoteValidator, QuoteValidator>();
```

Meaning:
- A new instance is created each time the service is resolved.
- Suitable for lightweight services.
- Commonly used for stateless services.

Example:

```csharp
public class QuoteValidator : IQuoteValidator
{
    public Dictionary<string, string[]> Validate(
        CreateQuoteRequest request)
    {
        // Validation logic
    }
}
```

We used Transient for `QuoteValidator`.

Why?
- It performs validation.
- It does not store application state.
- It is lightweight.

Note: A stateless validator could also safely be Singleton. Transient is a valid choice for this exercise, not a strict requirement.

### B. Scoped

Registration:

```csharp
services.AddScoped<IQuoteRepository, QuoteRepository>();

services.AddScoped<ICollectionRepository, CollectionRepository>();
```

Meaning:
- One instance per DI scope.
- In ASP.NET Core, each HTTP request normally has its own scope.
- Services resolved within the same request scope share the same scoped instance.

We also use:

```csharp
services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString));
```

`AddDbContext` registers `AppDbContext` as Scoped by default.

Why Scoped?
- Repositories use `AppDbContext`.
- A database context should not be shared across unrelated requests.
- It supports request-level database operations and change tracking.

### C. Singleton

Registration:

```csharp
services.AddSingleton<IClock, SystemClock>();
```

Meaning:
- One instance is created and reused for the lifetime of the application.
- Suitable for shared services that are safe to use concurrently.
- Avoid storing request-specific or mutable shared state in singletons.

We used Singleton for `IClock`.

Why?
- The system clock has no request-specific state.
- It can safely be shared between requests.

### Quick comparison

| Lifetime | Instance creation | Example |
|---|---|---|
| Transient | Every resolution | QuoteValidator |
| Scoped | Once per scope | AppDbContext |
| Singleton | Once per application container | SystemClock |

Important: Never inject a Scoped service directly into a Singleton. For example, a Singleton must not hold an `AppDbContext` dependency.

---

## 3. What is Constructor Injection?

Constructor Injection means providing dependencies through a class constructor.

Example:

```csharp
public class QuoteRepository : IQuoteRepository
{
    private readonly AppDbContext _dbContext;

    public QuoteRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }
}
```

The DI container creates the repository and supplies its required `AppDbContext`.

Benefits:
- Dependencies are explicit.
- Classes are easier to test.
- Code is easier to maintain.
- Avoids manually creating dependencies with `new`.

In our Minimal API, dependencies are also injected into endpoint handler parameters:

```csharp
group.MapPost("/", async (
    CreateQuoteRequest request,
    IQuoteRepository repository,
    IQuoteValidator validator,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    // Endpoint logic
});
```

---

## 4. What is IClock and Why Do We Need It?

Previously, our domain model directly accessed system time:

```csharp
_items.Add(new CollectionItem(
    quoteId,
    DateTime.UtcNow));
```

Problem:
- The domain model depends directly on the system clock.
- Tests cannot easily control the timestamp.
- Results can vary depending on when the test runs.

We introduced an abstraction called `IClock`.

### IClock interface

File: `Abstractions/IClock.cs`

```csharp
namespace QuotesApi.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
```

It defines a contract for retrieving UTC time.

### Production implementation

File: `Services/SystemClock.cs`

```csharp
using QuotesApi.Abstractions;

namespace QuotesApi.Services;

public class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
```

This implementation returns the actual current UTC time.

### DI registration

File: `Extensions/InfrastructureExtensions.cs`

```csharp
services.AddSingleton<IClock, SystemClock>();
```

Now the application can inject `IClock` wherever it needs the current time.

---

## 5. How We Changed the Collection Model

Previously:

```csharp
public void AddItem(int quoteId)
{
    // Business validations

    _items.Add(new CollectionItem(
        quoteId,
        DateTime.UtcNow));
}
```

Updated:

```csharp
public void AddItem(int quoteId, DateTime addedAt)
{
    // Business validations

    _items.Add(new CollectionItem(quoteId, addedAt));
}
```

Why did we change this?

The domain model should not decide where the current time comes from.

Instead, it receives the timestamp as an argument.

The endpoint obtains the timestamp from the injected clock:

```csharp
collection.AddItem(
    request.QuoteId,
    clock.UtcNow.UtcDateTime);
```

This separates time retrieval from the collection's business logic.

---

## 6. What is FakeClock?

A FakeClock is a test implementation of the IClock interface.

Instead of returning the actual system time, it always returns a fixed timestamp.

File: `QuotesApi.Tests/FakeClock.cs`

```csharp
using QuotesApi.Abstractions;

namespace QuotesApi.Tests;

public sealed class FakeClock(DateTimeOffset utcNow) : IClock
{
    public DateTimeOffset UtcNow { get; } = utcNow;
}
```

Example:

```csharp
var clock = new FakeClock(
    new DateTimeOffset(
        2026, 12, 8, 10, 0, 0, TimeSpan.Zero));
```

Every access to `clock.UtcNow` returns the same fixed timestamp.

### Why is FakeClock useful?

- Tests become predictable.
- Tests do not depend on actual system time.
- We can test specific dates and times.
- We can reproduce time-related bugs more easily.

This is called deterministic testing.

---

## 7. Our xUnit Test

File: `QuotesApi.Tests/UnitTest1.cs`

```csharp
using QuotesApi.Models;

namespace QuotesApi.Tests;

public class CollectionTests
{
    [Fact]
    public void AddItem_UsesTimeProvidedByFakeClock()
    {
        // Arrange
        var fixedTime = new DateTimeOffset(
            2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

        var clock = new FakeClock(fixedTime);

        var collection = new Collection("My Favorites", 1);

        // Act
        collection.AddItem(10, clock.UtcNow.UtcDateTime);

        // Assert
        var addedItem = Assert.Single(collection.Items);

        Assert.Equal(fixedTime.UtcDateTime, addedItem.AddedAt);
    }
}
```

### Understand Arrange – Act – Assert

**Arrange:**
- Create a fixed timestamp.
- Create FakeClock.
- Create a collection.

**Act:**
- Add an item using the timestamp supplied by FakeClock.

**Assert:**
- Verify the collection contains exactly one item.
- Verify the item's timestamp matches the expected timestamp.

### Test execution command

Run from the `piece1` folder:

```powershell
dotnet test .\QuotesApi.Tests\QuotesApi.Tests.csproj
```

Result:

```text
Test summary:
total: 1
failed: 0
succeeded: 1
skipped: 0
```

Our test passed.

Important: This is a unit test of the collection's timestamp handling using FakeClock. It does not directly test the endpoint or DI registration.

---

## 8. Final DI Registration in Our Project

File: `Extensions/InfrastructureExtensions.cs`

```csharp
services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString));

services.AddSingleton<IClock, SystemClock>();

services.AddTransient<IQuoteValidator, QuoteValidator>();

services.AddScoped<IQuoteRepository, QuoteRepository>();

services.AddScoped<ICollectionRepository, CollectionRepository>();
```

We now demonstrate all three DI lifetimes in the Quotes API.

---

## 9. Important Interview Questions

### Q1. What is Dependency Injection?

Dependency Injection is a design technique in which dependencies are supplied to a class from outside rather than being created inside it.

### Q2. What are the three DI lifetimes in .NET?

- Transient: A new instance for every resolution.
- Scoped: One instance per scope, normally an HTTP request in ASP.NET Core.
- Singleton: One instance for the lifetime of the application container.

### Q3. What is the difference between Scoped and Singleton?

Scoped creates one instance per scope. Singleton creates one shared instance for the lifetime of the application container.

### Q4. Why should DbContext generally be Scoped?

DbContext maintains change-tracking state and is not thread-safe. Scoped lifetime provides a separate context for each request.

### Q5. What happens if a Singleton depends on a Scoped service?

This creates a lifetime mismatch. The Singleton can hold the same scoped dependency for much longer than the intended scope, causing incorrect state sharing and potential bugs. Scope validation can detect this in common configurations.

### Q6. What is constructor injection?

It is a technique where dependencies are provided through a class constructor instead of being created manually inside the class.

### Q7. Why did we introduce IClock?

To remove direct dependency on the system clock and make time-dependent logic easier to test.

### Q8. What is FakeClock?

FakeClock is a test implementation of IClock that returns a fixed timestamp instead of the actual current time.

### Q9. What is deterministic testing?

A deterministic test produces the same expected result when run repeatedly under the same conditions.

### Q10. Why do we use interfaces in DI?

Interfaces define contracts and allow implementations to be replaced without changing the code that depends on those contracts.

---

## 10. Explain This Task in an Interview

"In this task, I worked with Dependency Injection lifetimes in ASP.NET Core.

I implemented a Singleton IClock abstraction with a SystemClock production implementation, a Transient QuoteValidator service, and kept the repositories and Entity Framework DbContext Scoped.

I also refactored the collection model so that it receives the timestamp instead of directly accessing DateTime.UtcNow.

Finally, I created a FakeClock implementation and wrote an xUnit test to verify that collection items receive the expected timestamp. This made the time-dependent behavior predictable and easier to test."

---

## 11. Revision Checklist

- [ ] Understand Dependency Injection.
- [ ] Understand Transient, Scoped, and Singleton.
- [ ] Understand why DbContext is Scoped.
- [ ] Understand constructor injection.
- [ ] Understand IClock and SystemClock.
- [ ] Understand FakeClock.
- [ ] Understand Arrange–Act–Assert.
- [ ] Be able to explain the implementation without reading the code.

**Task 1 status: Implementation complete and test passed.**
