using System;
using Microsoft.Extensions.Configuration;

namespace WellheadDynamics.WellStrap.Security;

/// <summary>
/// Sends plain http visitors to https. Sign-in only answers over https, so the web app opened over
/// http can never sign anyone in.
/// </summary>
public static class HttpsOnly
{
    public const string Setting = "App:RedirectHttpToHttps";
    public const string HealthPath = "/health-status";

    /// <summary>
    /// On outside development when the site's own address is https. App:RedirectHttpToHttps=false
    /// turns it off, for a site behind something that already does this and passes requests on as http.
    /// </summary>
    public static bool IsOn(IConfiguration configuration, string? environmentName)
    {
        if (string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var selfUrl = configuration["App:SelfUrl"];
        return selfUrl != null
            && selfUrl.TrimStart().StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && (configuration.GetValue<bool?>(Setting) ?? true);
    }

    /// <summary>
    /// Where to send a request, or null to let it through. The host asked for is kept, so a tenant's
    /// address stays the tenant's; the port is the site's own. The site's question to itself about
    /// its health is let through: it is asked over plain http from the server the site runs on.
    /// </summary>
    public static string? RedirectFor(bool isHttps, string host, string path, string query, string selfUrl)
    {
        if (isHttps || path.StartsWith(HealthPath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var port = Uri.TryCreate(selfUrl.Trim(), UriKind.Absolute, out var self) && !self.IsDefaultPort ? $":{self.Port}" : "";
        return $"https://{host}{port}{path}{query}";
    }
}
