using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Identity;
using Volo.Abp.Identity.Settings;
using Volo.Abp.SettingManagement;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>
/// The sign-in page says one thing when it refuses, whatever the reason: a stranger cannot learn
/// from it which names have accounts, which are locked, or which are switched off.
/// </summary>
public class SignInSaysNothingTests : SignInTestBase
{
    private const string Sentence = "That user name and password did not sign you in. After 5 wrong tries an account is locked for 5 minutes.";

    private sealed record Answer(HttpStatusCode Status, string Cookies, string Body, string Raw);

    private async Task<Answer> TryAsync(string host, string userName, string password)
    {
        var client = NoRedirectClientFor(host);
        var page = await client.GetStringAsync("/Account/Login");
        var answer = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["LoginInput.UserNameOrEmailAddress"] = userName, ["LoginInput.Password"] = password,
            ["Action"] = "Login", ["__RequestVerificationToken"] = Token(page)
        }));
        var raw = await answer.Content.ReadAsStringAsync();
        // What differs by request and not by reason: the form's token and the name that was typed.
        var body = Regex.Replace(raw, "name=\"__RequestVerificationToken\"[^>]*>", "").Replace(WebUtility.HtmlEncode(userName), "(name)");
        var cookies = answer.Headers.TryGetValues("Set-Cookie", out var set) ? string.Join(",", set.Select(x => x.Split('=')[0]).OrderBy(x => x)) : "";
        return new Answer(answer.StatusCode, cookies, body, raw);
    }

    [Fact]
    public async Task A_wrong_password_an_unknown_name_a_locked_account_and_an_inactive_one_answer_the_same()
    {
        var tenant = (await CreateAsync("same", TenantTier.Shared)).Id;
        var host = $"same.{Domain}";
        await InAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<IdentityUserManager>();
            foreach (var name in new[] { "lockme", "sleeper" })
            {
                var user = new IdentityUser(Guid.NewGuid(), name, $"{name}@same.test", tenant);
                (await users.CreateAsync(user, OldPassword)).Succeeded.ShouldBeTrue();
                if (name == "sleeper")
                {
                    user.SetIsActive(false);
                    (await users.UpdateAsync(user)).Succeeded.ShouldBeTrue();
                }
            }

            return true;
        });
        await WrongAsync(host, "lockme", 5);
        (await AccountAsync(tenant, "lockme")).LockedUntil.ShouldNotBeNull();

        var wrong = await TryAsync(host, "admin", Wrong);
        var unknown = await TryAsync(host, "nobody.at.all", Wrong);
        var locked = await TryAsync(host, "lockme", OldPassword);
        var lockedWrong = await TryAsync(host, "lockme", Wrong);
        var inactive = await TryAsync(host, "sleeper", OldPassword);

        wrong.Status.ShouldBe(HttpStatusCode.OK);
        Regex.Matches(wrong.Raw, Regex.Escape(Sentence)).Count.ShouldBe(1);
        foreach (var other in new[] { unknown, locked, lockedWrong, inactive })
        {
            other.Status.ShouldBe(wrong.Status);
            other.Cookies.ShouldBe(wrong.Cookies);
            other.Body.ShouldBe(wrong.Body);
        }

        foreach (var phrase in new[] { "locked out", "not active", "Invalid username", "not allowed" })
        {
            (wrong.Raw + locked.Raw + inactive.Raw).ShouldNotContain(phrase, Case.Insensitive);
        }

        // The name typed is kept for another try; the password is not sent back.
        wrong.Raw.ShouldContain("value=\"admin\"");
        wrong.Raw.ShouldNotContain(Wrong);
        locked.Raw.ShouldNotContain(OldPassword);
    }

    [Fact]
    public async Task The_sentence_carries_the_numbers_in_force()
    {
        var tenant = (await CreateAsync("numbers", TenantTier.Shared)).Id;
        await InAsync(tenant, async services =>
        {
            var settings = services.GetRequiredService<ISettingManager>();
            await settings.SetForTenantAsync(tenant, IdentitySettingNames.Lockout.MaxFailedAccessAttempts, "3");
            await settings.SetForTenantAsync(tenant, IdentitySettingNames.Lockout.LockoutDuration, "600");
            return true;
        });

        var answer = await TryAsync($"numbers.{Domain}", "admin", Wrong);

        answer.Raw.ShouldContain("That user name and password did not sign you in. After 3 wrong tries an account is locked for 10 minutes.");
    }

    [Fact]
    public async Task The_right_password_signs_in_and_is_told_nothing()
    {
        await CreateAsync("right", TenantTier.Shared);

        var answer = await TryAsync($"right.{Domain}", "admin", OldPassword);

        answer.Status.ShouldBe(HttpStatusCode.Redirect);
        answer.Raw.ShouldNotContain("did not sign you in");
        // And the page as first shown says nothing either.
        (await ClientFor($"right.{Domain}").GetStringAsync("/Account/Login")).ShouldNotContain("did not sign you in");
    }
}
