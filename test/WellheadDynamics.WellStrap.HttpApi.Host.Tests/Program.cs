using System;
using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WellheadDynamics.WellStrap.Host;

// The host under test: the real host module plus the SQLite-file test setup.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    EnvironmentName = Environments.Development,
    ApplicationName = typeof(WellheadDynamics.WellStrap.WellStrapHttpApiHostModule).Assembly.GetName().Name,
    ContentRootPath = HostProject.FindDirectory()
});
builder.Host.UseAutofac();
builder.Configuration.AddInMemoryCollection(TestSettings.Values);
if (TestSettings.Override.Value is { } laidOver)
{
    builder.Configuration.AddInMemoryCollection(laidOver);
}
await builder.AddApplicationAsync<WellStrapHostTestModule>();
var app = builder.Build();
await app.InitializeApplicationAsync();
await app.RunAsync();

public partial class Program
{
}

namespace WellheadDynamics.WellStrap.Host
{
    public static class HostProject
    {
        public const string Name = "WellheadDynamics.WellStrap.HttpApi.Host";

        /// <summary>Walks up from the test output folder to the solution, then into the host project.</summary>
        public static string FindDirectory()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, "src", Name);
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            throw new InvalidOperationException($"Could not find the {Name} project folder.");
        }
    }
}
