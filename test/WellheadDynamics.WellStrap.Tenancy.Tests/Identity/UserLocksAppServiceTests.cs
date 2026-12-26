using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
using WellheadDynamics.WellStrap.Identity;
using WellheadDynamics.WellStrap.Tenancy.Messaging;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Identity;

/// <summary>Which accounts are locked just now, said by the tenant's clock, and ending a lock.</summary>
public class UserLocksAppServiceTests : MessagingTestBase
{
    private IUserLocksAppService Locks => GetRequiredService<IUserLocksAppService>();
    private IdentityUserManager Users => GetRequiredService<IdentityUserManager>();

    /// <summary>Locks an account until this moment, with two wrong tries still counted against it.</summary>
    private async Task LockAsync(Guid userId, DateTime untilUtc)
    {
        var user = await Users.GetByIdAsync(userId);
        // An account made through the Users page can be locked from the start; one a test makes directly cannot until told.
        (await Users.SetLockoutEnabledAsync(user, true)).Succeeded.ShouldBeTrue();
        for (var i = 0; i < 2; i++)
        {
            var failed = await Users.AccessFailedAsync(user);
            failed.Succeeded.ShouldBeTrue(string.Join("; ", failed.Errors.Select(x => x.Description)));
        }

        var set = await Users.SetLockoutEndDateAsync(user, new DateTimeOffset(untilUtc, TimeSpan.Zero));
        set.Succeeded.ShouldBeTrue(string.Join("; ", set.Errors.Select(x => x.Description)));
    }

    [Fact]
    public async Task Accounts_locked_just_now_are_listed_with_until_when_by_the_tenants_clock()
    {
        var tenant = await ChicagoTenantAsync("ul-list");
        var other = await ChicagoTenantAsync("ul-list-other");
        await InTenantAsync(other, async () => await LockAsync(await PersonAsync("elsewhere"), Monday.AddMinutes(5)));
        await InTenantAsync(tenant, async () =>
        {
            var dan = await PersonAsync("d.ortiz");
            var late = await PersonAsync("l.ate");
            var past = await PersonAsync("p.ast");
            await PersonAsync("never");
            // 9:40 AM in Chicago.
            using (TestClock.At(Monday))
            {
                await LockAsync(dan, Monday.AddMinutes(7));
                await LockAsync(late, Monday.AddHours(14).AddMinutes(23));
                await LockAsync(past, Monday.AddSeconds(-1));

                var locks = await Locks.GetListAsync();

                locks.Select(x => (x.UserId, x.UntilText)).ShouldBe(new[]
                {
                    (dan, "Locked until 9:47 AM"),
                    (late, "Locked until Dec 22, 12:03 AM")
                }, ignoreOrder: true);
            }

            // When its time has passed it is listed no more, with nobody unlocking it.
            using (TestClock.At(Monday.AddMinutes(8)))
            {
                (await Locks.GetListAsync()).Select(x => x.UserId).ShouldBe(new[] { late });
            }
        });
    }

    [Fact]
    public async Task Unlocking_ends_the_lock_forgets_the_wrong_tries_and_changes_nothing_else()
    {
        var tenant = await ChicagoTenantAsync("ul-unlock");
        await InTenantAsync(tenant, async () =>
        {
            var dan = await PersonAsync("d.ortiz", "Dan", "Ortiz", "Pumper");
            var before = await Users.GetByIdAsync(dan);
            (await Users.AddPasswordAsync(before, "1q2w3E*")).Succeeded.ShouldBeTrue();
            var hash = before.PasswordHash;
            using (TestClock.At(Monday))
            {
                await LockAsync(dan, Monday.AddMinutes(5));

                await Locks.UnlockAsync(dan);

                (await Locks.GetListAsync()).ShouldBeEmpty();
                var after = await Users.GetByIdAsync(dan);
                after.LockoutEnd.ShouldBeNull();
                after.AccessFailedCount.ShouldBe(0);
                after.PasswordHash.ShouldBe(hash);
                after.IsActive.ShouldBeTrue();
                after.LockoutEnabled.ShouldBeTrue();
                (await Users.GetRolesAsync(after)).ShouldBe(new[] { "Pumper" });

                // An account locked and then set never to lock is not locked, whatever end it still carries.
                var unticked = await PersonAsync("u.nticked");
                await LockAsync(unticked, Monday.AddMinutes(5));
                (await Users.SetLockoutEnabledAsync(await Users.GetByIdAsync(unticked), false)).Succeeded.ShouldBeTrue();
                (await Locks.GetListAsync()).ShouldBeEmpty();
                await Locks.UnlockAsync(unticked);
                (await Users.GetByIdAsync(unticked)).AccessFailedCount.ShouldBe(0);

                // Pressed again, or on an account that was never locked, it does nothing and does not fail.
                await Locks.UnlockAsync(dan);
                await Locks.UnlockAsync(await PersonAsync("never"));
            }
        });
    }

