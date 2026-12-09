using Microsoft.EntityFrameworkCore;
using QuotesApi.Models;

namespace QuotesApi.Data;

public static class DevelopmentUserSeeder
{
    public static async Task SeedAsync(
        AppDbContext dbContext,
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        const string testEmail = "test@example.com";

        var userExists = await dbContext.Users.AnyAsync(
            user => user.Email == testEmail,
            cancellationToken);

        if (userExists)
            return;

        var password = configuration["SeedUser:Password"];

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
