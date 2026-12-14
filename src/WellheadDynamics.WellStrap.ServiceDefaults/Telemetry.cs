using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace WellheadDynamics.WellStrap.ServiceDefaults;

/// <summary>
/// Logs, traces and metrics for a dashboard such as Aspire's. They are sent to one place only: the
/// address the host was started with. Aspire gives the host that address when it starts it. Started
/// any other way there is no address, and then nothing here is added and nothing is sent anywhere.
/// </summary>
public static class Telemetry
{
    /// <summary>The standard setting that says where telemetry goes.</summary>
    public const string EndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The name the host goes by in a dashboard.</summary>
    public const string ServiceName = "wellstrap-api";

    /// <summary>Where telemetry is to be sent, or null when no address was given. An empty or blank one is none.</summary>
    public static string? Endpoint(IConfiguration configuration)
    {
        var address = configuration[EndpointSetting];
        return string.IsNullOrWhiteSpace(address) ? null : address.Trim();
    }

    /// <summary>
    /// Adds telemetry when an address was given, and says whether it did. Requests coming in, calls
    /// going out and database commands are traced; the usual request and runtime figures are measured.
    /// </summary>
    public static bool AddWellStrapTelemetry(this IHostApplicationBuilder builder)
    {
        if (Endpoint(builder.Configuration) == null)
        {
            return false;
        }

        // The log events reach these providers from Serilog, which stays the host's logger and goes on
        // writing the console and the file itself. The providers that were here would write the
        // console a second time, so only the telemetry one is kept.
        builder.Logging.ClearProviders();
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation())
            .UseOtlpExporter();

        return true;
    }
}
