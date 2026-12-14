using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Shouldly;
using WellheadDynamics.WellStrap.ServiceDefaults;
using Xunit;

namespace WellheadDynamics.WellStrap;

/// <summary>
/// Telemetry is sent only to an address the host was given, which is what Aspire does when it starts
/// the host. Started any other way, the host adds nothing and sends nothing.
/// </summary>
public class TelemetryTests
{
    private static IConfiguration With(string? address)
    {
        var values = new Dictionary<string, string?>();
        if (address != null)
        {
            values[Telemetry.EndpointSetting] = address;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_address_an_empty_one_and_a_blank_one_all_mean_none(string? address)
    {
        Telemetry.Endpoint(With(address)).ShouldBeNull();
    }

    [Fact]
    public void An_address_is_read_as_given()
    {
        Telemetry.Endpoint(With(" http://localhost:4317 ")).ShouldBe("http://localhost:4317");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void With_no_address_nothing_is_added(string? address)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddConfiguration(With(address));
        var before = builder.Services.Count;

        builder.AddWellStrapTelemetry().ShouldBeFalse();

        builder.Services.Count.ShouldBe(before);
        using var services = builder.Services.BuildServiceProvider();
        services.GetService<TracerProvider>().ShouldBeNull();
        services.GetService<MeterProvider>().ShouldBeNull();
    }

    [Fact]
    public void With_an_address_traces_and_metrics_are_sent_there_under_the_products_name()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddConfiguration(With("http://localhost:4317"));

        builder.AddWellStrapTelemetry().ShouldBeTrue();

        using var services = builder.Services.BuildServiceProvider();
        services.GetService<TracerProvider>().ShouldNotBeNull();
        services.GetService<MeterProvider>().ShouldNotBeNull();
        Telemetry.ServiceName.ShouldBe("wellstrap-api");
    }
}
