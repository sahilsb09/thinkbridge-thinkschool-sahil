
using QuotesApi.Extensions;
using QuotesApi.Middleware;
using QuotesApi.Repositories;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

// builder.Services.AddScoped<
//     ICollectionRepository,
//     CollectionRepository>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

// await app.Services.ApplyMigrationsAsync();
await app.Services.ApplyMigrationsAsync(
    app.Lifetime.ApplicationStopping);

app.MapQuoteEndpoints();

app.MapCollectionEndpoints();

app.Run();
