using System;
using Microsoft.Extensions.Configuration;

namespace WellheadDynamics.WellStrap.Security;

/// <summary>Things that help a developer and have no place on a site others use, unless asked for there.</summary>
public static class ProductionSwitches
{
    private static bool IsDevelopment(string? environmentName) => string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The page that lists every call the API has. On in development. Elsewhere only when
    /// App:Swagger is true; the calls themselves need signing in either way.
    /// </summary>
    public static bool SwaggerIsOn(IConfiguration configuration, string? environmentName) =>
        IsDevelopment(environmentName) || configuration.GetValue<bool>("App:Swagger");

    /// <summary>
    /// Whether sign-in errors are logged with the personal details in them. Only in development, and
    /// there only when App:DisablePII is not true. Elsewhere never, whatever the settings file says.
    /// </summary>
    public static bool ShowsPersonalDetails(IConfiguration configuration, string? environmentName) =>
        IsDevelopment(environmentName) && !configuration.GetValue<bool>("App:DisablePII");
}
