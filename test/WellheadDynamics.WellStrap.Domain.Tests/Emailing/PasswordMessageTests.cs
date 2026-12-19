using System;
using System.Linq;
using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.Emailing;

/// <summary>The one message the product sends, and the link in it.</summary>
public class PasswordMessageTests
{
    private const string Link = "https://caprock.app.example.test/Account/ResetPassword?userId=3f2a&resetToken=CfDJ8%2Babc%3D";

    [Fact]
    public void Both_forms_say_who_it_is_for_where_and_how_long_the_link_lasts()
    {
        var message = PasswordMessage.Compose("r.castillo", "caprock", Link);

        message.Subject.ShouldBe("Choose a new WellStrap password");
        foreach (var form in new[] { message.Html, message.Text })
        {
            form.ShouldContain("r.castillo");
            form.ShouldContain("caprock");
            form.ShouldContain("2 hours");
            form.ShouldContain("only once");
            form.ShouldContain("If you did not ask for this, ignore this message");
        }

        message.Text.Split('\n').Select(line => line.Trim()).ShouldContain(Link, "the link is on a line of its own, unbroken");
        message.Html.ShouldContain($"href=\"{Link.Replace("&", "&amp;")}\"");
    }

    [Fact]
    public void The_time_said_is_the_time_tokens_last()
    {
        PasswordMessage.ResetTokensLast.ShouldBe(TimeSpan.FromHours(2));
    }

    [Fact]
    public void Names_are_escaped_in_the_html_form_and_plain_in_the_text_form()
    {
        var message = PasswordMessage.Compose("a<b>&\"c\"", "Smith & <Sons>", Link);

        message.Html.ShouldContain("a&lt;b&gt;&amp;&quot;c&quot;");
        message.Html.ShouldContain("Smith &amp; &lt;Sons&gt;");
        message.Html.ShouldNotContain("<b>&");
        message.Html.ShouldNotContain("<Sons>");
        message.Text.ShouldContain("a<b>&\"c\"");
        message.Text.ShouldContain("Smith & <Sons>");
    }

    [Fact]
    public void It_loads_nothing_and_points_nowhere_but_the_link()
    {
        var message = PasswordMessage.Compose("r.castillo", "caprock", Link);

        message.Html.ShouldNotContain("<img", Case.Insensitive);
        message.Html.ShouldNotContain("<script", Case.Insensitive);
        message.Html.ShouldNotContain("<link", Case.Insensitive);
        var addresses = Regex.Matches(message.Html + message.Text, @"https?://[^\s""<]+").Select(found => found.Value.Replace("&amp;", "&")).Distinct();
        addresses.ShouldBe(new[] { Link });
    }

    [Fact]
    public void The_test_message_names_the_site()
    {
        var message = PasswordMessage.Test("https://app.example.test");

        message.Subject.ShouldBe("WellStrap can send mail");
        message.Html.ShouldContain("https://app.example.test");
        message.Text.ShouldContain("https://app.example.test");
        message.Text.ShouldContain("Mail from this site is working");
    }
}

public class ResetLinkTests
{
    private static readonly Guid User = Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6");

    [Fact]
    public void A_host_side_user_is_sent_to_the_sites_own_address()
    {
        ResetLink.For("https://app.example.test", "{0}.app.example.test", null, User, "abc")
            .ShouldBe("https://app.example.test/Account/ResetPassword?userId=3fa85f64-5717-4562-b3fc-2c963f66afa6&resetToken=abc");
    }

    [Fact]
    public void A_tenants_user_is_sent_to_the_tenants_address()
    {
        ResetLink.For("https://app.example.test/", "{0}.app.example.test", "caprock", User, "abc")
            .ShouldBe("https://caprock.app.example.test/Account/ResetPassword?userId=3fa85f64-5717-4562-b3fc-2c963f66afa6&resetToken=abc");
    }

    [Fact]
    public void The_scheme_follows_the_sites_and_the_port_is_the_formats()
    {
        ResetLink.For("https://localhost:44355", "{0}.dev.localhost:44355", "test-tenant", User, "abc")
            .ShouldStartWith("https://test-tenant.dev.localhost:44355/Account/ResetPassword?");
        ResetLink.For("http://localhost:5000", "{0}.dev.localhost:5000", "t", User, "abc")
            .ShouldStartWith("http://t.dev.localhost:5000/Account/ResetPassword?");
    }

    [Fact]
    public void The_token_and_the_way_back_are_encoded()
    {
        var link = ResetLink.For("https://app.example.test", null, null, User, "a+b/c==", "/connect/authorize?client_id=WellStrap_React&x=1", "#top");

        link.ShouldContain("resetToken=a%2Bb%2Fc%3D%3D");
        link.ShouldContain("returnUrl=%2Fconnect%2Fauthorize%3Fclient_id%3DWellStrap_React%26x%3D1");
        link.ShouldContain("returnUrlHash=%23top");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no placeholder")]
    public void A_tenant_with_no_usable_format_falls_back_to_the_sites_address(string? format)
    {
        ResetLink.For("https://app.example.test", format, "caprock", User, "abc").ShouldStartWith("https://app.example.test/Account/ResetPassword?");
    }
}
