namespace QuotesApi;

public static class LogTemplates
{
    // Console line: time, level, TraceId, category, message.
    // {Message:lj} prints string values without quotes and objects as JSON.
    public const string Console =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {TraceId} {SourceContext}: {Message:lj}{NewLine}{Exception}";

    // Response header that carries the request's TraceId back to the caller.
    public const string TraceIdHeader = "X-Trace-Id";
}
