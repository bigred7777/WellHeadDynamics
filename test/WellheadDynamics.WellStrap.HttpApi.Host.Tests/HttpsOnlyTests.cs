using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Shouldly;
using WellheadDynamics.WellStrap.Security;
using Xunit;

namespace WellheadDynamics.WellStrap;

/// <summary>
/// A site whose own address is https sends plain http visitors there. Sign-in only answers over
/// https, so the web app opened over http can never sign anyone in.
/// </summary>
public class HttpsOnlyTests
{
    private static IConfiguration Of(string? selfUrl, string? redirect = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["App:SelfUrl"] = selfUrl, ["App:RedirectHttpToHttps"] = redirect
        }).Build();

    [Theory]
    [InlineData("Production", "https://app.example.test", null, true)]
    [InlineData("Staging", "https://app.example.test", null, true)]
    [InlineData("Production", "https://app.example.test", "true", true)]
    [InlineData("Production", "https://app.example.test", "false", false)]
    [InlineData("Production", "http://app.example.test", null, false)]
    [InlineData("Production", null, null, false)]
    [InlineData("Development", "https://localhost:44355", null, false)]
    [InlineData("Development", "https://localhost:44355", "true", false)]
    public void It_is_on_outside_development_when_the_sites_address_is_https_unless_turned_off(
        string environment, string? selfUrl, string? setting, bool on)
    {
        HttpsOnly.IsOn(Of(selfUrl, setting), environment).ShouldBe(on);
    }

    [Theory]
    [InlineData("app.example.test", "/", "", "https://app.example.test/")]
    [InlineData("app.example.test", "/app/wells", "?page=2", "https://app.example.test/app/wells?page=2")]
    [InlineData("acme.app.example.test", "/app/", "", "https://acme.app.example.test/app/")]
    [InlineData("app.example.test", "/.well-known/openid-configuration", "", "https://app.example.test/.well-known/openid-configuration")]
    public void A_plain_http_request_is_sent_to_the_same_place_over_https(string host, string path, string query, string to)
    {
        HttpsOnly.RedirectFor(isHttps: false, host, path, query, "https://app.example.test").ShouldBe(to);
    }

    [Fact]
    public void The_port_is_the_sites_own_when_that_is_not_the_usual_one()
    {
        HttpsOnly.RedirectFor(false, "acme.app.example.test", "/app/", "", "https://app.example.test:8443/")
            .ShouldBe("https://acme.app.example.test:8443/app/");
    }

    [Fact]
    public void A_request_already_over_https_is_left_alone()
    {
        HttpsOnly.RedirectFor(isHttps: true, "app.example.test", "/app/", "", "https://app.example.test").ShouldBeNull();
    }

    /// <summary>The site asks itself how it is over plain http, from the server it runs on.</summary>
    [Theory]
    [InlineData("/health-status")]
    [InlineData("/Health-Status")]
    public void The_sites_own_health_question_is_left_alone(string path)
    {
        HttpsOnly.RedirectFor(false, "app.example.test", path, "", "https://app.example.test").ShouldBeNull();
    }
}
