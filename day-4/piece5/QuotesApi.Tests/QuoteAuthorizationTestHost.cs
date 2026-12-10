using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Authorization;
using QuotesApi.Extensions;
using QuotesApi.Repositories;
using QuotesApi.Validation;

namespace QuotesApi.Tests;

public sealed class QuoteAuthorizationTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    public HttpClient Client { get; }
    public FakeQuoteRepository Repository { get; }

    private QuoteAuthorizationTestHost(
        WebApplication app,
        HttpClient client,
        FakeQuoteRepository repository)
    {
        _app = app;
        Client = client;
        Repository = repository;
    }

    public static async Task<QuoteAuthorizationTestHost> CreateAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();

        builder.Services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
                options.DefaultForbidScheme = "Test";
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                "Test",
                _ => { });

        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("can-edit-quotes", policy =>
                policy.RequireClaim("scope", "quotes.write"));
        });

        builder.Services
            .AddScoped<IAuthorizationHandler, QuoteOwnerAuthorizationHandler>();

        var repository = new FakeQuoteRepository();
        builder.Services.AddSingleton<IQuoteRepository>(repository);
        builder.Services.AddSingleton<CreateQuoteRequestValidator>();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapQuoteEndpoints();

        await app.StartAsync();

        return new QuoteAuthorizationTestHost(
            app,
            app.GetTestClient(),
            repository);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
