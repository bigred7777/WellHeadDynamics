using System.Net;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Shouldly;
using WellheadDynamics.WellStrap.OpenIddict;
using WellheadDynamics.WellStrap.Security;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>
/// The address the web app may sign in from is kept in the database. A database made on a
/// developer's machine holds the developer's address, and the site then refuses its own web app.
/// The site puts its own address there when it starts.
/// </summary>
public class WebAppSignInAddressTests : WellStrapHostTestBase
{
    private const string Development = "https://localhost:44355";

    private WebAppSignInAddress Address => GetRequiredService<WebAppSignInAddress>();

    private async Task<HttpStatusCode> StartSignInFromAsync(string host)
    {
        var url = "/connect/authorize?client_id=WellStrap_React&response_type=code&scope=openid%20profile%20email%20roles%20offline_access%20WellStrap"
                  + $"&redirect_uri=https%3A%2F%2F{host}%2Fapp%2Fauth%2Fcallback"
                  + "&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256&state=x";
        return (await NoRedirectClientFor(host).GetAsync(url)).StatusCode;
    }

    [Fact]
    public async Task A_database_holding_another_address_refuses_the_web_app_until_the_site_corrects_it_at_start()
    {
        (await Address.CorrectAsync(Development)).ShouldBeTrue();
        (await StartSignInFromAsync(TestSettings.ProductDomain)).ShouldBe(HttpStatusCode.BadRequest);

        await SignInAddressAtStartup.RunAsync(Factory.Services);

        (await StartSignInFromAsync(TestSettings.ProductDomain)).ShouldBe(HttpStatusCode.Redirect);
        var now = await Address.ReadAsync();
        now.ShouldNotBeNull();
        now.RedirectUris.ShouldBe(new[] { "https://wellstrap.test/app/auth/callback" });
        now.PostLogoutRedirectUris.ShouldBe(new[] { "https://wellstrap.test/app/" });
        now.ClientUri.ShouldBe("https://wellstrap.test/app/");
    }

    [Theory]
    [InlineData("https://wellstrap.test")]
    [InlineData("https://wellstrap.test/")]
    [InlineData("  https://wellstrap.test  ")]
    public async Task An_address_that_is_already_right_is_left_alone(string site)
    {
        (await Address.CorrectAsync(site)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_tenants_address_still_works_after_the_correction()
    {
        await CreateAsync("acme7", Tenants.TenantTier.Shared);
        await Address.CorrectAsync(Development);
        await SignInAddressAtStartup.RunAsync(Factory.Services);

        (await StartSignInFromAsync("acme7." + TestSettings.ProductDomain)).ShouldBe(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Another_site_is_still_refused_after_the_correction()
    {
        await SignInAddressAtStartup.RunAsync(Factory.Services);
        (await StartSignInFromAsync("evil.example")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_database_with_no_web_app_entry_is_left_for_the_upgrade_command()
    {
        (await GetRequiredService<WebAppSignInAddress>().CorrectAsync(Development, clientId: "No_Such_Client")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not an address")]
    public async Task A_site_with_no_usable_address_of_its_own_changes_nothing(string? selfUrl)
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?> { ["App:SelfUrl"] = selfUrl }).Build();
        await SignInAddressAtStartup.RunAsync(Factory.Services, settings);
        (await StartSignInFromAsync(TestSettings.ProductDomain)).ShouldBe(HttpStatusCode.Redirect);
    }

    [Theory]
    [InlineData("https://app.example.test", "{0}.app.example.test", "https://app.example.test")]
    [InlineData("https://app.example.test/", " {0}.app.example.test ", "https://app.example.test")]
    [InlineData("https://app.example.test", null, "https://app.example.test")]
    [InlineData("https://app.example.test", "", "https://app.example.test")]
    [InlineData("https://app.example.test", "no placeholder here", "https://app.example.test")]
    [InlineData("https://localhost:44355", "{0}.dev.localhost:44355", "https://localhost:44355|https://dev.localhost:44355")]
    [InlineData("https://example.test", "{0}.tenants.example.test", "https://example.test|https://tenants.example.test")]
    public void The_addresses_listed_are_the_sites_own_and_the_tenants_parent_when_that_is_another(string site, string? format, string roots)
    {
        WebAppSignInAddress.Roots(site, format).ShouldBe(roots.Split('|'));
    }
}
