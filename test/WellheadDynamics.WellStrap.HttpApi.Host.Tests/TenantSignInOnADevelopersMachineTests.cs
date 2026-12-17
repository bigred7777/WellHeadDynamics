using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.OpenIddict;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>
/// On a developer's machine the site is at localhost and tenants are at name.dev.localhost, so the
/// tenants' addresses are not subdomains of the site's own. The sign-in server accepts a tenant's
/// address only as a subdomain of an address the database lists, so the database must list the
/// tenants' parent address as well as the site's.
/// </summary>
public class TenantSignInOnADevelopersMachineTests : WellStrapHostTestBase
{
    public TenantSignInOnADevelopersMachineTests()
    {
        TestSettings.Override.Value = new Dictionary<string, string?>
        {
            ["App:SelfUrl"] = "https://localhost:44355",
            ["App:TenantDomainFormat"] = "{0}.dev.localhost:44355",
            ["AuthServer:Authority"] = "https://localhost:44355",
            ["OpenIddict:Applications:WellStrap_React:RootUrl"] = "https://localhost:44355"
        };
    }

    private async Task<HttpStatusCode> StartSignInFromAsync(string host)
    {
        var url = "/connect/authorize?client_id=WellStrap_React&response_type=code&scope=openid%20profile%20email%20roles%20offline_access%20WellStrap"
                  + $"&redirect_uri={System.Uri.EscapeDataString($"https://{host}/app/auth/callback")}"
                  + "&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256&state=x";
        return (await NoRedirectClientFor(host).GetAsync(url)).StatusCode;
    }

    [Fact]
    public async Task A_tenant_can_start_sign_in_at_its_own_address()
    {
        await CreateAsync("test-tenant", TenantTier.Shared);
        (await StartSignInFromAsync("test-tenant.dev.localhost:44355")).ShouldBe(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task The_host_side_can_start_sign_in_at_the_sites_own_address()
    {
        (await StartSignInFromAsync("localhost:44355")).ShouldBe(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Another_site_is_refused()
    {
        (await StartSignInFromAsync("evil.example")).ShouldBe(HttpStatusCode.BadRequest);
        (await StartSignInFromAsync("test-tenant.evil.localhost:44355")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_database_lists_the_sites_address_and_the_tenants_parent_address()
    {
        await StartSignInFromAsync("localhost:44355");
        var held = await GetRequiredService<WebAppSignInAddress>().ReadAsync();
        held.ShouldNotBeNull();
        held.RedirectUris.ShouldBe(new[] { "https://localhost:44355/app/auth/callback", "https://dev.localhost:44355/app/auth/callback" });
        held.PostLogoutRedirectUris.ShouldBe(new[] { "https://localhost:44355/app/", "https://dev.localhost:44355/app/" });
        held.ClientUri.ShouldBe("https://localhost:44355/app/");
    }

    /// <summary>
    /// Making a tenant fills in the tenant's starting records, and that used to write the web app's
    /// addresses again from the settings file, undoing what the site did at start.
    /// </summary>
    [Fact]
    public async Task Making_a_tenant_leaves_the_addresses_as_they_were()
    {
        await StartSignInFromAsync("localhost:44355");
        var before = await GetRequiredService<WebAppSignInAddress>().ReadAsync();

        await CreateAsync("later", TenantTier.Shared);

        var after = await GetRequiredService<WebAppSignInAddress>().ReadAsync();
        after!.RedirectUris.ShouldBe(before!.RedirectUris);
        after.PostLogoutRedirectUris.ShouldBe(before.PostLogoutRedirectUris);
        (await StartSignInFromAsync("later.dev.localhost:44355")).ShouldBe(HttpStatusCode.Redirect);
        (await StartSignInFromAsync("localhost:44355")).ShouldBe(HttpStatusCode.Redirect);
    }
}
