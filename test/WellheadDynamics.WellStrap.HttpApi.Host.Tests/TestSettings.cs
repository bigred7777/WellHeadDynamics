using System.Collections.Generic;
using System.Threading;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>Configuration the host runs with under test.</summary>
public static class TestSettings
{
    public const string ProductDomain = "wellstrap.test";

    public static readonly Dictionary<string, string?> Values = new()
    {
        ["App:SelfUrl"] = "https://" + ProductDomain,
        ["App:TenantDomainFormat"] = "{0}." + ProductDomain,
        ["AuthServer:Authority"] = "https://" + ProductDomain,
        ["OpenIddict:Applications:WellStrap_React:ClientId"] = "WellStrap_React",
        ["OpenIddict:Applications:WellStrap_React:RootUrl"] = "https://" + ProductDomain
    };

    /// <summary>
    /// Settings laid over the usual ones for the host a test is about to start. Set before the
    /// test's first use of the host; it reaches only that test's host.
    /// </summary>
    public static readonly AsyncLocal<Dictionary<string, string?>?> Override = new();
}
