using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Tenants;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Tenants;

/// <summary>
/// Whether a tenant is switched on is read from its profile in the host database. A request asks
/// many times, once for each kind of record it touches; it should read the row once. One unit of
/// work here stands for one request.
/// </summary>
public class TenantProfileReadTests : WellsTestBase
{
    private ITenantStore Store => GetRequiredService<ITenantStore>();

    private ITenantProfileRepository Profiles => GetRequiredService<ITenantProfileRepository>();

    private static int ProfileReads(System.Collections.Generic.IReadOnlyList<RowsRead.RecordedCommand> commands) =>
        commands.Count(x => x.Text.Contains("WsTenantProfiles", StringComparison.Ordinal));

    private async Task TouchSeveralKindsAsync()
    {
        (await GetRequiredService<IRepository<Well, Guid>>().GetCountAsync()).ShouldBeGreaterThan(0);
        await GetRequiredService<IRepository<Lease, Guid>>().GetCountAsync();
        await GetRequiredService<IRepository<Battery, Guid>>().GetCountAsync();
        await GetRequiredService<IRepository<ListItem, Guid>>().GetCountAsync();
        await GetRequiredService<IRepository<Completion, Guid>>().GetCountAsync();
    }

    private async Task SwitchAsync(Guid tenantId, bool active)
    {
        var profile = (await Profiles.FindAsync(tenantId))!;
        if (active)
        {
            profile.Activate();
        }
        else
        {
            profile.Deactivate();
        }

        await Profiles.UpdateAsync(profile, autoSave: true);
    }

    [Theory]
    [InlineData(TenantTier.Shared)]
    [InlineData(TenantTier.Dedicated)]
    public async Task A_unit_of_work_reads_the_profile_once(TenantTier tier)
    {
        var tenant = await NewTenantAsync($"profile-once-{tier}".ToLowerInvariant(), tier);
        await InTenantAsync(tenant, async () => await AddWellAsync(await SeedBasicsAsync(), "1"));

        var commands = await RowsRead.Commands(() => InTenantAsync(tenant, TouchSeveralKindsAsync));

        commands.Count.ShouldBeGreaterThanOrEqualTo(5);
        ProfileReads(commands).ShouldBe(1);
    }

    [Fact]
    public async Task Each_tenant_in_a_unit_of_work_has_its_own_answer()
    {
        var on = await NewTenantAsync("profile-on");
        var off = await NewTenantAsync("profile-off");
        await WithUnitOfWorkAsync(() => SwitchAsync(off, false));

        await WithUnitOfWorkAsync(async () =>
        {
            for (var i = 0; i < 2; i++)
            {
                (await Store.FindAsync(on))!.IsActive.ShouldBeTrue();
                (await Store.FindAsync(off))!.IsActive.ShouldBeFalse();
            }
        });
    }

    [Theory]
    [InlineData(TenantTier.Shared)]
    [InlineData(TenantTier.Dedicated)]
    public async Task A_tenant_switched_off_is_off_in_the_next_unit_of_work(TenantTier tier)
    {
        var tenant = await NewTenantAsync($"profile-next-{tier}".ToLowerInvariant(), tier);

        // A unit of work that has already checked and keeps what it found...
        await WithUnitOfWorkAsync(async () => (await Store.FindAsync(tenant))!.IsActive.ShouldBeTrue());
        await WithUnitOfWorkAsync(() => SwitchAsync(tenant, false));

        // ...does not hand its answer on to the next one.
        await WithUnitOfWorkAsync(async () => (await Store.FindAsync(tenant))!.IsActive.ShouldBeFalse());
        await WithUnitOfWorkAsync(() => SwitchAsync(tenant, true));
        await WithUnitOfWorkAsync(async () => (await Store.FindAsync(tenant))!.IsActive.ShouldBeTrue());
    }

    [Fact]
    public async Task A_switch_inside_a_unit_of_work_is_seen_in_it()
    {
        var tenant = await NewTenantAsync("profile-inside");
        await WithUnitOfWorkAsync(async () =>
        {
            (await Store.FindAsync(tenant))!.IsActive.ShouldBeTrue();
            await SwitchAsync(tenant, false);
            (await Store.FindAsync(tenant))!.IsActive.ShouldBeFalse();
            await SwitchAsync(tenant, true);
            (await Store.FindAsync(tenant))!.IsActive.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task A_second_check_in_a_unit_of_work_reads_nothing_and_outside_one_every_check_reads()
    {
        var tenant = await NewTenantAsync("profile-outside");

        ProfileReads(await RowsRead.Commands(() => WithUnitOfWorkAsync(async () =>
        {
            await Store.FindAsync(tenant);
            await Store.FindAsync(tenant);
            await Store.FindAsync(tenant);
        }))).ShouldBe(1);

        // With no unit of work around them there is nowhere to keep the answer, and nothing is kept.
        ProfileReads(await RowsRead.Commands(async () =>
        {
            await Store.FindAsync(tenant);
            await Store.FindAsync(tenant);
        })).ShouldBe(2);
    }
}
