using Microsoft.EntityFrameworkCore;
using QuotesApi.Contracts;
using QuotesApi.Data;
using QuotesApi.Services;

namespace QuotesApi.Extensions;

public static class AuthEndpointExtensions
{
    public static IEndpointRouteBuilder MapAuthEndpoints(
        this IEndpointRouteBuilder app)
    {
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

            if (user is null ||
                !BCrypt.Net.BCrypt.Verify(
                    request.Password,
                    user.PasswordHash))
            {
                return Results.Unauthorized();
            }

            var accessToken = tokenService.GenerateAccessToken(user);
            var familyId = Guid.NewGuid();
            var refreshToken = await refreshTokenService.CreateAsync(user, familyId);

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
                return Results.Unauthorized();

            var accessToken = tokenService.GenerateAccessToken(result.Value.User);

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
            return Results.NoContent();
        });

        return app;
    }
}
