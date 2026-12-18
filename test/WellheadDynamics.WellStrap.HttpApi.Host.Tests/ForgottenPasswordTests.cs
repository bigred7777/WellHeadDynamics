using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Shouldly;
using WellheadDynamics.WellStrap.Emailing;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

public abstract class AccountFlowTestBase : WellStrapHostTestBase
{
    protected const string Domain = TestSettings.ProductDomain;
    protected const string OldPassword = "1q2w3E*";
    protected const string NewPassword = "N3w-Passw0rd!";

    protected RecordingEmailSender Mail => GetRequiredService<RecordingEmailSender>();

    protected static string Token(string page) =>
        Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    protected static string Hidden(string page, string name) =>
        WebUtility.HtmlDecode(Regex.Match(page, $"name=\"{name}\"[^>]*value=\"([^\"]*)\"|value=\"([^\"]*)\"[^>]*name=\"{name}\"").Groups.Values.Skip(1).First(g => g.Success).Value);

    /// <summary>Asks for a link the way a person does: opens the page, types the address, presses the button.</summary>
    protected async Task<HttpResponseMessage> AskAsync(HttpClient client, string email)
    {
        var page = await client.GetStringAsync("/Account/ForgotPassword");
        var answer = await client.PostAsync("/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email, ["__RequestVerificationToken"] = Token(page)
        }));

        // The message is sent after the person is answered. The test waits for it; the person does not.
        await GetRequiredService<MailOutbox>().IdleAsync();
        return answer;
    }

    protected static string LinkIn(RecordingEmailSender.Kept message) =>
        message.Text.Split('\n').Select(line => line.Trim()).Single(line => line.StartsWith("https://"));

    protected async Task<bool> CanSignInAsync(string host, string userName, string password)
    {
        var client = ClientFor(host);
        var page = await client.GetStringAsync("/Account/Login");
        var answer = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["LoginInput.UserNameOrEmailAddress"] = userName, ["LoginInput.Password"] = password,
            ["Action"] = "Login", ["__RequestVerificationToken"] = Token(page)
        }));
        var html = await answer.Content.ReadAsStringAsync();
        return !html.Contains("data-ws-page=\"login\"");
    }
}

