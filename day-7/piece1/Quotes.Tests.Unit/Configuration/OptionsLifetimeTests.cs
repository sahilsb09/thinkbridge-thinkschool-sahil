using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Options;

namespace Quotes.Tests.Unit.Configuration;

// What IOptions, IOptionsSnapshot and IOptionsMonitor each see when the
// configuration changes while the app is running.
//
// The "change" here is configuration.Reload() after setting a value, which is
// what happens when appsettings.json is saved (reloadOnChange is on by default).
public sealed class OptionsLifetimeTests
{
    private static (ServiceProvider Services, IConfigurationRoot Configuration) Build()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Paging:MaxPageSize"] = "100"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOptions<PagingOptions>()
            .Bind(configuration.GetSection(PagingOptions.SectionName))
            .ValidateDataAnnotations();

        return (services.BuildServiceProvider(validateScopes: true), configuration);
    }

    private static void ChangeMaxPageSize(IConfigurationRoot configuration, int value)
    {
        configuration["Paging:MaxPageSize"] = value.ToString();
        configuration.Reload();
    }

    [Fact]
    public void IOptions_KeepsTheFirstValueForTheAppsLifetime()
    {
        // Arrange
        var (services, configuration) = Build();
        var options = services.GetRequiredService<IOptions<PagingOptions>>();
        options.Value.MaxPageSize.Should().Be(100);

        // Act
        ChangeMaxPageSize(configuration, 20);

        // Assert: cached forever; only a restart picks up the change.
        services.GetRequiredService<IOptions<PagingOptions>>()
            .Value.MaxPageSize.Should().Be(100);
    }

    [Fact]
    public void IOptionsSnapshot_NewRequestSeesTheChange_RunningRequestDoesNot()
    {
        // Arrange: a scope is what ASP.NET Core creates for each request.
        var (services, configuration) = Build();
        using var runningRequest = services.CreateScope();
        var before = runningRequest.ServiceProvider
            .GetRequiredService<IOptionsSnapshot<PagingOptions>>().Value;

        // Act
        ChangeMaxPageSize(configuration, 20);

        // Assert
        runningRequest.ServiceProvider
            .GetRequiredService<IOptionsSnapshot<PagingOptions>>()
            .Value.MaxPageSize.Should().Be(100, "one request sees one consistent value");
        before.MaxPageSize.Should().Be(100);

        using var nextRequest = services.CreateScope();
        nextRequest.ServiceProvider
            .GetRequiredService<IOptionsSnapshot<PagingOptions>>()
            .Value.MaxPageSize.Should().Be(20, "the next request reads the new configuration");
    }

    [Fact]
    public void IOptionsMonitor_CurrentValueChangesAndOnChangeFires()
    {
        // Arrange: the same monitor instance a singleton would hold.
        var (services, configuration) = Build();
        var monitor = services.GetRequiredService<IOptionsMonitor<PagingOptions>>();
        var notified = new List<int>();
        using var subscription = monitor.OnChange(o => notified.Add(o.MaxPageSize));

        // Act
        ChangeMaxPageSize(configuration, 20);

        // Assert
        monitor.CurrentValue.MaxPageSize.Should().Be(20);
        notified.Should().Equal(20);
    }

    [Fact]
    public void IOptionsSnapshot_InjectedIntoASingleton_IsRejected()
    {
        // The "captive dependency" trap: a singleton would keep the first
        // request's snapshot forever. With scope validation on (it is in
        // Development), DI refuses to build it at all.
        var services = new ServiceCollection();
        services.AddOptions<PagingOptions>();
        services.AddSingleton<SingletonThatWantsASnapshot>();
        using var provider = services.BuildServiceProvider(validateScopes: true);

        var act = () => provider.GetRequiredService<SingletonThatWantsASnapshot>();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*scoped service*IOptionsSnapshot*singleton*");
    }

    [Fact]
    public void InvalidValueAfterReload_IsNotSilentlyAccepted()
    {
        // ValidateOnStart only guards startup. A bad edit to appsettings.json
        // while the app runs is caught when the options are rebuilt: the
        // monitor rebuilds them as soon as the file reloads, so the reload
        // itself reports the error, and every later read fails too until the
        // file is fixed. The app never runs with the invalid value.
        var (services, configuration) = Build();
        var monitor = services.GetRequiredService<IOptionsMonitor<PagingOptions>>();
        monitor.CurrentValue.MaxPageSize.Should().Be(100);

        configuration["Paging:MaxPageSize"] = "0";
        var reload = () => configuration.Reload();

        reload.Should().Throw<AggregateException>()
            .WithInnerException<OptionsValidationException>();
        var read = () => monitor.CurrentValue;
        read.Should().Throw<OptionsValidationException>().WithMessage("*MaxPageSize*");

        // Fixing the file recovers without a restart.
        ChangeMaxPageSize(configuration, 50);
        monitor.CurrentValue.MaxPageSize.Should().Be(50);
    }

    private sealed class SingletonThatWantsASnapshot(IOptionsSnapshot<PagingOptions> options)
    {
        public int Max => options.Value.MaxPageSize;
    }
}
