# Why a Rich Quote Model?

The original `Quote` entity was anemic: public setters and no business rules. Any code could create an invalid quote or change its data without any validation.

The rich model moves these rules inside the `Quote` entity. The static factory method `Quote.Create(author, text)` validates the author (1–200 characters) and text (1–1000 characters).
It returns either a valid quote or domain errors through `QuoteCreateResult`.

The sharpest example is editing. Imagine a developer adds `PUT /api/quotes/{id}` that replaces a quote's text. With the anemic model, `quote.Text = newText` compiles, and even perfectly valid replacement text, within 1–1000 characters, silently changes words users already saved in their collections. With the rich model, that line does not compile: `Text` has a private setter and no method changes it, so any replacement is prohibited, valid or not. The only path is soft-deleting the quote and creating a new one.

The `MarkAsDeleted()` method is the only allowed change: it sets a flag instead of deleting the row. The EF Core global query filter then hides deleted quotes from normal queries, while the database still keeps the record.

Overall, the rich model keeps business rules in one place, protects data integrity, and makes the application easier to maintain.
