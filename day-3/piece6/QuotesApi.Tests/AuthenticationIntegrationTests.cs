using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Contracts;
using QuotesApi.Models;

namespace QuotesApi.Tests;

public sealed class AuthenticationIntegrationTests
{
    private const string Email = "integration-user@example.test";
    private const string Password = "integration-test-password";

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsAccessAndRefreshTokens()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        await host.CreateUserAsync(Email, Password);

        using var response = await host.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest
            {
                Email = Email,
                Password = Password
            });
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(login.RefreshToken));
        Assert.Equal(600, login.ExpiresIn);
    }

    [Fact]
    public async Task Login_WithInvalidPassword_ReturnsUnauthorized()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        await host.CreateUserAsync(Email, Password);

        using var response = await host.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest
            {
                Email = Email,
                Password = "incorrect-password"
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsUnauthorized()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();

        using var response = await host.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest
            {
                Email = Email,
                Password = Password
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_RotatesTokenWithinSameFamily()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        await host.CreateUserAsync(Email, Password);
        var login = await LoginAsync(host);

        using var response = await RefreshAsync(host, login.RefreshToken);
        var rotated = await response.Content.ReadFromJsonAsync<LoginResponse>();
        var storedTokens = await GetStoredRefreshTokensAsync(host);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(rotated);
        Assert.NotEqual(login.RefreshToken, rotated.RefreshToken);
        Assert.Equal(2, storedTokens.Length);

        var originalToken = storedTokens[0];
        var replacementToken = storedTokens[1];
        Assert.NotNull(originalToken.RevokedAt);
        Assert.Null(replacementToken.RevokedAt);
        Assert.Equal(originalToken.FamilyId, replacementToken.FamilyId);
        Assert.Equal(originalToken.ReplacedByToken, replacementToken.Token);
        Assert.NotEqual(login.RefreshToken, originalToken.Token);
        Assert.NotEqual(rotated.RefreshToken, replacementToken.Token);
    }

    [Fact]
    public async Task Refresh_WhenRotatedTokenIsReused_RevokesFamilyAndRejectsActiveToken()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        await host.CreateUserAsync(Email, Password);
        var login = await LoginAsync(host);

        using var rotationResponse =
            await RefreshAsync(host, login.RefreshToken);
        var rotated = await rotationResponse.Content
            .ReadFromJsonAsync<LoginResponse>();

        Assert.Equal(HttpStatusCode.OK, rotationResponse.StatusCode);
        Assert.NotNull(rotated);

        using var reuseResponse =
            await RefreshAsync(host, login.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, reuseResponse.StatusCode);

        var storedTokens = await GetStoredRefreshTokensAsync(host);
        Assert.Equal(2, storedTokens.Length);
        Assert.All(storedTokens, token => Assert.NotNull(token.RevokedAt));

        using var activeTokenResponse =
            await RefreshAsync(host, rotated.RefreshToken);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            activeTokenResponse.StatusCode);
    }

    [Fact]
    public async Task Refresh_WhenTokenIsExpired_ReturnsUnauthorized()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        await host.CreateUserAsync(Email, Password);
        var login = await LoginAsync(host);

        await host.WithDbContextAsync(async dbContext =>
        {
            var storedToken = await dbContext.RefreshTokens.SingleAsync();
            storedToken.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await dbContext.SaveChangesAsync();
            return true;
        });

        using var response = await RefreshAsync(host, login.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesRefreshTokenAndPreventsRefresh()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        await host.CreateUserAsync(Email, Password);
        var login = await LoginAsync(host);

        using var logoutResponse = await host.Client.PostAsJsonAsync(
            "/api/auth/logout",
            new RefreshTokenRequest
            {
                RefreshToken = login.RefreshToken
            });

        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);

        using var refreshResponse =
            await RefreshAsync(host, login.RefreshToken);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            refreshResponse.StatusCode);
    }

    [Fact]
    public async Task InternalJwt_WhenValid_Authenticates()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        var userId = await host.CreateUserAsync(Email, Password);
        var login = await LoginAsync(host);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/__test/auth");
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", login.AccessToken);

        using var response = await host.Client.SendAsync(request);
        using var document =
            await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(document);
        Assert.True(
            document.RootElement.GetProperty("isAuthenticated").GetBoolean());
        Assert.Equal(
            userId.ToString(),
            document.RootElement.GetProperty("subject").GetString());
    }

    [Fact]
    public async Task InternalJwt_WhenExpired_ReturnsUnauthorized()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        var userId = await host.CreateUserAsync(Email, Password);
        var expiredToken = host.CreateInternalToken(
            userId,
            DateTime.UtcNow.AddHours(-1));

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/__test/auth");
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", expiredToken);

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task EntraJwt_WithStaticSigningConfiguration_Authenticates()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        var entraToken = host.CreateEntraToken();

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/__test/auth");
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", entraToken);

        using var response = await host.Client.SendAsync(request);
        using var document =
            await response.Content.ReadFromJsonAsync<JsonDocument>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(document);
        Assert.True(
            document.RootElement.GetProperty("isAuthenticated").GetBoolean());
    }

    [Fact]
    public async Task EntraJwt_WhenSignatureIsInvalid_ReturnsUnauthorized()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        using var wrongRsa = RSA.Create(2048);
        var wrongSigningKey = new RsaSecurityKey(wrongRsa)
        {
            KeyId = "wrong-integration-test-key"
        };
        var invalidToken = host.CreateEntraToken(wrongSigningKey);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/__test/auth");
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", invalidToken);

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task EntraJwt_WhenExpired_ReturnsUnauthorized()
    {
        await using var host =
            await AuthenticationIntegrationTestHost.CreateAsync();
        var expiredToken = host.CreateEntraToken(
            expiresAtUtc: DateTime.UtcNow.AddHours(-1));

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/__test/auth");
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", expiredToken);

        using var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<LoginResponse> LoginAsync(
        AuthenticationIntegrationTestHost host)
    {
        using var response = await host.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest
            {
                Email = Email,
                Password = Password
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        return login;
    }

    private static Task<HttpResponseMessage> RefreshAsync(
        AuthenticationIntegrationTestHost host,
        string refreshToken)
    {
        return host.Client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest
            {
                RefreshToken = refreshToken
            });
    }

    private static Task<RefreshToken[]> GetStoredRefreshTokensAsync(
        AuthenticationIntegrationTestHost host)
    {
        return host.WithDbContextAsync(async dbContext =>
            await dbContext.RefreshTokens
                .OrderBy(token => token.Id)
                .ToArrayAsync());
    }
}
