using System;
using System.Threading.Tasks;
using WellheadDynamics.WellStrap.Tenancy;
using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// What has to happen before the test harness starts, and after it has stopped. xUnit makes this
/// before the test class and disposes of it after, which is the order the check needs: the scratch
/// database must be there, one migration short of the end, before the application starts on it, and
/// the application must have let go of it before it is dropped.
/// </summary>
public sealed class CheckFixture : IAsyncLifetime
{
    public CheckSettings Settings { get; private set; } = new(null, false, CheckSettings.DefaultWells, null);

    public CheckResult Result { get; private set; } = new(null);

    public StepRunner Steps { get; private set; } = null!;

    /// <summary>The database the check made. Null when the check is not on SQL Server.</summary>
    public ScratchDatabase? Scratch { get; private set; }

    private string? _serverVersion;
    private bool _mayHaveCreated;

    public async Task InitializeAsync()
    {
        Steps = new StepRunner(Result);
        try
        {
            Settings = CheckSettings.Read();
        }
        catch (Exception refused)
        {
            Result.Failed("Read the settings", refused);
            Steps.Stop();
            return;
        }

        Result = new CheckResult(Settings.ConnectionString);
        Steps = new StepRunner(Result);
        if (Settings.ConnectionString == null)
        {
            return;
        }

        var scratch = ScratchDatabase.OnSqlServer(Settings.ConnectionString);
        Scratch = scratch;
        await Steps.RunAsync("Refuse or create", async () =>
        {
            if (await scratch.ExistsAsync())
            {
                throw new InvalidOperationException(
                    $"A database named {Settings.DatabaseName} is already there. The check only uses a database it creates, so it has touched nothing. Name one that does not exist.");
            }

            return $"{Settings.DatabaseName} was not there";
        });
        await Steps.RunAsync("Migrate to just before dated interests", async () =>
        {
            var stopAt = ScratchDatabase.Before(scratch.Migrations(), ScratchDatabase.StopBefore);
            _mayHaveCreated = true;
            await scratch.MigrateToAsync(stopAt);
            _serverVersion = scratch.ServerVersion();
            return stopAt;
        });

        if (!Steps.Stopped)
        {
            // From here the harness, which starts after this returns, works on the scratch database.
            TestDatabaseMode.SqlServerConnectionString = Settings.ConnectionString;
        }
    }

    /// <summary>Writes the result as it stands and returns the file's path.</summary>
    public string WriteResult() => Result.Write(AppContext.BaseDirectory, Settings, _serverVersion, DateTime.Now);

    public async Task DisposeAsync()
    {
        TestDatabaseMode.SqlServerConnectionString = null;
        if (Scratch == null)
        {
            return;
        }

        try
        {
            if (!_mayHaveCreated)
            {
                return;
            }

            try
            {
                if (await Scratch.ExistsAsync())
                {
                    await Scratch.DropAsync();
                    Result.Passed("Drop the database", Settings.DatabaseName);
                }
                else
                {
                    Result.Passed("Drop the database", "it was never created, so there was nothing to drop");
                }
            }
            catch (Exception why)
            {
                Result.Failed($"Drop the database (it is still there: {Settings.DatabaseName}; drop it by hand)", why);
                throw;
            }
            finally
            {
                WriteResult();
            }
        }
        finally
        {
            Scratch.Dispose();
        }
    }
}
