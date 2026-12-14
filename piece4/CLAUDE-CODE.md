# How I used Claude Code (retry)

I couldn't show how the first version was made, so for this retry I ran the Claude Code step
on a fresh branch (`day2-task4-retry`), starting from my submitted commit `c767379`.

## What I asked

> In C:\Thinkschool-retry\day2-task4\piece4, review and refactor the Quote entity and the quote
> controller flow (QuoteEndpointExtensions, QuoteRepository) against these rules:
> - Text is 1-1000 chars, Author is 1-200 chars
> - once created, Text can't be changed; a quote can only be soft-deleted via a flag
> - construction only through Quote.Create(author, text), which returns the quote or a domain error
> - the API returns 400 for invalid input before anything is saved
>
> Only change what is needed to meet these rules or to fix a real gap. No new layers, libraries
> or patterns. Show me the full diff and explain each change BEFORE applying anything. Do not
> apply until I say so.

## What it proposed and what I decided

| # | Proposed change | My decision |
|---|---|---|
| 1 | Tests that exact limits are **accepted**: author 1 and 200 characters, text 1 and 1000 (the existing tests only checked that 201 and 1001 are rejected) | **Applied.** Without them, changing `>` to `>=` would reject a valid 200-character author and all 12 tests would still pass |
| 2 | `[MemberNotNullWhen]` on `IsSuccess` to remove `result.Quote!` in the endpoint | **Skipped.** It doesn't help any of the assignment's rules, and the app works the same without it |

## What I checked in the diff

- Each change maps to one of the four rules. Change 2 didn't, so I pushed back on it.
- No change adds a way to modify `Text` after creation.
- Validation stays inside `Quote.Create`, and the endpoint still returns 400 before `AddAsync`.
- Claude Code also listed what it deliberately did **not** propose, and I agreed:
  - an endpoint test for "400 before save" (it needs a new package, `Microsoft.AspNetCore.Mvc.Testing`)
  - value objects or a `Result<T>` type (over-engineering for two fields)
  - removing old commented-out code (not part of the rules)
- It also pointed out that SQLite does not enforce `HasMaxLength`, so `Quote.Create` is the
  only real length guard. That's one more reason for the boundary tests.

## Result

The domain tests now cover both sides of each limit (12 tests before, 16 after).
WHY.md was updated after the mentor's review: the edit example now says that even valid
replacement text is prohibited, and the body is exactly 200 words.
