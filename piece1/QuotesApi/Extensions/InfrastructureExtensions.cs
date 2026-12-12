
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Repositories;
using QuotesApi.Abstractions;
using QuotesApi.Services;
using QuotesApi.Validation;

namespace QuotesApi.Extensions;

public static class InfrastructureExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("QuotesDb")
            ?? "Data Source=quotes.db";

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite(connectionString));

        services.AddSingleton<IClock, SystemClock>();

        services.AddTransient<IQuoteValidator, QuoteValidator>();

        services.AddScoped<IQuoteRepository, QuoteRepository>();

        services.AddScoped<ICollectionRepository, CollectionRepository>();

        // Depends on IClock, so tests can swap in a FakeClock through DI.
        services.AddScoped<CollectionService>();

        services.AddProblemDetails();

        return services;
    }

    public static async Task ApplyMigrationsAsync(
        this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        await dbContext.Database.MigrateAsync();
    }
}
