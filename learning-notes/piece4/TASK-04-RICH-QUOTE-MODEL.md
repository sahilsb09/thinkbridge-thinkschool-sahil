# Task 04 – Rich Quote Model

## 1. Assignment Objective

Convert the existing anemic `Quote` entity into a rich domain model.

The model must:
- Validate Author: 1–200 characters.
- Validate Text: 1–1000 characters.
- Prevent changing Author and Text after creation.
- Support soft deletion.
- Use a static factory method `Quote.Create(author, text)`.
- Return a quote or domain validation errors.

## 2. Anemic Model vs Rich Domain Model

### Anemic Model

An anemic model mainly contains properties and has little or no business logic.

Example:

```csharp
public class Quote
{
    public int Id { get; set; }
    public string Author { get; set; }
    public string Text { get; set; }
}
```

Problem: Any application code can directly modify the properties, even with invalid values.

### Rich Domain Model

A rich model contains both data and business rules.

Our `Quote` entity:
- Controls how objects are created.
- Validates its own data.
- Prevents direct modification through private setters.
- Controls its deletion lifecycle.

**Main lesson:** Business rules should belong to the domain model, not be scattered across API endpoints.

## 3. Important Implementation Concepts

### A. Static Factory Method

```csharp
Quote.Create(author, text);
```

A factory method controls object creation.

Instead of using:

```csharp
new Quote();
```

Application code uses:

```csharp
var result = Quote.Create(
    "Albert Einstein",
    "Learning never exhausts the mind.");
```

The factory validates the input before creating the quote.

### B. Private Setters

```csharp
public string Author { get; private set; }
public string Text { get; private set; }
```

A private setter means external application code cannot directly change the property.

For example:

```csharp
quote.Text = "Changed text";
```

This is not allowed outside the `Quote` class.

This protects the quote's original content.

### C. Domain Errors

We created:

- `DomainError.cs`
- `QuoteCreateResult.cs`

`DomainError` stores:
- Field name.
- Validation message.

`QuoteCreateResult` contains either:
- A successfully created Quote.
- A collection of domain errors.

This allows expected validation failures to be returned without throwing exceptions.

### D. Soft Delete

Instead of physically deleting a quote, we use:

```csharp
public void MarkAsDeleted()
{
    IsDeleted = true;
}
```

The database record remains present.

This is useful when we need to preserve historical data.

### E. EF Core Global Query Filter

```csharp
quote.HasQueryFilter(q => !q.IsDeleted);
```

This automatically excludes deleted quotes from normal EF Core queries.

For example:

```text
Before deletion:
GET /api/quotes/55 → 200 OK

After deletion:
GET /api/quotes/55 → 404 Not Found
```

The database row still exists.

## 4. API Request Flow

When a client creates a quote:

1. Client sends POST `/api/quotes`.
2. Endpoint receives `CreateQuoteRequest`.
3. Endpoint calls `Quote.Create(author, text)`.
4. Factory validates the values.
5. If invalid, it returns domain errors.
6. Endpoint converts errors into HTTP 400 ValidationProblem.
7. If valid, repository saves the quote.
8. API returns HTTP 201 Created.

Important distinction:

- Domain layer decides whether the quote is valid.
- API layer converts domain errors into HTTP responses.
- Repository layer handles database operations.

## 5. Database Migration

We created:

`20261208125259_AddQuoteSoftDelete`

The migration adds:

```sql
ALTER TABLE "Quotes"
ADD "IsDeleted" INTEGER NOT NULL DEFAULT 0;
```

Existing records receive `false` as their default value.

This means existing quotes remain visible after migration.

## 6. Unit Testing

Created a separate project:

`piece4/Tests.Domain`

Used:
- xUnit
- Fluent Assertions

Test coverage:
- Valid quote creation.
- Empty author rejection.
- Author exceeding 200 characters.
- Empty text rejection.
- Text exceeding 1000 characters.
- Trimming whitespace.
- Private setters.
- Soft deletion.

Result:

**12 tests passed, 0 failed, 0 skipped.**

Command:

```powershell
dotnet test .\piece4\Tests.Domain\Tests.Domain.csproj
```

## 7. Important Mentor Questions

**Q1. What is an anemic domain model?**

A model that mainly contains properties and does not enforce its business rules.

**Q2. Why did you use a rich domain model?**

To keep business rules inside the entity and protect it from entering an invalid state.

**Q3. Why use a factory method?**

It centralizes object creation and validation.

**Q4. Why use private setters?**

To prevent external code from changing protected properties directly.

**Q5. Why return domain errors instead of throwing exceptions?**

Invalid user input is an expected situation, not an unexpected system failure. Returning errors makes validation explicit.

**Q6. What is soft deletion?**

Marking a record as deleted without physically removing it from the database.

**Q7. What does a global query filter do?**

It automatically applies a condition to normal EF Core queries, hiding soft-deleted records.

**Q8. Does a 404 after deletion mean the database record is gone?**

No. The record remains in the database with `IsDeleted = true`, but the query filter hides it.

**Q9. What is the responsibility of a repository?**

It handles data access and persistence. It should not own the domain's business validation rules.

**Q10. What bug does the rich model prevent?**

An edit endpoint accidentally changing a quote's text to an empty string. The private setter prevents that direct assignment.

## 8. Git Commands Used

```powershell
git checkout -b task-4-rich-quote-model

git status --short

git add .\piece4\

git commit -m "Complete Task 4 - Rich Quote Model"

git push --set-upstream origin task-4-rich-quote-model
```

## 9. Final Takeaway

The biggest lesson from Task 4 is that an entity should not just store data. It should protect its own rules and valid state.

A rich domain model makes the application more predictable, maintainable, and resistant to invalid data.