using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Volo.Abp.Identity;
using Volo.Abp.Identity.Settings;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using Volo.Abp.Uow;
using WellheadDynamics.WellStrap.Identity;
using WellheadDynamics.WellStrap.Tenants;
using Xunit;

namespace WellheadDynamics.WellStrap.Host;

/// <summary>Signing in as a person does, and looking at the account behind it.</summary>
public abstract class SignInTestBase : AccountFlowTestBase
{
    protected const string Wrong = "not-the-password";

    /// <summary>The services of the host the test is talking to; a test that starts its own host says so here.</summary>
    protected virtual IServiceProvider Services => Factory.Services;

    protected async Task<T> InAsync<T>(Guid? tenantId, Func<IServiceProvider, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        var services = scope.ServiceProvider;
        using (services.GetRequiredService<ICurrentTenant>().Change(tenantId))
        using (var uow = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true))
        {
            var result = await work(services);
            await uow.CompleteAsync();
            return result;
        }
    }

    protected Task<(DateTimeOffset? LockedUntil, int WrongTries)> AccountAsync(Guid? tenantId, string userName) => InAsync(tenantId, async services =>
    {
        var user = await services.GetRequiredService<IdentityUserManager>().FindByNameAsync(userName);
        return (user!.LockoutEnd, user.AccessFailedCount);
    });

    /// <summary>
    /// Lets time pass for a lock. The framework reads the machine's own clock for this, which a test
    /// cannot move, so the end of the lock is moved instead: to this long from now.
    /// </summary>
    protected Task LockEndsInAsync(Guid? tenantId, string userName, TimeSpan fromNow) => InAsync(tenantId, async services =>
    {
        var users = services.GetRequiredService<IdentityUserManager>();
        var user = await users.FindByNameAsync(userName);
        (await users.SetLockoutEndDateAsync(user!, DateTimeOffset.UtcNow + fromNow)).Succeeded.ShouldBeTrue();
        return true;
    });

    protected async Task WrongAsync(string host, string userName, int times)
    {
        for (var i = 0; i < times; i++)
        {
            (await CanSignInAsync(host, userName, Wrong)).ShouldBeFalse();
        }
    }
}

/// <summary>Five wrong passwords in a row lock an account for five minutes.</summary>
public class SignInLockTests : SignInTestBase
{
    [Fact]
    public async Task The_numbers_are_the_products_own_on_the_host_side_and_in_a_tenant()
    {
        var tenant = (await CreateAsync("numbers", TenantTier.Shared)).Id;
        SignInLockConsts.MaxWrongTries.ShouldBe(5);
        SignInLockConsts.LockSeconds.ShouldBe(300);

        foreach (var where in new Guid?[] { null, tenant })
        {
            var read = await InAsync(where, async services =>
            {
                var settings = services.GetRequiredService<ISettingProvider>();
                return (await settings.GetOrNullAsync(IdentitySettingNames.Lockout.MaxFailedAccessAttempts),
                    await settings.GetOrNullAsync(IdentitySettingNames.Lockout.LockoutDuration),
                    await settings.GetOrNullAsync(IdentitySettingNames.Lockout.AllowedForNewUsers));
            });
            read.ShouldBe(("5", "300", "True"));
        }
    }

    [Fact]
    public async Task Four_wrong_then_the_right_one_signs_in_and_the_count_starts_again()
    {
        var tenant = (await CreateAsync("four", TenantTier.Shared)).Id;
        var host = $"four.{Domain}";

        await WrongAsync(host, "admin", 4);
        (await AccountAsync(tenant, "admin")).ShouldBe((null, 4));
        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeTrue();
        (await AccountAsync(tenant, "admin")).ShouldBe((null, 0));

        await WrongAsync(host, "admin", 4);
        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeTrue();
    }

    [Fact]
    public async Task Five_wrong_lock_it_for_five_minutes_and_then_it_opens_by_itself()
    {
        var tenant = (await CreateAsync("five", TenantTier.Shared)).Id;
        var host = $"five.{Domain}";

        await WrongAsync(host, "admin", 5);

        var locked = (await AccountAsync(tenant, "admin")).LockedUntil;
        locked.ShouldNotBeNull();
        (locked.Value - DateTimeOffset.UtcNow).ShouldBeInRange(TimeSpan.FromSeconds(270), TimeSpan.FromSeconds(301));
        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeFalse();

        await LockEndsInAsync(tenant, "admin", TimeSpan.FromSeconds(30));
        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeFalse();

        await LockEndsInAsync(tenant, "admin", TimeSpan.FromSeconds(-1));
        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_lock_in_one_tenant_leaves_the_same_name_in_another_free()
    {
        await CreateAsync("locked", TenantTier.Shared);
        await CreateAsync("free", TenantTier.Shared);

        await WrongAsync($"locked.{Domain}", "admin", 5);

        (await CanSignInAsync($"locked.{Domain}", "admin", OldPassword)).ShouldBeFalse();
        (await CanSignInAsync($"free.{Domain}", "admin", OldPassword)).ShouldBeTrue();
    }

    [Fact]
    public async Task An_account_with_lockout_unticked_never_locks()
    {
        var tenant = (await CreateAsync("unticked", TenantTier.Shared)).Id;
        var host = $"unticked.{Domain}";
        await InAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<IdentityUserManager>();
            (await users.SetLockoutEnabledAsync((await users.FindByNameAsync("admin"))!, false)).Succeeded.ShouldBeTrue();
            return true;
        });

        await WrongAsync(host, "admin", 8);

        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_new_password_by_mail_works_while_locked_and_ends_the_lock()
    {
        await CreateAsync("reset", TenantTier.Shared);
        var host = $"reset.{Domain}";
        var client = ClientFor(host);
        await WrongAsync(host, "admin", 5);
        (await CanSignInAsync(host, "admin", OldPassword)).ShouldBeFalse();

        await AskAsync(client, "admin@reset.test");
        var link = new Uri(LinkIn(Mail.Sent.ShouldHaveSingleItem()));
        var form = await client.GetStringAsync(link.PathAndQuery);
        var saved = await client.PostAsync(link.PathAndQuery, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["UserId"] = Hidden(form, "UserId"), ["ResetToken"] = Hidden(form, "ResetToken"),
            ["Password"] = NewPassword, ["ConfirmPassword"] = NewPassword, ["__RequestVerificationToken"] = Token(form)
        }));
        (await saved.Content.ReadAsStringAsync()).ShouldNotContain("data-ws-error");

        (await CanSignInAsync(host, "admin", NewPassword)).ShouldBeTrue();
    }
}
