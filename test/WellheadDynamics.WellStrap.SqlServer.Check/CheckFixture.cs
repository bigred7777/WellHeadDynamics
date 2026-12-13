using System;
using System.Threading.Tasks;
using WellheadDynamics.WellStrap.Tenancy;
using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// What has to happen before the test harness starts, and after it has stopped. xUnit makes this
/// before the test class and disposes of it after, which is the order the check needs: the scratch
/// database must be there, at the right migration, before the application starts on it, and the
/// application must have let go of it before it is dropped.
/// </summary>
public sealed class CheckFixture : IAsyncLifetime
{
    public CheckSettings Settings { get; private set; } = new(null, false, CheckSettings.DefaultWells, null);

    public CheckResult Result { get; private set; } = new(null);

    /// <summary>Set when the steps before the harness could not all be done. The test then only writes the result.</summary>
    public bool StoppedEarly { get; private set; }

    public async Task InitializeAsync()
    {
        try
        {
            Settings = CheckSettings.Read();
        }
        catch (Exception refused)
        {
            Result.Failed("Read the settings", refused);
            StoppedEarly = true;
            return;
        }

        Result = new CheckResult(Settings.ConnectionString);
        if (Settings.ConnectionString != null)
        {
            StoppedEarly = !await BeforeTheHarnessAsync();
        }
    }

    /// <summary>The steps on SQL Server that come before the application starts. Filled in by the SQL Server steps.</summary>
    private Task<bool> BeforeTheHarnessAsync() => Task.FromResult(true);

    public Task DisposeAsync()
    {
        TestDatabaseMode.SqlServerConnectionString = null;
        return Task.CompletedTask;
    }
}