/// <summary>
/// A user who has forgotten their password asks for a link by mail, follows it at their own
/// address and chooses a new one. The page never tells a stranger whether an address has an account.
/// </summary>
public class ForgottenPasswordTests : AccountFlowTestBase
{
    [Fact]
    public async Task A_tenants_user_gets_one_message_with_a_link_at_their_own_address_and_can_choose_a_new_password()
    {
        await CreateAsync("caprock", TenantTier.Shared);
        var host = $"caprock.{Domain}";
        var client = ClientFor(host);

        var answer = await AskAsync(client, "admin@caprock.test");
        (await answer.Content.ReadAsStringAsync()).ShouldContain("data-ws-page=\"password-reset-link-sent\"");

        var message = Mail.Sent.ShouldHaveSingleItem();
        message.To.ShouldBe("admin@caprock.test");
        message.Subject.ShouldBe(PasswordMessage.Subject);
        message.Html.ShouldContain("caprock");
        var link = new Uri(LinkIn(message));
        link.Host.ShouldBe(host);
        link.Scheme.ShouldBe("https");
        link.AbsolutePath.ShouldBe("/Account/ResetPassword");

        var form = await client.GetStringAsync(link.PathAndQuery);
        form.ShouldContain("data-ws-page=\"reset-password\"");
        form.ShouldContain("name=\"Password\"");

        var saved = await client.PostAsync(link.PathAndQuery, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserId"] = Hidden(form, "UserId"), ["ResetToken"] = Hidden(form, "ResetToken"),
            ["Password"] = NewPassword, ["ConfirmPassword"] = NewPassword, ["__RequestVerificationToken"] = Token(form)
        }));
        (await saved.Content.ReadAsStringAsync()).ShouldNotContain("data-ws-error");

        (await CanSignInAsync(host, "admin", NewPassword)).ShouldBeTrue();
        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_host_user_gets_a_link_at_the_sites_address()
    {
        await AskAsync(ClientFor(Domain), WellStrapConsts.AdminEmailDefaultValue);

        var message = Mail.Sent.ShouldHaveSingleItem();
        new Uri(LinkIn(message)).Host.ShouldBe(Domain);
        message.Text.ShouldContain($"your account at {PasswordMessage.HostSide}.");
    }

    [Fact]
    public async Task An_unknown_address_a_known_one_and_a_failed_send_answer_the_same()
    {
        await CreateAsync("same", TenantTier.Shared);
        var host = $"same.{Domain}";

        async Task<(HttpStatusCode Status, string? Location, string Page)> AnswerAsync(string email)
        {
            var first = await AskAsync(NoRedirectClientFor(host), email);
            var landed = await AskAsync(ClientFor(host), email);
            var page = Regex.Replace(await landed.Content.ReadAsStringAsync(), "name=\"__RequestVerificationToken\"[^>]*>", "");
            return (first.StatusCode, first.Headers.Location?.ToString(), page);
        }

        var known = await AnswerAsync("admin@same.test");
        var unknown = await AnswerAsync("nobody@same.test");
        Mail.Throws = new MailNotSentException(MailFaultKind.KeyOrSignInRefused, "401 refused");
        var failed = await AnswerAsync("admin@same.test");
        Mail.Throws = new InvalidOperationException("something else broke");
        var broke = await AnswerAsync("admin@same.test");

        known.Status.ShouldBe(HttpStatusCode.Redirect);
        known.Location.ShouldNotBeNull().ShouldContain("PasswordResetLinkSent");
        known.Page.ShouldContain("data-ws-page=\"password-reset-link-sent\"");
        unknown.ShouldBe(known);
        failed.ShouldBe(known);
        broke.ShouldBe(known);
    }

    /// <summary>
    /// How long the person waits must not say whether the address has an account: an unknown one
    /// answers at once, so a known one is answered before its message is sent.
    /// </summary>
    [Fact]
    public async Task The_person_is_answered_before_the_message_is_sent()
    {
        await CreateAsync("waiting", TenantTier.Shared);
        var held = new TaskCompletionSource();
        Mail.Before = () => held.Task;
        var client = ClientFor($"waiting.{Domain}");
        var page = await client.GetStringAsync("/Account/ForgotPassword");

        var answer = await client.PostAsync("/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@waiting.test", ["__RequestVerificationToken"] = Token(page)
        })).WaitAsync(TimeSpan.FromSeconds(20));

        (await answer.Content.ReadAsStringAsync()).ShouldContain("data-ws-page=\"password-reset-link-sent\"");
        Mail.Sent.ShouldBeEmpty();

        held.SetResult();
        await GetRequiredService<MailOutbox>().IdleAsync();
        Mail.Sent.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Asking_from_the_wrong_side_sends_nothing()
    {
        await CreateAsync("wrongside", TenantTier.Shared);

        await AskAsync(ClientFor(Domain), "admin@wrongside.test");
        await AskAsync(ClientFor($"wrongside.{Domain}"), WellStrapConsts.AdminEmailDefaultValue);

        Mail.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_same_address_in_two_tenants_gets_each_tenants_own_link()
    {
        await TenantAdmin.CreateAsync(new CreateTenantDto { Name = "north", Tier = TenantTier.Shared, AdminEmailAddress = "pat@shared.test", AdminPassword = OldPassword });
        await TenantAdmin.CreateAsync(new CreateTenantDto { Name = "south", Tier = TenantTier.Shared, AdminEmailAddress = "pat@shared.test", AdminPassword = OldPassword });

        await AskAsync(ClientFor($"north.{Domain}"), "pat@shared.test");
        await AskAsync(ClientFor($"south.{Domain}"), "pat@shared.test");

        Mail.Sent.Select(message => new Uri(LinkIn(message)).Host).ShouldBe(new[] { $"north.{Domain}", $"south.{Domain}" });

        // North's link is no use at south's address.
        var northLink = new Uri(LinkIn(Mail.Sent[0]));
        (await ClientFor($"south.{Domain}").GetStringAsync(northLink.PathAndQuery)).ShouldContain("data-ws-error");
    }

    [Theory]
    [InlineData("ADMIN@Letters.Test")]
    [InlineData("  admin@letters.test  ")]
    public async Task The_address_is_found_whatever_its_case_and_with_spaces_round_it(string typed)
    {
        await CreateAsync("letters", TenantTier.Shared);

        await AskAsync(ClientFor($"letters.{Domain}"), typed);

        Mail.Sent.ShouldHaveSingleItem().To.ShouldBe("admin@letters.test");
    }

    [Fact]
    public async Task A_link_is_refused_once_used_and_once_too_old()
    {
        await CreateAsync("expiry", TenantTier.Shared);
        var host = $"expiry.{Domain}";
        var client = ClientFor(host);

        await AskAsync(client, "admin@expiry.test");
        var link = new Uri(LinkIn(Mail.Sent.Single()));
        var form = await client.GetStringAsync(link.PathAndQuery);
        var fields = new Dictionary<string, string>
        {
            ["UserId"] = Hidden(form, "UserId"), ["ResetToken"] = Hidden(form, "ResetToken"),
            ["Password"] = NewPassword, ["ConfirmPassword"] = NewPassword, ["__RequestVerificationToken"] = Token(form)
        };
        await client.PostAsync(link.PathAndQuery, new FormUrlEncodedContent(fields));

        // Used once: the same link opens the "no longer works" page, with a way to ask again.
        var again = await client.GetStringAsync(link.PathAndQuery);
        again.ShouldContain("data-ws-error");
        again.ShouldContain("This link no longer works");
        again.ShouldContain("/Account/ForgotPassword");
        again.ShouldNotContain("name=\"Password\"");

        // Too old: the time such links last is cut to nothing after a fresh one is made.
        await AskAsync(client, "admin@expiry.test");
        var fresh = new Uri(LinkIn(Mail.Sent.Last()));
        var lasts = GetRequiredService<IOptions<Volo.Abp.Identity.AbpPasswordResetTokenProviderOptions>>().Value;
        lasts.TokenLifespan.ShouldBe(TimeSpan.FromHours(2));
        lasts.TokenLifespan = TimeSpan.FromTicks(1);
        try
        {
            (await client.GetStringAsync(fresh.PathAndQuery)).ShouldContain("This link no longer works");
        }
        finally
        {
            lasts.TokenLifespan = TimeSpan.FromHours(2);
        }
    }

    /// <summary>
    /// The framework also offers this over its API, which the page is not the only way to reach.
    /// It must not tell a stranger there what the page does not.
    /// </summary>
    [Fact]
    public async Task Asked_over_the_api_an_unknown_address_a_known_one_and_a_failed_send_answer_the_same()
    {
        await CreateAsync("overapi", TenantTier.Shared);

        async Task<(HttpStatusCode Status, string Body)> AnswerAsync(string email)
        {
            var answer = await ClientFor($"overapi.{Domain}").PostAsync("/api/account/send-password-reset-code",
                new StringContent(System.Text.Json.JsonSerializer.Serialize(new { email, appName = "MVC" }), System.Text.Encoding.UTF8, "application/json"));
            await GetRequiredService<MailOutbox>().IdleAsync();
            return (answer.StatusCode, await answer.Content.ReadAsStringAsync());
        }

        var known = await AnswerAsync("admin@overapi.test");
        Mail.Sent.ShouldHaveSingleItem().To.ShouldBe("admin@overapi.test");
        var unknown = await AnswerAsync("nobody@overapi.test");
        Mail.Throws = new MailNotSentException(MailFaultKind.CouldNotReach, "no route");
        var failed = await AnswerAsync("admin@overapi.test");

        ((int)known.Status).ShouldBeInRange(200, 299);
        unknown.ShouldBe(known);
        failed.ShouldBe(known);
        Mail.Sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_sign_in_page_offers_the_link()
    {
        (await ClientFor(Domain).GetStringAsync("/Account/Login")).ShouldContain("/Account/ForgotPassword");
    }

    [Fact]
    public async Task The_check_your_mail_page_says_how_long_and_what_to_do_if_nothing_comes()
    {
        var page = await ClientFor(Domain).GetStringAsync("/Account/PasswordResetLinkSent");

        page.ShouldContain("If that address has an account here, a message is on its way to it.");
        page.ShouldContain("2 hours");
        page.ShouldContain("ask your administrator");
    }
}

/// <summary>A site with no way of sending mail does not offer what it cannot do.</summary>
public class NoMailTests : AccountFlowTestBase
{
    public NoMailTests()
    {
        TestSettings.Override.Value = new Dictionary<string, string?> { ["Email:Provider"] = null };
    }

    [Fact]
    public async Task The_sign_in_page_does_not_offer_the_link()
    {
        (await ClientFor(Domain).GetStringAsync("/Account/Login")).ShouldNotContain("ForgotPassword");
    }

    [Fact]
    public async Task The_forgot_page_has_no_form_and_says_the_site_cannot_send_mail()
    {
        var page = await ClientFor(Domain).GetStringAsync("/Account/ForgotPassword");

        page.ShouldContain("data-ws-page=\"forgot-password\"");
        page.ShouldContain("This site cannot send mail");
        page.ShouldNotContain("name=\"Email\"");
        page.ShouldNotContain("<form");
    }

    [Fact]
    public async Task Asking_over_the_api_sends_nothing_and_answers_as_it_would_with_mail()
    {
        var answer = await ClientFor(Domain).PostAsync("/api/account/send-password-reset-code",
            new StringContent(System.Text.Json.JsonSerializer.Serialize(new { email = WellStrapConsts.AdminEmailDefaultValue, appName = "MVC" }), System.Text.Encoding.UTF8, "application/json"));

        ((int)answer.StatusCode).ShouldBeInRange(200, 299);
        Mail.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Posting_to_it_anyway_sends_nothing_and_shows_the_same_page()
    {
        // The token comes from another page of the site: this one has no form to take one from.
        var client = ClientFor(Domain);
        var token = Token(await client.GetStringAsync("/Account/Login"));

        var answer = await client.PostAsync("/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = WellStrapConsts.AdminEmailDefaultValue, ["__RequestVerificationToken"] = token
        }));

        (await answer.Content.ReadAsStringAsync()).ShouldContain("This site cannot send mail");
        Mail.Sent.ShouldBeEmpty();
    }
}
