
using QuotesApi.Authorization;
using QuotesApi.Extensions;
using QuotesApi.Data;
using QuotesApi.Middleware;
using QuotesApi.Repositories;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddJwtAuthentication(builder.Configuration);

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("can-edit-quotes", policy =>
        policy.RequireClaim("scope", "quotes.write"));
});

builder.Services.AddScoped<IAuthorizationHandler, QuoteOwnerAuthorizationHandler>();

// builder.Services.AddScoped<
//     ICollectionRepository,
//     CollectionRepository>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

// await app.Services.ApplyMigrationsAsync();
await app.Services.ApplyMigrationsAsync(
    app.Lifetime.ApplicationStopping);

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider
        .GetRequiredService<AppDbContext>();

    await DevelopmentUserSeeder.SeedAsync(
        dbContext,
        app.Configuration,
        app.Lifetime.ApplicationStopping);
}

app.MapQuoteEndpoints();

app.MapCollectionEndpoints();

app.MapAuthEndpoints();

app.Run();
