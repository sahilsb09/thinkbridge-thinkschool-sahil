
using Microsoft.EntityFrameworkCore;
using QuotesApi.Abstractions;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Services;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Not in appsettings.json: it holds a password. Locally it comes from
        // user secrets, in Azure from Key Vault / an App Service setting.
        var connectionString = configuration.GetConnectionString("QuotesDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'QuotesDb' is required. Locally, set it with " +
                "'dotnet user-secrets set ConnectionStrings:QuotesDb \"<connection string>\"'.");
        }

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IQuoteRepository, QuoteRepository>();

        services.AddScoped<ICollectionRepository, CollectionRepository>();

        // Singleton + IOptionsMonitor; RefreshTokenService stays scoped + IOptionsSnapshot.
        services.AddSingleton<ITokenService, TokenService>();

        services.AddScoped<RefreshTokenService>();

        services.AddSingleton<IClock, SystemClock>();

        services.AddSingleton<CreateQuoteRequestValidator>();

        services.AddProblemDetails();

        return services;
    }

    // public static async Task ApplyMigrationsAsync(
    //     this IServiceProvider services)
    // {
    //     await using var scope = services.CreateAsyncScope();

    //     var dbContext = scope.ServiceProvider
    //         .GetRequiredService<AppDbContext>();

    //     await dbContext.Database.MigrateAsync();
    // }

    public static async Task ApplyMigrationsAsync(
    this IServiceProvider services,
    CancellationToken cancellationToken)
{
    await using var scope = services.CreateAsyncScope();

    var dbContext = scope.ServiceProvider
        .GetRequiredService<AppDbContext>();

    await dbContext.Database.MigrateAsync(cancellationToken);
}
}
