using System;
using System.IO;
using Aspire.Hosting;

namespace WellheadDynamics.WellStrap.AppHost;

/// <summary>
/// What starting the product with Aspire starts. The API host and the React watcher start; the
/// migrator is listed and waits for a person to start it, because it changes the database. Each
/// project reads its own settings as it always has: nothing here holds a connection string.
/// </summary>
public static class AppModel
{
    public const string Solution = "WellheadDynamics.WellStrap.slnx";

    /// <summary>The health address the API host already answers on. See App:HealthCheckUrl in its settings.</summary>
    public const string HealthPath = "/health-status";

    /// <summary>The script in react/package.json that rebuilds the app into the host as files change.</summary>
    public const string ReactScript = "dev";

    /// <summary>Aspire's own setting that stops its dashboard sending Microsoft figures on how it is used.</summary>
    public const string DashboardUsageOptOut = "ASPIRE_DASHBOARD_TELEMETRY_OPTOUT";

    /// <summary>
    /// Aspire's dashboard reports how it is used to Microsoft unless told not to. That is separate
    /// from the product's own logs and traces, which never leave the dashboard. Here it is told not
    /// to, before anything starts, unless whoever is starting it has already set the choice.
    /// </summary>
    public static void KeepDashboardUsageHome()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DashboardUsageOptOut)))
        {
            Environment.SetEnvironmentVariable(DashboardUsageOptOut, "true");
        }
    }

    public static string ApiProject(string root) =>
        Path.Combine(root, "src", "WellheadDynamics.WellStrap.HttpApi.Host", "WellheadDynamics.WellStrap.HttpApi.Host.csproj");

    public static string MigratorProject(string root) =>
        Path.Combine(root, "src", "WellheadDynamics.WellStrap.DbMigrator", "WellheadDynamics.WellStrap.DbMigrator.csproj");

    public static string ReactFolder(string root) => Path.Combine(root, "react");

    /// <summary>The repository's folder, found by walking up from where the AppHost is, not from the current folder.</summary>
    public static string RepositoryRoot(string from)
    {
        for (var folder = new DirectoryInfo(from); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, Solution)))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"{Solution} was not found in {from} or any folder above it, so the projects to start cannot be found.");
    }

    public static void Add(IDistributedApplicationBuilder builder, string root)
    {
        // On its usual address, from its own launch profile, so sign-in and the React app find it.
        // Aspire would put itself on that address and move the host elsewhere; here the host keeps
        // listening on it itself, exactly as it does when started without Aspire.
        builder.AddDotnetProject("api", ApiProject(root))
            .WithEndpoint("https", endpoint => endpoint.IsProxied = false)
            .WithHttpHealthCheck(HealthPath);

        // No address of its own: the API host serves what this builds.
        builder.AddJavaScriptApp("react", ReactFolder(root), ReactScript);

        // Changes the database, so it is never started for you. Start it from the dashboard when
        // you mean to, after a backup where the guide calls for one.
        builder.AddDotnetProject("migrator", MigratorProject(root))
            .WithExplicitStart();
    }
}
