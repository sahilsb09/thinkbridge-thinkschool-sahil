# Why a Rich Quote Model?

The original `Quote` entity was an anemic model. It contained only properties with public setters and had no business rules. This meant any part of the application could create an invalid quote or modify its data without following validation rules.

The rich model moves these rules inside the `Quote` entity. The static factory method `Quote.Create(author, text)` validates the author (1–200 characters) and text (1–1000 characters). 
It returns either a valid quote or domain errors through `QuoteCreateResult`.

Private setters prevent other parts of the application from directly modifying the author or text after creation. The `MarkAsDeleted()` method provides a controlled way to change the quote's lifecycle without physically deleting the record.

For example, imagine a developer adds an edit endpoint that accidentally changes an existing quote's text to an empty string. With the anemic model, this change could succeed unless the endpoint repeated the correct validation. With the rich model, the assignment is prevented because the `Text` property has a private setter.

Soft deletion also preserves the original database record while the EF Core global query filter hides deleted quotes from normal queries.

Overall, the rich model keeps business rules in one place, protects data integrity, and makes the application easier to maintain.