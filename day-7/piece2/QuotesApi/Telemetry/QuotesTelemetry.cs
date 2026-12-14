using System.Diagnostics;

namespace QuotesApi.Telemetry;

// The app's own ActivitySource: the factory for custom spans.
//
// Its name must be registered with .AddSource(...) in the OpenTelemetry
// setup. Without that, nobody listens to this source and StartActivity
// returns null, which is why callers write activity?.SetTag(...).
public static class QuotesTelemetry
{
    public const string ServiceName = "QuotesApi";
    public const string SourceName = "QuotesApi";

    public static readonly ActivitySource Source = new(SourceName);

    // Span names: verb-object, lower case, stable (dashboards group by them).
    public static class Spans
    {
        public const string VerifyPassword = "verify-password";
        public const string RotateRefreshToken = "rotate-refresh-token";
    }

    // Tag names follow OpenTelemetry's dotted style. Never tag emails,
    // passwords or tokens: spans are stored and shown like logs.
    public static class Tags
    {
        public const string UserId = "user.id";
        public const string PasswordValid = "auth.password_valid";
        public const string RefreshTokenStatus = "auth.refresh_token.status";
        public const string TokenFamilyId = "auth.token_family.id";
    }
}
