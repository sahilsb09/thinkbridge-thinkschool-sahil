# Task 2 – CancellationToken in ASP.NET Core

## 1. Task Objective

The objective of this task was to implement cancellation support throughout the Collection API.

Every asynchronous I/O operation should accept a `CancellationToken` and pass it to the next layer.

The cancellation flow should be:

**HTTP Request → Endpoint → Repository → EF Core → Database**

If a client cancels a request, the application should stop unnecessary work wherever possible.

---

## 2. What is CancellationToken?

`CancellationToken` is a .NET mechanism used to notify asynchronous operations that they should stop working.

For example:

1. A user sends an API request.
2. The server starts processing it.
3. The user closes the browser or cancels the request.
4. ASP.NET Core signals cancellation.
5. The application passes the cancellation signal to its repository and database operations.
6. The operation can stop instead of continuing unnecessary work.

### Important concepts

- `CancellationToken`: Receives a cancellation notification.
- `CancellationTokenSource`: Controls and requests cancellation.
- `CancellationTokenSource.CancelAsync()`: Requests cancellation asynchronously.
- `OperationCanceledException`: Exception commonly thrown when an operation is cancelled.
- `RequestAborted`: ASP.NET Core token indicating that the HTTP request has been aborted.

---

## 3. How CancellationToken Flows in ASP.NET Core

ASP.NET Core provides a request cancellation token through:

```csharp
HttpContext.RequestAborted
```

In Minimal APIs, we can directly accept a `CancellationToken` parameter.

Example:

```csharp
app.MapGet("/api/collections/{id}",
    async (
        int id,
        ICollectionRepository repository,
        CancellationToken cancellationToken) =>
    {
        var collection = await repository.GetByIdAsync(
            id,
            cancellationToken);

        return collection is null
            ? Results.NotFound()
            : Results.Ok(collection);
    });
```

ASP.NET Core automatically supplies the request-aborted token.

We don't need to create a `CancellationTokenSource` inside the endpoint.

---

## 4. Repository Interface Changes

The repository interface must accept a cancellation token.

Example:

```csharp
public interface ICollectionRepository
{
    Task<Collection?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken);

    Task AddAsync(
        Collection collection,
        CancellationToken cancellationToken);

    Task UpdateAsync(
        Collection collection,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        Collection collection,
        CancellationToken cancellationToken);
}
```

### Why update the interface?

The interface defines the contract between the endpoint and repository.

If the interface doesn't accept a token, the endpoint cannot pass cancellation information through that contract.

All implementations and callers must follow the updated interface.

---

## 5. Passing CancellationToken to EF Core

EF Core supports cancellation tokens in its asynchronous database operations.

Example from `CollectionRepository.cs`:

```csharp
public async Task<Collection?> GetByIdAsync(
    int id,
    CancellationToken cancellationToken)
{
    return await dbContext.Collections
        .FirstOrDefaultAsync(
            c => c.Id == id,
            cancellationToken);
}
```

For saving changes:

```csharp
public async Task AddAsync(
    Collection collection,
    CancellationToken cancellationToken)
{
    dbContext.Collections.Add(collection);

    await dbContext.SaveChangesAsync(cancellationToken);
}
```

### Important distinction

`dbContext.Collections.Add(collection)` is a synchronous change-tracking operation. It doesn't perform database I/O immediately.

`SaveChangesAsync(cancellationToken)` performs the database operation and therefore receives the cancellation token.

The same principle applies to Update and Delete.

---

## 6. QuoteRepository Changes

The same cancellation approach is used in `QuoteRepository.cs`.

Examples:

```csharp
await dbContext.Quotes.ToListAsync(cancellationToken);
```

```csharp
await dbContext.Quotes.FirstOrDefaultAsync(
    q => q.Id == id,
    cancellationToken);
```

```csharp
await dbContext.SaveChangesAsync(cancellationToken);
```

Every relevant asynchronous EF Core database operation receives the token.

---

## 7. Database Migration Cancellation

File: `Extensions/InfrastructureExtensions.cs`

The migration method was updated to accept a token:

```csharp
public static async Task ApplyMigrationsAsync(
    this IServiceProvider services,
    CancellationToken cancellationToken)
{
    await using var scope = services.CreateAsyncScope();

    var dbContext = scope.ServiceProvider
        .GetRequiredService<AppDbContext>();

    await dbContext.Database.MigrateAsync(cancellationToken);
}
```

In `Program.cs`:

```csharp
await app.Services.ApplyMigrationsAsync(
    app.Lifetime.ApplicationStopping);
```

### Why ApplicationStopping?

Database migrations run during application startup.

`ApplicationStopping` signals that the application is shutting down.

This allows the migration operation to receive the application's shutdown cancellation signal.

---

## 8. Exception Handling Middleware

File: `Middleware/ExceptionHandlingMiddleware.cs`

Client-request cancellation should not be treated as an unexpected server error.

We added a specific catch block:

```csharp
catch (OperationCanceledException)
    when (context.RequestAborted.IsCancellationRequested)
{
    logger.LogInformation(
        "Request was cancelled by the client: {Method} {Path}",
        context.Request.Method,
        context.Request.Path);
}
```

### Why use a filter?

Not every `OperationCanceledException` necessarily means the client cancelled the request.

The filter checks whether `RequestAborted` was actually requested.

Other unexpected exceptions continue through the general exception-handling block.

The middleware also passes `context.RequestAborted` to `WriteAsJsonAsync`.

---

## 9. Automated Cancellation Test

Files created:

- `FakeCollectionRepository.cs`
- `FakeQuoteRepository.cs`
- `CollectionCancellationTests.cs`

We used:

- xUnit for testing.
- ASP.NET Core TestServer for hosting the API in memory.
- A fake repository to simulate a long-running operation.

