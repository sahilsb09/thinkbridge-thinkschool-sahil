# Day 2 – Task 3: Domain Aggregate Invariants

## 1. Assignment Overview

**Objective:** Write unit tests for every business rule (invariant) enforced by the `Collection` domain aggregate.

The assignment required six tests:

1. Empty collection name throws an exception.
2. Collection name longer than 80 characters throws an exception.
3. Adding the 51st item throws an exception.
4. Adding a duplicate quote ID throws an exception.
5. Removing a non-existent item throws an exception.
6. Adding and then removing an item leaves zero items.

**Important requirement:** Domain tests should be fast and independent of the database. Target execution time was less than 50 ms.

---

## 2. Project Structure

```text
piece3/
├── QuotesApi/
│   └── Models/
│       └── Collection.cs
│
└── Tests.Domain/
    ├── CollectionTests.cs
    └── Tests.Domain.csproj
```

The test project references the API project to access its `Collection` domain class.

### Technologies used

- .NET 10
- xUnit – Testing framework
- Fluent Assertions – Assertion library
- C#

### Commands used to create the test project

```powershell
dotnet new xunit -n Tests.Domain -f net10.0

dotnet add .\Tests.Domain\Tests.Domain.csproj reference .\QuotesApi\QuotesApi.csproj

dotnet add .\Tests.Domain\Tests.Domain.csproj package FluentAssertions
```

---

## 3. Understanding Domain Invariants

An invariant is a business rule that must always remain true.

Examples:

- A collection must have a valid name.
- A collection cannot contain more than 50 items.
- The same quote cannot be added twice.
- An item must exist before it can be removed.

### What is an Aggregate?

An aggregate is a group of related domain objects managed through a main object called the aggregate root.

In this task, `Collection` is the aggregate root.

It controls operations such as:

- Adding items.
- Removing items.
- Validating collection rules.
- Protecting its internal list of items.

Instead of allowing other parts of the application to modify its internal list directly, the `Collection` class exposes methods that enforce business rules.

---

## 4. Understanding the Six Tests

### Test 1: Empty Name

**Method:** `Constructor_WhenNameIsEmpty_ThrowsException`

Expected behavior:

Creating a collection with an empty name should throw `ArgumentException`.

```csharp
Action act = () => new Collection("", 1);

act.Should().Throw<ArgumentException>();
```

**Why?**

A collection without a name is invalid according to the business rules.

### Test 2: Name Longer Than 80 Characters

**Method:** `Constructor_WhenNameExceeds80Characters_ThrowsException`

```csharp
var longName = new string('A', 81);

Action act = () => new Collection(longName, 1);

act.Should().Throw<ArgumentException>();
```

**Why?**

The collection name must not exceed 80 characters.

### Test 3: Adding the 51st Item

**Method:** `AddItem_WhenAdding51stItem_ThrowsException`

```csharp
var collection = new Collection("My Collection", 1);

for (int i = 1; i <= 50; i++)
    collection.AddItem(i);

Action act = () => collection.AddItem(51);

act.Should().Throw<InvalidOperationException>();
```

**Why?**

A collection can contain a maximum of 50 items.

We first add 50 valid items, then try to add one more.

### Test 4: Duplicate Quote ID

**Method:** `AddItem_WhenQuoteIdAlreadyExists_ThrowsException`

```csharp
var collection = new Collection("My Collection", 1);
collection.AddItem(1);

Action act = () => collection.AddItem(1);

act.Should().Throw<InvalidOperationException>();
```

**Why?**

The same quote ID cannot appear twice in one collection.

### Test 5: Removing a Non-existent Item

**Method:** `RemoveItem_WhenQuoteDoesNotExist_ThrowsException`

```csharp
var collection = new Collection("My Collection", 1);

Action act = () => collection.RemoveItem(99);

act.Should().Throw<InvalidOperationException>();
```

**Why?**

We cannot remove an item that does not exist in the collection.

### Test 6: Adding and Removing an Item

**Method:** `AddThenRemove_WhenItemIsRemoved_LeavesZeroItems`

```csharp
var collection = new Collection("My Collection", 1);

collection.AddItem(1);
collection.RemoveItem(1);

collection.Items.Should().BeEmpty();
```

**Why?**

After adding an item and removing that same item, the collection should contain zero items.

---

## 5. Understanding Arrange – Act – Assert

Arrange–Act–Assert (AAA) is a common unit-testing pattern.

### Arrange
Prepare the object and required data.

```csharp
var collection = new Collection("My Collection", 1);
```

### Act
Perform the operation being tested.

```csharp
Action act = () => collection.AddItem(1);
```

### Assert
Verify the expected result.

```csharp
act.Should().Throw<InvalidOperationException>();
```

This structure makes tests easier to read and understand.

---

## 6. xUnit and Fluent Assertions

### What is xUnit?

xUnit is a testing framework for .NET.

It provides:

- `[Fact]` to mark a test method.
- Test discovery and execution.
- Test result reporting.

Example:

```csharp
[Fact]
public void MyTest()
{
    // Test logic
}
```

### What is Fluent Assertions?

Fluent Assertions is a library that makes assertions readable.

Without Fluent Assertions:

