namespace QuotesApi.Options;

// "SeedUser" section, used only by DevelopmentUserSeeder in Development.
// The password is a secret: set it with
//   dotnet user-secrets set "SeedUser:Password" "<password>"
// Not validated at startup: it is only needed when the dev user does not exist
// yet, and the seeder reports a missing value itself.
public sealed record SeedUserOptions
{
    public const string SectionName = "SeedUser";

    public string Password { get; init; } = string.Empty;
}
