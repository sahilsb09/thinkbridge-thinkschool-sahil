
using Microsoft.EntityFrameworkCore;
using QuotesApi.Abstractions;
using QuotesApi.Data;
using QuotesApi.Options;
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
        var connectionString =
            configuration.GetConnectionString("QuotesDb")
            ?? throw new InvalidOperationException(
                "Connection string 'QuotesDb' is required.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.Configure<JwtOptions>(
            configuration.GetSection(JwtOptions.SectionName));

        services.AddScoped<IQuoteRepository, QuoteRepository>();

        services.AddScoped<ICollectionRepository, CollectionRepository>();

        services.AddScoped<ITokenService, TokenService>();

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
