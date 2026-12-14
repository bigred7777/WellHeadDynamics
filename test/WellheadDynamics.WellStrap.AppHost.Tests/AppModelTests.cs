using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.AppHost;

/// <summary>What starting the product with Aspire starts, and what it leaves for a person to start.</summary>
public class AppModelTests
{
    private static readonly string Root = AppModel.RepositoryRoot(AppContext.BaseDirectory);

    private static IDistributedApplicationBuilder Built()
    {
        var builder = DistributedApplication.CreateBuilder(Array.Empty<string>());
        AppModel.Add(builder, Root);
        return builder;
    }

    private static IResource Named(IDistributedApplicationBuilder builder, string name) =>
        builder.Resources.Single(x => x.Name == name);

    [Fact]
    public void It_names_the_api_the_react_watcher_and_the_migrator_and_nothing_else()
    {
        // Aspire adds helpers of its own beside these: one build step, a rebuilder for each project
        // and an installer for the React folder's packages. Anything else would be something added here.
        var helpers = new[] { "__dotnet-project-build", "api-rebuilder", "migrator-rebuilder", "react-installer" };
        Built().Resources.Select(x => x.Name).Except(helpers).OrderBy(x => x).ShouldBe(new[] { "api", "migrator", "react" });
    }

    /// <summary>
    /// Starting everything must not change a database. The migrator is there to be started by a
    /// person who has chosen to, and has taken a backup if one is called for.
    /// </summary>
    [Fact]
    public void The_migrator_waits_to_be_started_by_hand_and_nothing_waits_for_it()
    {
        var builder = Built();
        var migrator = Named(builder, "migrator");

        migrator.Annotations.OfType<ExplicitStartupAnnotation>().ShouldNotBeEmpty();
        Named(builder, "api").Annotations.OfType<ExplicitStartupAnnotation>().ShouldBeEmpty();
        Named(builder, "react").Annotations.OfType<ExplicitStartupAnnotation>().ShouldBeEmpty();
        builder.Resources.SelectMany(x => x.Annotations.OfType<WaitAnnotation>())
            .ShouldAllBe(x => x.Resource.Name != "migrator", "nothing may wait for the migrator");
        Named(builder, "api").Annotations.OfType<WaitAnnotation>()
            .ShouldAllBe(x => x.Resource.Name == "__dotnet-project-build", "the API waits only for its own build");
    }

    [Fact]
    public void The_apis_health_is_read_from_the_address_the_host_already_has()
    {
        Named(Built(), "api").Annotations.OfType<HealthCheckAnnotation>().ShouldNotBeEmpty();

        var settings = Path.Combine(Root, "src", "WellheadDynamics.WellStrap.HttpApi.Host", "appsettings.json");
        using var json = JsonDocument.Parse(File.ReadAllText(settings));
        json.RootElement.GetProperty("App").GetProperty("HealthCheckUrl").GetString().ShouldBe(AppModel.HealthPath);
    }

    /// <summary>
    /// Aspire would otherwise stand in front of the host on its address and move the host to a port
    /// of its choosing. The host is left listening on its own address itself, as it does without Aspire.
    /// </summary>
    [Fact]
    public void The_api_listens_on_its_own_usual_address_with_nothing_put_in_front_of_it()
    {
        var endpoints = Named(Built(), "api").Annotations.OfType<EndpointAnnotation>().ToList();
        endpoints.ShouldNotBeEmpty();
        endpoints.ShouldAllBe(x => !x.IsProxied);
        endpoints.Single(x => x.UriScheme == "https").Port.ShouldBe(44355);
    }

    [Fact]
    public void It_holds_no_connection_string_and_hands_none_to_anything()
    {
        var builder = Built();
        builder.Resources.OfType<IResourceWithConnectionString>().ShouldBeEmpty();
        builder.Configuration.GetSection("ConnectionStrings").GetChildren().ShouldBeEmpty();
    }

    [Fact]
    public void Everything_it_starts_is_where_it_says()
    {
        File.Exists(AppModel.ApiProject(Root)).ShouldBeTrue(AppModel.ApiProject(Root));
        File.Exists(AppModel.MigratorProject(Root)).ShouldBeTrue(AppModel.MigratorProject(Root));
        File.Exists(Path.Combine(AppModel.ReactFolder(Root), "package.json")).ShouldBeTrue();
        File.ReadAllText(Path.Combine(AppModel.ReactFolder(Root), "package.json")).ShouldContain($"\"{AppModel.ReactScript}\":");
    }

    [Fact]
    public void The_repository_is_found_from_the_apphosts_own_folder_whatever_the_current_one_is()
    {
        var was = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(Path.GetTempPath());
            var root = AppModel.RepositoryRoot(AppContext.BaseDirectory);
            File.Exists(Path.Combine(root, "WellheadDynamics.WellStrap.slnx")).ShouldBeTrue();
            root.ShouldBe(Root);
        }
        finally
        {
            Directory.SetCurrentDirectory(was);
        }
    }

    [Fact]
    public void A_folder_outside_the_repository_is_said_so_plainly()
    {
        Should.Throw<InvalidOperationException>(() => AppModel.RepositoryRoot(Path.GetPathRoot(Path.GetTempPath())!))
            .Message.ShouldContain("WellheadDynamics.WellStrap.slnx");
    }

    /// <summary>
    /// Aspire's dashboard sends Microsoft figures on how the dashboard is used unless told not to.
    /// Started from here it is told not to, unless the person starting it has said otherwise.
    /// </summary>
    [Fact]
    public void The_dashboards_own_usage_figures_stay_home_unless_the_person_has_chosen()
    {
        var was = Environment.GetEnvironmentVariable(AppModel.DashboardUsageOptOut);
        try
        {
            Environment.SetEnvironmentVariable(AppModel.DashboardUsageOptOut, null);
            AppModel.KeepDashboardUsageHome();
            Environment.GetEnvironmentVariable(AppModel.DashboardUsageOptOut).ShouldBe("true");

            Environment.SetEnvironmentVariable(AppModel.DashboardUsageOptOut, "false");
            AppModel.KeepDashboardUsageHome();
            Environment.GetEnvironmentVariable(AppModel.DashboardUsageOptOut).ShouldBe("false");
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppModel.DashboardUsageOptOut, was);
        }
    }
}
