namespace QuotesApi.Options;

// "SeedUser" section, used by DevelopmentUserSeeder: always in Development,
// and in other environments only when Password is set (the smoke-test user).
// The password is a secret: set it with
//   dotnet user-secrets set "SeedUser:Password" "<password>"
// or, in Azure, with: azd env set SEED_USER_PASSWORD "<password>"
// Not validated at startup: it is only needed when the dev user does not exist
// yet, and the seeder reports a missing value itself.
public sealed record SeedUserOptions
{
    public const string SectionName = "SeedUser";

    public string Password { get; init; } = string.Empty;
}
