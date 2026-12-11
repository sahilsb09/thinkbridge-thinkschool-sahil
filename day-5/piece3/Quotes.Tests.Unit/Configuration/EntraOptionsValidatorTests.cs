using QuotesApi.Options;

namespace Quotes.Tests.Unit.Configuration;

public sealed class EntraOptionsValidatorTests
{
    private static readonly EntraOptions Valid = new()
    {
        TenantId = "00000000-0000-0000-0000-000000000001",
        ClientId = "00000000-0000-0000-0000-000000000002"
    };

    [Fact]
    public void Validate_WithValidOptions_Succeeds()
    {
        new EntraOptionsValidator().Validate(null, Valid).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WhenTenantIdIsBlank_Fails()
    {
        new EntraOptionsValidator().Validate(null, Valid with { TenantId = " " })
            .Failures.Should().ContainSingle().Which.Should().Be("Entra:TenantId is required.");
    }

    [Fact]
    public void Validate_WhenClientIdIsBlank_Fails()
    {
        new EntraOptionsValidator().Validate(null, Valid with { ClientId = "" })
            .Failures.Should().ContainSingle().Which.Should().Be("Entra:ClientId is required.");
    }

    [Fact]
    public void Authority_IsBuiltFromTenantId()
    {
        Valid.Authority.Should().Be(
            "https://login.microsoftonline.com/00000000-0000-0000-0000-000000000001/v2.0");
    }
}
