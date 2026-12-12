using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;
using QuotesApi.Options;

namespace QuotesApi.Data;

public static class DevelopmentUserSeeder
{
    public static async Task SeedAsync(
        AppDbContext dbContext,
        SeedUserOptions options,
        CancellationToken cancellationToken)
    {
        const string testEmail = "test@example.com";

        var userExists = await dbContext.Users.AnyAsync(
            user => user.Email == testEmail,
            cancellationToken);

        if (userExists)
            return;

        var password = options.Password;

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Configuration value 'SeedUser:Password' is required to seed the development user.");
        }

        var user = new User
        {
            Email = testEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
        };

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
