using System.Text;
using Microsoft.Extensions.Configuration;
using QuotesApi.Options;

namespace Quotes.Tests.Unit.Configuration;

// The sources are added in the same order WebApplication.CreateBuilder adds
// them: appsettings.json, appsettings.{Environment}.json, (user secrets in
// Development), environment variables. The last source that has a key wins.
public sealed class ConfigurationPrecedenceTests : IDisposable
{
    // A unique prefix keeps these environment variables away from every other
    // test running in the same process.
    private readonly string _prefix = $"QUOTES_TEST_{Guid.NewGuid():N}_";
    private readonly List<string> _variables = [];

    private const string AppSettings = """
        { "Jwt": { "Issuer": "QuotesApi", "Audience": "QuotesApiClient",
                   "AccessTokenLifetime": "00:15:00", "RefreshTokenLifetime": "7.00:00:00" } }
        """;

    private const string AppSettingsDevelopment = """
        { "Jwt": { "AccessTokenLifetime": "01:00:00" } }
        """;

    private void SetVariable(string name, string value)
    {
        Environment.SetEnvironmentVariable(_prefix + name, value);
        _variables.Add(_prefix + name);
    }

    private IConfiguration Build(bool development) =>
        new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(AppSettings)))
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(
                development ? AppSettingsDevelopment : "{}")))
            .AddEnvironmentVariables(_prefix)
            .Build();

    private static JwtOptions Jwt(IConfiguration configuration) =>
        configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()!;

    [Fact]
    public void AppSettingsOnly_TimeSpanStringsBindToTimeSpans()
    {
        var jwt = Jwt(Build(development: false));

        jwt.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(15));
        jwt.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(7));
    }

    [Fact]
    public void EnvironmentFile_OverridesOnlyTheKeysItContains()
    {
        var jwt = Jwt(Build(development: true));

        jwt.AccessTokenLifetime.Should().Be(TimeSpan.FromHours(1));
        jwt.Issuer.Should().Be("QuotesApi", "keys the environment file leaves out keep their defaults");
    }

    [Fact]
    public void EnvironmentVariable_BeatsBothJsonFiles_DoubleUnderscoreMeansColon()
    {
        // Jwt__AccessTokenLifetime is how "Jwt:AccessTokenLifetime" is written
        // as an environment variable (':' is not allowed in variable names
        // everywhere).
        SetVariable("Jwt__AccessTokenLifetime", "00:05:00");

        var jwt = Jwt(Build(development: true));

        jwt.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(5));
    }

    public void Dispose()
    {
        foreach (var name in _variables)
            Environment.SetEnvironmentVariable(name, null);
    }
}