    [Fact]
    public async Task Another_tenants_account_is_not_there_to_unlock()
    {
        var tenant = await ChicagoTenantAsync("ul-mine");
        var other = await ChicagoTenantAsync("ul-theirs");
        var theirs = Guid.Empty;
        await InTenantAsync(other, async () =>
        {
            theirs = await PersonAsync("theirs");
            await LockAsync(theirs, DateTime.UtcNow.AddMinutes(5));
        });

        await InTenantAsync(tenant, async () =>
        {
            await Should.ThrowAsync<EntityNotFoundException>(() => Locks.UnlockAsync(theirs));
            await Should.ThrowAsync<EntityNotFoundException>(() => Locks.UnlockAsync(Guid.NewGuid()));
        });
        // Nor from the host side: a tenant's accounts are its administrator's to unlock.
        await Should.ThrowAsync<EntityNotFoundException>(() => WithUnitOfWorkAsync(() => Locks.UnlockAsync(theirs)));

        await InTenantAsync(other, async () =>
        {
            var still = await Users.GetByIdAsync(theirs);
            still.LockoutEnd.ShouldNotBeNull();
            still.AccessFailedCount.ShouldBe(2);
        });
    }

    [Fact]
    public async Task On_the_host_side_it_is_the_hosts_own_accounts()
    {
        var tenant = await ChicagoTenantAsync("ul-host");
        await InTenantAsync(tenant, async () => await LockAsync(await PersonAsync("a.tenant.user"), DateTime.UtcNow.AddMinutes(5)));
        var hostUser = Guid.Empty;
        await WithUnitOfWorkAsync(async () =>
        {
            var user = new IdentityUser(Guid.NewGuid(), "ul-host-user", "ul-host-user@example.test", tenantId: null);
            await GetRequiredService<IIdentityUserRepository>().InsertAsync(user, autoSave: true);
            hostUser = user.Id;
            await LockAsync(hostUser, DateTime.UtcNow.AddMinutes(5));

            var mine = (await Locks.GetListAsync()).Where(x => x.UserId == hostUser).ToList();
            mine.Count.ShouldBe(1);
            mine[0].UntilText.ShouldStartWith("Locked until ");
            (await Locks.GetListAsync()).Count.ShouldBe(1);

            await Locks.UnlockAsync(hostUser);
            (await Locks.GetListAsync()).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Seeing_needs_Users_and_unlocking_needs_to_be_able_to_edit_them()
    {
        var tenant = await ChicagoTenantAsync("ul-allowed");
        await InTenantAsync(tenant, async () =>
        {
            var dan = await PersonAsync("d.ortiz");
            await LockAsync(dan, DateTime.UtcNow.AddMinutes(5));

            using (Permissions.Deny(IdentityPermissions.Users.Default))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => Locks.GetListAsync());
            }

            using (Permissions.Deny(IdentityPermissions.Users.Update))
            {
                (await Locks.GetListAsync()).Count.ShouldBe(1);
                await Should.ThrowAsync<AbpAuthorizationException>(() => Locks.UnlockAsync(dan));
            }

            (await Users.GetByIdAsync(dan)).LockoutEnd.ShouldNotBeNull();
        });
    }
}
