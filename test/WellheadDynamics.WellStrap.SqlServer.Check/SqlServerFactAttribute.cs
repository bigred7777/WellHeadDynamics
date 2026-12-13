using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// A test that runs only when the check has been told where SQL Server is, or told to run the parts
/// that need none. In an ordinary test run it is reported as skipped and connects to nothing.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        Skip = SkipReason(CheckSettings.Read());
    }

    public static string? SkipReason(CheckSettings settings) =>
        settings.ShouldRun
            ? null
            : $"Set {CheckSettings.ConnectionVariable} to a connection string for a database that does not exist yet to run this check on SQL Server. "
              + "See \"Checking on SQL Server\" in docs/operations/first-run.md.";
}
