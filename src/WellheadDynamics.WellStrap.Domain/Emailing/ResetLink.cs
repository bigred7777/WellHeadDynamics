using System;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>
/// The address a forgotten-password link opens at. A tenant's user is sent to the tenant's own
/// address, where their account is; a host-side user to the site's. Sent to the wrong side, the
/// link would open a page that cannot find the account.
/// </summary>
public static class ResetLink
{
    public const string Page = "/Account/ResetPassword";

    public static string For(
        string selfUrl, string? tenantDomainFormat, string? tenantName, Guid userId, string resetToken,
        string? returnUrl = null, string? returnUrlHash = null)
    {
        var root = selfUrl.Trim().TrimEnd('/');
        var format = tenantDomainFormat?.Trim();
        if (!string.IsNullOrEmpty(tenantName) && !string.IsNullOrEmpty(format) && format.Contains("{0}"))
        {
            // The site's scheme, the tenants' host and port.
            var scheme = root.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "http" : "https";
            root = $"{scheme}://{format.Replace("{0}", tenantName)}";
        }

        var link = $"{root}{Page}?userId={userId:D}&resetToken={Uri.EscapeDataString(resetToken)}";
        if (!string.IsNullOrEmpty(returnUrl))
        {
            link += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
        }

        if (!string.IsNullOrEmpty(returnUrlHash))
        {
            link += $"&returnUrlHash={Uri.EscapeDataString(returnUrlHash)}";
        }

        return link;
    }
}