```csharp
Assert.Throws<InvalidOperationException>(() => collection.AddItem(1));
```

With Fluent Assertions:

```csharp
Action act = () => collection.AddItem(1);

act.Should().Throw<InvalidOperationException>();
```

The second style reads almost like a sentence.

**Licensing note:** Fluent Assertions 8 uses the Xceed Community License, which permits free non-commercial use. Commercial use requires an appropriate subscription. Check the license terms before using it in commercial projects.

---

## 7. Test Execution and Performance

Command:

```powershell
dotnet test .\Tests.Domain\Tests.Domain.csproj
```

Final result:

- Total tests: 6
- Passed: 6
- Failed: 0
- Skipped: 0

### Individual test timings

| Test | Execution time |
|---|---:|
| Empty name | 25.0933 ms |
| Name exceeds 80 characters | 0.6031 ms |
| Adding 51st item | 2.0048 ms |
| Duplicate quote ID | 1.0520 ms |
| Removing non-existent item | 1.5628 ms |
| Add then remove | 4.1047 ms |
| **Total** | **34.4207 ms** |

The total of the six individual test durations is approximately 34.42 ms.

This meets the assignment target of less than 50 ms.

The overall `dotnet test` duration is higher because it also includes build, test discovery, and test-runner overhead.

### Generate detailed test results

```powershell
dotnet test .\Tests.Domain\Tests.Domain.csproj --logger "trx;LogFileName=domain-tests.trx"
```

The results file is generated under:

```text
Tests.Domain/TestResults/domain-tests.trx
```

PowerShell command to inspect individual test durations:

```powershell
[xml]$trx = Get-Content ".\Tests.Domain\TestResults\domain-tests.trx" -Raw

$trx.TestRun.Results.UnitTestResult |
    Select-Object testName, outcome, duration |
    Format-Table -AutoSize
```

---

## 8. Git Commands and Push Rejection

### Initial push

```powershell
git push origin master
```

The push was rejected:

```text
[rejected] master -> master (fetch first)
```

### Why did this happen?

GitHub had a newer commit that was missing from the local branch.

Our local branch and remote branch had diverged.

- Local branch contained the Task 3 commit.
- Remote branch contained a new Task 2 README commit.
- Both branches shared an earlier common commit.

### Step 1: Fetch

```powershell
git fetch origin
```

Downloads remote commit information without merging it into the current branch.

### Step 2: Inspect history

```powershell
git status -sb

git log --oneline --graph --decorate --all -8
```

This helped identify the separate local and remote commits.

### Step 3: Rebase

```powershell
git rebase origin/master
```

Replayed the local Task 3 commit on top of the latest remote commit.

### Step 4: Push

```powershell
git push origin master
```

The push succeeded after the rebase.

**Important lesson:** Do not use `git push --force` just because a push is rejected. First inspect the remote history and integrate changes safely.

---

## 9. Interview Questions and Answers

**Q1. What is a domain invariant?**

A domain invariant is a business rule that must always remain true in the application.

Example: A collection cannot contain more than 50 items.

**Q2. What is an aggregate root?**

An aggregate root is the main object responsible for controlling access to related domain objects and enforcing business rules.

In this task, `Collection` is the aggregate root.

**Q3. Why test domain logic separately from the database?**

Domain logic should be tested independently because it is pure business logic. It does not need a database to verify rules such as duplicate prevention or maximum item limits.

**Q4. Why did we use xUnit?**

xUnit provides the framework to create, discover, and execute unit tests in .NET.

**Q5. Why use Fluent Assertions?**

It makes assertions more readable and helps express expected outcomes clearly.

**Q6. What is Arrange–Act–Assert?**

It is a testing structure:

- Arrange: Prepare the test data.
- Act: Perform the operation.
- Assert: Verify the expected outcome.

**Q7. Why are domain tests fast?**

They test business logic directly without starting an API server, connecting to a database, or performing network operations.

**Q8. What is the difference between ArgumentException and InvalidOperationException?**

- `ArgumentException`: An argument supplied to a method or constructor is invalid.
- `InvalidOperationException`: An operation cannot be performed because of the object's current state.

**Q9. What is the difference between git fetch and git pull?**

Fetch downloads remote changes without integrating them. Pull fetches and integrates those changes into the current branch.

**Q10. What is git rebase?**

Rebase replays local commits on top of another branch's latest commit, helping maintain a linear commit history.

---

## 10. Final Task 3 Checklist

- [x] Created separate `piece3` folder.
- [x] Created `Tests.Domain` xUnit project.
- [x] Added reference to `QuotesApi`.
- [x] Installed Fluent Assertions.
- [x] Wrote all six required invariant tests.
- [x] All six tests passed.
- [x] Verified individual test timings.
- [x] Total test execution time was below 50 ms.
- [x] Committed Task 3 changes.
- [x] Resolved Git push rejection using fetch and rebase.
- [x] Successfully pushed changes to GitHub.

**Final status:** Day 2 – Task 3 completed and pushed to GitHub.

---

## 11. Key Learning

The most important learning from this task is that business rules should be protected inside the domain model and tested independently.

A good domain model does not depend on API endpoints or database operations to enforce its core business rules.

Unit tests give us confidence that these rules continue to work when the application changes.