
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Repositories;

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

        services.AddScoped<IQuoteRepository, QuoteRepository>();

        services.AddScoped<ICollectionRepository, CollectionRepository>();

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