### Why use a fake repository?

We want to test cancellation behavior without depending on a real database query taking a predictable amount of time.

The fake repository waits indefinitely until its cancellation token is cancelled.

Important code:

```csharp
await Task.Delay(
    Timeout.InfiniteTimeSpan,
    cancellationToken);
```

This delay stops when cancellation is requested.

The fake repository also uses `TaskCompletionSource` to notify the test when:

1. Repository execution starts.
2. Cancellation is observed.

### Test flow

1. Create the fake repository.
2. Configure an in-memory TestServer.
3. Register fake repository implementations.
4. Start the API.
5. Send a GET request.
6. Wait until the repository starts.
7. Cancel the HTTP request.
8. Verify that the client observes cancellation.
9. Verify that the repository observes cancellation.

Important test code:

```csharp
await fakeRepository.RequestStarted.WaitAsync(
    TimeSpan.FromSeconds(5));

await cancellationSource.CancelAsync();

await Assert.ThrowsAnyAsync<OperationCanceledException>(
    async () => await requestTask);

await fakeRepository.CancellationObserved.WaitAsync(
    TimeSpan.FromSeconds(5));
```

### Why register FakeQuoteRepository too?

`MapCollectionEndpoints()` registers all Collection endpoints.

ASP.NET Core validates endpoint parameters when building the application.

One of those endpoints also requires `IQuoteRepository`.

Even though the test only calls the GET Collection endpoint, we must register `IQuoteRepository` so the application can build successfully.

---

## 10. Test Result

Command:

```powershell
dotnet test .\QuotesApi.Tests\QuotesApi.Tests.csproj
```

Final result:

```text
Test summary:
total: 2
failed: 0
succeeded: 2
skipped: 0
```

The test proves that cancellation reaches the fake repository's pending asynchronous operation through the HTTP request pipeline.

**Limitation:** This test simulates the repository operation using `Task.Delay`. It does not demonstrate cancellation of a real SQLite query while that query is running.

---

## 11. Other Important Assignment Concepts

### Avoid Task.Run inside async methods

Don't wrap normal asynchronous I/O in `Task.Run`.

Incorrect:

```csharp
await Task.Run(() => repository.GetByIdAsync(id, token));
```

Prefer:

```csharp
await repository.GetByIdAsync(id, token);
```

### Avoid .Result and .Wait()

These block the current thread and can cause thread-pool starvation or deadlocks in some environments.

Incorrect:

```csharp
var result = repository.GetByIdAsync(id, token).Result;
```

Correct:

```csharp
var result = await repository.GetByIdAsync(id, token);
```

### ConfigureAwait(false)

This is often useful in reusable library code that doesn't need to resume on a captured synchronization context.

It is generally less important in ASP.NET Core application code, which doesn't use the traditional ASP.NET synchronization context.

### Don't create fake async methods

If a method performs no asynchronous work, don't mark it `async` just to return a value.

Return the value directly, or use an appropriate completed task if the interface requires one.

---

## 12. Interview Questions and Answers

**Q1. What is CancellationToken?**

CancellationToken is a .NET mechanism that allows an operation to receive a cancellation notification and stop its work when appropriate.

**Q2. What is the difference between CancellationToken and CancellationTokenSource?**

CancellationToken receives the cancellation signal. CancellationTokenSource is used to request cancellation.

**Q3. How does ASP.NET Core detect a cancelled HTTP request?**

ASP.NET Core exposes the request cancellation signal through `HttpContext.RequestAborted`.

**Q4. How do you receive cancellation in a Minimal API endpoint?**

Accept a `CancellationToken` parameter in the endpoint handler. ASP.NET Core supplies the request-aborted token.

**Q5. Why must we pass CancellationToken to EF Core?**

EF Core supports cancellation in asynchronous database operations. Passing the token allows those operations to respond to cancellation.

**Q6. What happens if we don't pass the token to the repository?**

The repository won't receive the request cancellation signal through that method, so its work may continue unnecessarily.

**Q7. What is OperationCanceledException?**

It is an exception commonly used to indicate that an operation was cancelled.

**Q8. Why did we use FakeCollectionRepository in our test?**

To simulate a pending asynchronous operation and verify that cancellation reaches the repository without relying on real database timing.

**Q9. Why should we avoid .Result and .Wait()?**

They block threads instead of asynchronously waiting and can lead to thread-pool starvation or deadlocks.

**Q10. What is the difference between a timeout and cancellation?**

A timeout is a time limit after which an operation should stop. Cancellation is a signal requesting an operation to stop. A timeout can trigger cancellation, but they are not the same concept.

---

## 13. Commands for Revision

Run from:

`C:\Thinkschool\day-2\piece2`

Build API:

```powershell
dotnet build .\QuotesApi\QuotesApi.csproj
```

Run tests:

```powershell
dotnet test .\QuotesApi.Tests\QuotesApi.Tests.csproj
```

Search async operations:

```powershell
Get-ChildItem .\QuotesApi -Recurse -Filter *.cs |
    Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
    Select-String -Pattern 'async Task|ToListAsync|FirstOrDefaultAsync|SaveChangesAsync|MigrateAsync|WriteAsJsonAsync|\.Result|\.Wait\('
```

---

## 14. My Learning Summary

In this task, I learned:

1. How cancellation works in .NET.
2. How ASP.NET Core exposes request cancellation.
3. How to pass CancellationToken from endpoints to repositories.
4. How EF Core supports cancellation.
5. How to handle request cancellation in middleware.
6. How to test cancellation using xUnit and TestServer.
7. Why blocking calls such as `.Result` and `.Wait()` should be avoided.

**Key takeaway:** CancellationToken should flow through every layer that performs asynchronous work, so the application can stop unnecessary work when a request is cancelled or the application is shutting down.
