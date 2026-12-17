using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WellheadDynamics.WellStrap.OpenIddict;

namespace WellheadDynamics.WellStrap.Security;

/// <summary>
/// When the site starts it makes sure the database lets the web app sign in from the site's own
/// address (App:SelfUrl), and from tenants' addresses (App:TenantDomainFormat). Without this, a site put on a server with a database made elsewhere
/// refuses its own web app until someone runs the upgrade command with the right address.
/// </summary>
public static class SignInAddressAtStartup
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration? configuration = null)
    {
        using var scope = services.CreateScope();
        var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SignInAddressAtStartup));
        var settings = configuration ?? scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var selfUrl = settings["App:SelfUrl"];
        if (!Uri.TryCreate(selfUrl?.Trim(), UriKind.Absolute, out var site) || (site.Scheme != Uri.UriSchemeHttps && site.Scheme != Uri.UriSchemeHttp))
        {
            return;
        }

        try
        {
            if (await scope.ServiceProvider.GetRequiredService<WebAppSignInAddress>().CorrectAsync(selfUrl!, settings["App:TenantDomainFormat"]))
            {
                log.LogWarning(
                    "The database listed another address for the web app's sign-in. It now lists this site's own, {SelfUrl}.", selfUrl!.Trim());
            }
        }
        catch (Exception refused)
        {
            // A database that cannot be reached or is not made yet is reported by everything else
            // that needs it. The site still starts, so its health page can say what is wrong.
            log.LogWarning(refused, "The web app's sign-in address could not be checked against the database.");
        }
    }
}
