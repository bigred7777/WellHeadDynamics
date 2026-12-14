using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Shouldly;
using WellheadDynamics.WellStrap.Security;
using Xunit;

namespace WellheadDynamics.WellStrap;

/// <summary>What is on in development and off elsewhere unless asked for.</summary>
public class ProductionSwitchesTests
{
    private static IConfiguration Of(string key, string? value) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build();

    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Development", "false", true)]
    [InlineData("Production", null, false)]
    [InlineData("Production", "false", false)]
    [InlineData("Production", "true", true)]
    [InlineData("Staging", null, false)]
    public void The_swagger_page_is_for_development_and_elsewhere_only_when_asked_for(string environment, string? setting, bool on)
    {
        ProductionSwitches.SwaggerIsOn(Of("App:Swagger", setting), environment).ShouldBe(on);
    }

    [Theory]
    [InlineData("Development", "false", true)]
    [InlineData("Development", "true", false)]
    [InlineData("Development", null, true)]
    [InlineData("Production", "false", false)]
    [InlineData("Production", null, false)]
    [InlineData("Staging", "false", false)]
    public void Personal_details_in_sign_in_errors_are_for_development_only_whatever_the_file_says(string environment, string? disablePii, bool shown)
    {
        ProductionSwitches.ShowsPersonalDetails(Of("App:DisablePII", disablePii), environment).ShouldBe(shown);
    }
}
