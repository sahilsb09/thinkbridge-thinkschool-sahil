using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using QuotesApi.Authorization;
using QuotesApi.Models;

namespace Quotes.Tests.Unit.Authorization;

public sealed class QuoteOwnerAuthorizationHandlerTests
{
    private static async Task<bool> IsOwnerAsync(ClaimsPrincipal user, Quote quote)
    {
        var requirement = new QuoteOwnerRequirement();
        var context = new AuthorizationHandlerContext([requirement], user, quote);

        await new QuoteOwnerAuthorizationHandler().HandleAsync(context);

        return context.HasSucceeded;
    }

    private static ClaimsPrincipal UserWithId(string userId) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "Test"));

    private static Quote QuoteOwnedBy(string ownerId) =>
        new() { Author = "Author", Text = "Text", OwnerId = ownerId };

    [Fact]
    public async Task Handle_WhenUserIdMatchesOwner_Succeeds()
    {
        (await IsOwnerAsync(UserWithId("42"), QuoteOwnedBy("42"))).Should().BeTrue();
    }

    [Fact]
    public async Task Handle_WhenUserIdDiffersFromOwner_DoesNotSucceed()
    {
        (await IsOwnerAsync(UserWithId("42"), QuoteOwnedBy("43"))).Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WhenIdsDifferOnlyByCase_DoesNotSucceed()
    {
        // Entra object IDs and similar are compared exactly.
        (await IsOwnerAsync(UserWithId("abc"), QuoteOwnedBy("ABC"))).Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WhenUserHasNoIdClaim_DoesNotSucceed()
    {
        var anonymousUser = new ClaimsPrincipal(new ClaimsIdentity());

        (await IsOwnerAsync(anonymousUser, QuoteOwnedBy("42"))).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Handle_WhenUserIdAndOwnerAreBothBlank_DoesNotSucceed(string blank)
    {
        // A blank ID on both sides is "equal", but it must never count as
        // ownership; otherwise quotes without an owner are open to any
        // token with an empty subject.
        (await IsOwnerAsync(UserWithId(blank), QuoteOwnedBy(blank))).Should().BeFalse();
    }
}
