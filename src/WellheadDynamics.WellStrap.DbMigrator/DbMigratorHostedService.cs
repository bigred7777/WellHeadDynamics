using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WellheadDynamics.WellStrap.Data;
using WellheadDynamics.WellStrap.Settings;
using Serilog;
using Volo.Abp;
using Volo.Abp.Data;

namespace WellheadDynamics.WellStrap.DbMigrator;

public class DbMigratorHostedService : IHostedService
{
    private readonly IHostApplicationLifetime _hostApplicationLifetime;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly UpgradeCommandLine _asked;

    public DbMigratorHostedService(IHostApplicationLifetime hostApplicationLifetime, IConfiguration configuration, IHostEnvironment environment, UpgradeCommandLine asked)
    {
        _asked = asked;
        _hostApplicationLifetime = hostApplicationLifetime;
        _configuration = configuration;
        _environment = environment;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // A word the command does not know is never taken for no word: it would upgrade when a
        // check was meant. Refused before anything else.
        if (_asked.Mode == UpgradeCommandMode.Refused)
        {
            Log.Fatal("{Refusal}", _asked.Refusal);
            System.Environment.ExitCode = 2;
            _hostApplicationLifetime.StopApplication();
            return;
        }

        var checking = _asked.Mode == UpgradeCommandMode.Check;
        var settingsFor = checking ? SettingsFor.CheckCommand : SettingsFor.UpgradeCommand;

        // Outside development the secrets must come from outside, and not be the ones in the public
        // repository. Refused here, before any database is opened.
        var problems = ProductionSettings.Problems(_configuration, _environment.EnvironmentName, settingsFor);
        if (problems.Count > 0)
        {
            Log.Fatal("{Program} will not start outside development with these settings:", ProductionSettings.ProgramName(settingsFor));
            foreach (var problem in problems)
            {
                Log.Fatal(" - {Problem}", problem);
            }

            Log.Fatal("Each setting and how to supply it is in {Guide}.", ProductionSettings.Guide);
            System.Environment.ExitCode = 1;
            _hostApplicationLifetime.StopApplication();
            return;
        }

        using (var application = await AbpApplicationFactory.CreateAsync<WellStrapDbMigratorModule>(options =>
        {
           options.Services.ReplaceConfiguration(_configuration);
           options.UseAutofac();
           options.Services.AddLogging(c => c.AddSerilog());
           options.AddDataMigrationEnvironment();
        }))
        {
            await application.InitializeAsync();

            IReadOnlyList<MigrationResult> results;
            bool failed;
            CheckReport? check = null;

            if (checking)
            {
                Log.Information("Checking every database. Nothing will be changed.");
                check = await application.ServiceProvider.GetRequiredService<WellStrapDbCheckService>().CheckAsync();
                results = check.Results;
                failed = check.HasFailures;
            }
            else
            {
                var report = await application
                    .ServiceProvider
                    .GetRequiredService<WellStrapDbMigrationService>()
                    .MigrateAsync();
                results = report.Results;
                failed = report.HasFailures;
            }

            foreach (var result in results)
            {
                if (result.Succeeded)
                {
                    Log.Information("OK   {Database}", result.Database);
                }
                else
                {
                    Log.Error("FAIL {Database}: {Error}", result.Database, result.Error);
                }
            }

            if (check != null)
            {
                if (check.Note != null)
                {
                    Log.Error("{Note}", check.Note);
                }
                else
                {
                    Log.Information("Shared tenants (in Host): {Count}", check.SharedTenants);
                    Log.Information("Back up: {Databases}", string.Join(", ", check.BackUp));
                }
            }

            if (failed)
            {
                // A non-zero exit code lets a deployment script stop when any database failed.
                System.Environment.ExitCode = 1;
            }

            await application.ShutdownAsync();

            _hostApplicationLifetime.StopApplication();
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
