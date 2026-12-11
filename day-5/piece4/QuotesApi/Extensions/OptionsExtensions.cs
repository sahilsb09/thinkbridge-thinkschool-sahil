using Microsoft.Extensions.Options;
using QuotesApi.Options;

namespace QuotesApi.Extensions;

// Every configuration section the app uses is registered here, once.
//
// AddOptions<T>().Bind(section):  the typed class is filled from configuration,
//                                 and re-filled when the configuration changes
//                                 (that is what IOptionsSnapshot/IOptionsMonitor see).
// IValidateOptions<T> / ValidateDataAnnotations: the rules for the section.
// ValidateOnStart():              the rules run when the app starts, so a bad
//                                 value stops the app instead of failing on the
//                                 first request that happens to need it.
public static class OptionsExtensions
{
    // C# 14 extension block: one receiver (services) shared by every member
    // inside, instead of repeating `this IServiceCollection services`.
    extension(IServiceCollection services)
    {
        public IServiceCollection AddQuotesOptions(IConfiguration configuration)
        {
            services.AddOptions<JwtOptions>()
                .Bind(configuration.GetSection(JwtOptions.SectionName))
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

            services.AddOptions<EntraOptions>()
                .Bind(configuration.GetSection(EntraOptions.SectionName))
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<EntraOptions>, EntraOptionsValidator>();

            services.AddOptions<PagingOptions>()
                .Bind(configuration.GetSection(PagingOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            // Only needed by the Development seeder, so not checked at startup.
            services.AddOptions<SeedUserOptions>()
                .Bind(configuration.GetSection(SeedUserOptions.SectionName));

            return services;
        }
    }
}
