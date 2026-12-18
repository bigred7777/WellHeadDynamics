using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using WellheadDynamics.WellStrap.HealthChecks;
using WellheadDynamics.WellStrap.ServiceDefaults;
using WellheadDynamics.WellStrap.Settings;

namespace WellheadDynamics.WellStrap;

public class Program
{
    public async static Task<int> Main(string[] args)
    {
        Log.Logger = new LoggerConfiguration()
            // A file for each day, a fortnight kept: the same as the settings file asks for once it is read.
            .WriteTo.Async(c => c.File("Logs/logs-.txt", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14))
            .WriteTo.Async(c => c.Console())
            .CreateBootstrapLogger();

        try
        {
            Log.Information("Starting WellheadDynamics.WellStrap.HttpApi.Host.");
            var builder = WebApplication.CreateBuilder(args);

            // Outside development the secrets must come from outside, and not be the ones in the
            // public repository. Refused here, before anything is started on them.
            builder.Host.AddAppSettingsSecretsJson();
            var problems = ProductionSettings.Problems(builder.Configuration, builder.Environment.EnvironmentName, SettingsFor.Site);
            if (problems.Count > 0)
            {
                Log.Fatal("The site will not start outside development with these settings:");
                foreach (var problem in problems)
                {
                    Log.Fatal(" - {Problem}", problem);
                }

                Log.Fatal("Each setting and how to supply it is in {Guide}.", ProductionSettings.Guide);
                return 1;
            }

            // Only when the host was started with an address to send telemetry to, as Aspire does.
            // Otherwise this adds nothing, and logging is exactly as it was.
            var telemetry = builder.AddWellStrapTelemetry();
            builder.Host
                .UseAutofac()
                .UseSerilog((context, services, loggerConfiguration) =>
                {
                    HealthQuestions.Quieten(loggerConfiguration, context.HostingEnvironment.EnvironmentName)
                        .ReadFrom.Configuration(context.Configuration)
                        .ReadFrom.Services(services)
                        .WriteTo.Async(c => c.AbpStudio(services));
                }, writeToProviders: telemetry);
            await builder.AddApplicationAsync<WellStrapHttpApiHostModule>();
            var app = builder.Build();
            await app.InitializeApplicationAsync();
            await app.RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            if (ex is HostAbortedException)
            {
                throw;
            }

            Log.Fatal(ex, "Host terminated unexpectedly!");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
