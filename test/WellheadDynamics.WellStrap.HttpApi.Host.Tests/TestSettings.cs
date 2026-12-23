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
        ["OpenIddict:Applications:WellStrap_React:RootUrl"] = "https://" + ProductDomain,
        // Mail is "set up" in the test host. Nothing is sent: the sender is a recording one.
        ["Email:Provider"] = "Smtp",
        ["Email:FromAddress"] = "no-reply@wellstrap.test",
        ["Email:Smtp:Host"] = "smtp.wellstrap.test",
        // No worker sends scheduled mail behind a test's back. A test that wants a turn takes one.
        ["ScheduledMail:Worker"] = "false"
    };

    /// <summary>
    /// Settings laid over the usual ones for the host a test is about to start. Set before the
    /// test's first use of the host; it reaches only that test's host.
    /// </summary>
    public static readonly AsyncLocal<Dictionary<string, string?>?> Override = new();
}
