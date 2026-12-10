using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Data;
using QuotesApi.Models;
using QuotesApi.Services;
using QuotesApi.Telemetry;

namespace QuotesApi.Extensions;

public static class AuthEndpointExtensions
{
    public static IEndpointRouteBuilder MapAuthEndpoints(
        this IEndpointRouteBuilder app)
    {
        var logger = app.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(LogCategories.AuthEndpoints);

        app.MapPost("/api/auth/login", async (
            LoginRequest request,
            AppDbContext dbContext,
            ITokenService tokenService,
            RefreshTokenService refreshTokenService,
            CancellationToken cancellationToken) =>
        {
            var user = await dbContext.Users.SingleOrDefaultAsync(
                user => user.Email.ToLower() == request.Email.ToLower(),
                cancellationToken);

            // Never log the email or password: the email is personal data,
            // and a mistyped password is often the user's real one.
            if (user is null)
            {
                logger.LogWarning("Login failed: {Reason}", "UnknownUser");
                return Results.Unauthorized();
            }

            if (!VerifyPassword(request.Password, user))
            {
                logger.LogWarning(
                    "Login failed for user {UserId}: {Reason}", user.Id, "WrongPassword");
                return Results.Unauthorized();
            }

            var accessToken = tokenService.GenerateAccessToken(user);
            var familyId = Guid.NewGuid();
            var refreshToken = await refreshTokenService.CreateAsync(user, familyId);

            logger.LogInformation(
                "User {UserId} logged in; token family {FamilyId}", user.Id, familyId);

            return Results.Ok(new LoginResponse
            {
                AccessToken = accessToken.AccessToken,
                RefreshToken = refreshToken,
                ExpiresIn = accessToken.ExpiresIn
            });
        });

        app.MapPost("/api/auth/refresh", async (
            RefreshTokenRequest request,
            RefreshTokenService refreshTokenService,
            ITokenService tokenService,
            CancellationToken cancellationToken) =>
        {
            var result = await refreshTokenService.RotateAsync(
                request.RefreshToken,
                cancellationToken);

            if (result is null)
            {
                // RefreshTokenService already logs reuse detection in detail.
                logger.LogWarning("Refresh token rejected");
                return Results.Unauthorized();
            }

            var accessToken = tokenService.GenerateAccessToken(result.Value.User);

            logger.LogInformation(
                "Refresh token rotated for user {UserId}", result.Value.User.Id);

            return Results.Ok(new LoginResponse
            {
                AccessToken = accessToken.AccessToken,
                RefreshToken = result.Value.RefreshToken,
                ExpiresIn = accessToken.ExpiresIn
            });
        });

        app.MapPost("/api/auth/logout", async (
            RefreshTokenRequest request,
            RefreshTokenService refreshTokenService,
            CancellationToken cancellationToken) =>
        {
            await refreshTokenService.RevokeAsync(request.RefreshToken, cancellationToken);

            logger.LogInformation("Logout completed");

            return Results.NoContent();
        });

        return app;
    }

    // BCrypt is deliberately slow CPU work (hundreds of ms) that no automatic
    // instrumentation sees. Without this span, a login trace shows two fast
    // SQL spans and a large unexplained gap.
    private static bool VerifyPassword(string password, User user)
    {
        using var activity = QuotesTelemetry.Source.StartActivity(
            QuotesTelemetry.Spans.VerifyPassword);
        activity?.SetTag(QuotesTelemetry.Tags.UserId, user.Id);

        var valid = BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);

        activity?.SetTag(QuotesTelemetry.Tags.PasswordValid, valid);
        return valid;
    }
}
