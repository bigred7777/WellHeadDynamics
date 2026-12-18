using System;
using Serilog;
using Serilog.Events;

namespace WellheadDynamics.WellStrap.HealthChecks;

/// <summary>
/// The site asks itself how it is every ten seconds, and each time the request, the endpoint and
/// the client that asked wrote about eight lines between them: most of a day's log. Outside
/// development those lines are not kept. A health answer that failed still is, and so is anything
/// written at warning or above while answering.
/// </summary>
public static class HealthQuestions
{
    public const string Path = "/health-status";

    private const string EndpointName = "Health checks";
    private const string HttpClients = "System.Net.Http.HttpClient.";

    public static LoggerConfiguration Quieten(LoggerConfiguration configuration, string? environmentName) =>
        string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase)
            ? configuration
            : configuration.Filter.ByExcluding(IsRoutine);

    /// <summary>A line about the health question being asked and answered without trouble.</summary>
    public static bool IsRoutine(LogEvent logEvent)
    {
        if (logEvent.Level >= LogEventLevel.Warning)
        {
            return false;
        }

        if (Text(logEvent, "StatusCode") is { } status && int.TryParse(status, out var code) && code >= 400)
        {
            return false;
        }

        if (IsThePath(Text(logEvent, "RequestPath")) || IsThePath(Text(logEvent, "Path")) || Text(logEvent, "EndpointName") == EndpointName)
        {
            return true;
        }

        // The client that asks: named for the address it asked, so another client's lines stay.
        return Text(logEvent, "SourceContext")?.StartsWith(HttpClients, StringComparison.Ordinal) == true
               && Uri.TryCreate(Text(logEvent, "Uri"), UriKind.Absolute, out var asked)
               && IsThePath(asked.AbsolutePath);
    }

    private static bool IsThePath(string? path) => string.Equals(path, Path, StringComparison.OrdinalIgnoreCase);

    private static string? Text(LogEvent logEvent, string name) =>
        logEvent.Properties.TryGetValue(name, out var value)
            ? value is ScalarValue scalar ? scalar.Value?.ToString() : value.ToString()
            : null;
}
