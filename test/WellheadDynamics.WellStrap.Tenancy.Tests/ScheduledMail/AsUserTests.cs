using System;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Users;
using WellheadDynamics.WellStrap.ScheduledMail;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.ScheduledMail;

/// <summary>Work done with nobody signed in can be done as one person.</summary>
public class AsUserTests : ScheduledMailTestBase
{
    [Fact]
    public async Task Becoming_a_person_makes_them_the_current_user_until_it_ends()
    {
        var tenant = await TenantAsync("asu-become");
        await InTenantAsync(tenant, async () =>
        {
            var asUser = GetRequiredService<AsUser>();
            var current = GetRequiredService<ICurrentUser>();
            var ann = await UserAsync("ann");
            var idle = await UserAsync("idle", active: false);

            (await asUser.FindAsync(Guid.NewGuid())).ShouldBeNull();
            (await asUser.FindAsync(idle)).ShouldBeNull();
            var user = (await asUser.FindAsync(ann)).ShouldNotBeNull();

            // The tests' own stand-in user, or nobody.
            var before = current.Id;
            before.ShouldNotBe(ann);
            var principal = await asUser.PrincipalAsync(user);
            // Signed in, as far as anything that only asks "is someone signed in" can tell.
            principal.Identities.ShouldContain(x => x.IsAuthenticated);
            using (asUser.Become(principal))
            {
                (current.Id, current.UserName, current.Email, current.TenantId, current.IsAuthenticated).ShouldBe((ann, "ann", "ann@example.test", tenant, true));
            }

            current.Id.ShouldBe(before);
        });
    }

    [Fact]
    public async Task One_tenants_person_is_nobody_in_another()
    {
        var one = await TenantAsync("asu-one");
        var two = await TenantAsync("asu-two");
        var ann = Guid.Empty;
        await InTenantAsync(one, async () => ann = await UserAsync("ann"));
        await InTenantAsync(two, async () => (await GetRequiredService<AsUser>().FindAsync(ann)).ShouldBeNull());
    }
}
