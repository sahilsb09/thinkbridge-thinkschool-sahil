using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Authorization;
using QuotesApi.Extensions;
using QuotesApi.Repositories;

namespace QuotesApi.Tests;

public sealed class CollectionAuthorizationTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    public HttpClient Client { get; }
    public FakeCollectionRepository Collections { get; }
    public FakeQuoteRepository Quotes { get; }

    private CollectionAuthorizationTestHost(
        WebApplication app,
        FakeCollectionRepository collections,
        FakeQuoteRepository quotes)
    {
        _app = app;
        Client = app.GetTestClient();
        Collections = collections;
        Quotes = quotes;
    }

    public static async Task<CollectionAuthorizationTestHost> CreateAsync()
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

        // The same policy registration the real API uses.
        builder.Services.AddQuotesAuthorization();

        var collections = new FakeCollectionRepository();
        var quotes = new FakeQuoteRepository();
        builder.Services.AddSingleton<ICollectionRepository>(collections);
        builder.Services.AddSingleton<IQuoteRepository>(quotes);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapCollectionEndpoints();

        await app.StartAsync();

        return new CollectionAuthorizationTestHost(app, collections, quotes);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
