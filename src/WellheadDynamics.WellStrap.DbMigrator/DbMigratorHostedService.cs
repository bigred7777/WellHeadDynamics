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

    public DbMigratorHostedService(IHostApplicationLifetime hostApplicationLifetime, IConfiguration configuration, IHostEnvironment environment)
    {
        _hostApplicationLifetime = hostApplicationLifetime;
        _configuration = configuration;
        _environment = environment;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Outside development the secrets must come from outside, and not be the ones in the public
        // repository. Refused here, before any database is opened.
        var problems = ProductionSettings.Problems(_configuration, _environment.EnvironmentName, SettingsFor.UpgradeCommand);
        if (problems.Count > 0)
        {
            Log.Fatal("The upgrade command will not start outside development with these settings:");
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

            var report = await application
                .ServiceProvider
                .GetRequiredService<WellStrapDbMigrationService>()
                .MigrateAsync();

            foreach (var result in report.Results)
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

            if (report.HasFailures)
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
