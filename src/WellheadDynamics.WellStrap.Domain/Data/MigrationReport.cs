using System;
using System.Collections.Generic;
using System.Linq;

namespace WellheadDynamics.WellStrap.Data;

/// <summary>The outcome of upgrading one database. Database is "Host" for the central database, otherwise the tenant's name.</summary>
public record MigrationResult(string Database, bool Succeeded, string? Error);

/// <summary>The outcome of one run of the upgrade command across the central database and every dedicated tenant database.</summary>
public class MigrationReport
{
    public const string HostDatabaseName = "Host";

    private readonly List<MigrationResult> _results = new();

    public IReadOnlyList<MigrationResult> Results => _results;

    public bool HasFailures => _results.Any(r => !r.Succeeded);

    public void Add(MigrationResult result) => _results.Add(result);

    public const string NotShown = "The reason given mentions a password, so it is not shown here.";

    /// <summary>An error message that is safe to print: one that speaks of a password is withheld.</summary>
    public static string Describe(Exception ex)
    {
        // The innermost reason is usually the useful one. Where it says nothing (a refused
        // connection can read "Success" on some systems), the one around it is used.
        var message = ex.Message;
        for (var inner = ex.InnerException; inner != null; inner = inner.InnerException)
        {
            if (!string.IsNullOrWhiteSpace(inner.Message) && inner.Message.Trim() != "Success")
            {
                message = inner.Message;
            }
        }

        // A reason that speaks of a password may be quoting one. It is not text with a known
        // shape, so nothing of it is shown.
        return message.Contains("password", StringComparison.OrdinalIgnoreCase)
               || message.Contains("pwd", StringComparison.OrdinalIgnoreCase)
            ? NotShown
            : message;
    }
}
