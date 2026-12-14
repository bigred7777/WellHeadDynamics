using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Access;

/// <summary>
/// The five further ways a user can be limited: by area office, engineer and status, read from each
/// completion's record in force today; by the well's own group; and by wells named one by one.
/// </summary>
public class MoreKindsScopeTests : AccessTestBase
{
    private sealed record Field(
        Basics B, Guid Office, Guid Engineer, Guid Group, Well One, Completion OneC, Well Two, Completion TwoC, Well Three, Well Four, Well Five);

    /// <summary>
    /// Well 1: under the office and the engineer, on battery 1. Well 2: shut in, on battery 2. Well 3: two
    /// completions, the second under the engineer and on battery 2. Well 4: in the group. Well 5: plain.
    /// </summary>
    private async Task<Field> SeedAsync()
    {
        var b = await SeedBasicsAsync();
        var lists = GetRequiredService<IListsAppService>();
        var office = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.AreaOffice, Name = "North Office" })).Id;
        var engineer = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.Engineer, Name = "Ada Brandt" })).Id;
        var group = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.WellGroup, Name = "Pilot" })).Id;

        var (one, oneC) = await AddWellAsync(b, "1", b.ActiveValues with { AreaOfficeId = office, EngineerId = engineer });
        var (two, twoC) = await AddWellAsync(b, "2", new AssignmentValues(b.ShutIn, b.Oil, b.Rod, b.Battery2Id));
        var (three, _) = await AddWellAsync(b, "3", b.ActiveValues with { BatteryId = null });
        var second = await GetRequiredService<CompletionManager>().CreateAsync(
            three, three.Wellbores.First().Id, null, new DateOnly(2024, 1, 1), new AssignmentValues(b.Active, b.Oil, b.Rod, b.Battery2Id, EngineerId: engineer));
        await GetRequiredService<IRepository<Completion, Guid>>().InsertAsync(second, autoSave: true);
        var (four, _) = await AddWellAsync(b, "4", b.ActiveValues with { BatteryId = null });
        four.WellGroupId = group;
        await GetRequiredService<IRepository<Well, Guid>>().UpdateAsync(four, autoSave: true);
        var (five, _) = await AddWellAsync(b, "5", b.ActiveValues with { BatteryId = null });
        return new Field(b, office, engineer, group, one, oneC, two, twoC, three, four, five);
    }

    private async Task ShouldReachAsync(AccessSelection selection, Guid[] wells, Guid[] batteries)
    {
        (await Scope.VisibleWellIdsAsync(selection))!.OrderBy(x => x).ShouldBe(wells.OrderBy(x => x));
        (await Scope.VisibleBatteryIdsAsync(selection))!.OrderBy(x => x).ShouldBe(batteries.OrderBy(x => x));
    }

    [Fact]
    public async Task An_area_office_reaches_the_wells_under_it_today_and_the_batteries_they_feed()
    {
        var tenant = await NewTenantAsync("more-office");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            await ShouldReachAsync(Limited((AccessKind.AreaOffice, f.Office)), new[] { f.One.Id }, new[] { f.B.BatteryId });
        });
    }

    [Fact]
    public async Task An_engineer_reaches_a_well_when_any_of_its_completions_is_theirs_today()
    {
        var tenant = await NewTenantAsync("more-engineer");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            await ShouldReachAsync(
                Limited((AccessKind.Engineer, f.Engineer)), new[] { f.One.Id, f.Three.Id }, new[] { f.B.BatteryId, f.B.Battery2Id });
        });
    }

    [Fact]
    public async Task A_status_reaches_the_wells_that_have_it_today_and_lets_go_of_one_the_day_it_changes()
    {
        var tenant = await NewTenantAsync("more-status");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            var shutIn = Limited((AccessKind.Status, f.B.ShutIn));
            await ShouldReachAsync(shutIn, new[] { f.Two.Id }, new[] { f.B.Battery2Id });

            // Well 2 went back to active three days ago; well 1 was shut in three days ago.
            await ChangeAsync(await CompletionAsync(f.TwoC.Id), 3, new AssignmentValues(f.B.Active, f.B.Oil, f.B.Rod, f.B.Battery2Id));
            await ChangeAsync(await CompletionAsync(f.OneC.Id), 3, f.B.ActiveValues with { StatusId = f.B.ShutIn });
            await ShouldReachAsync(shutIn, new[] { f.One.Id }, new[] { f.B.BatteryId });

            // Five days ago neither change had come.
            using (TestClock.At(DateTime.UtcNow.AddDays(-5)))
            {
                await ShouldReachAsync(shutIn, new[] { f.Two.Id }, new[] { f.B.Battery2Id });
            }
        });
    }

    [Fact]
    public async Task A_well_group_reaches_the_wells_in_it()
    {
        var tenant = await NewTenantAsync("more-group");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            await ShouldReachAsync(Limited((AccessKind.WellGroup, f.Group)), new[] { f.Four.Id }, Array.Empty<Guid>());
        });
    }

    [Fact]
    public async Task Wells_named_one_by_one_are_reached_and_an_id_that_is_no_well_reaches_nothing()
    {
        var tenant = await NewTenantAsync("more-wells");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            await ShouldReachAsync(
                Limited((AccessKind.Well, f.Five.Id), (AccessKind.Well, f.Two.Id), (AccessKind.Well, Guid.NewGuid())),
                new[] { f.Two.Id, f.Five.Id }, new[] { f.B.Battery2Id });
            await ShouldReachAsync(Limited((AccessKind.Well, Guid.NewGuid())), Array.Empty<Guid>(), Array.Empty<Guid>());
        });
    }

    [Fact]
    public async Task A_well_named_in_another_tenant_is_not_reached()
    {
        var mine = await NewTenantAsync("more-mine");
        var theirs = await NewTenantAsync("more-theirs");
        Guid theirWell = default;
        await InTenantAsync(theirs, async () => theirWell = (await SeedAsync()).One.Id);
        await InTenantAsync(mine, async () =>
        {
            await SeedAsync();
            await ShouldReachAsync(Limited((AccessKind.Well, theirWell)), Array.Empty<Guid>(), Array.Empty<Guid>());
        });
    }

    [Fact]
    public async Task The_new_kinds_add_to_the_old_and_to_each_other()
    {
        var tenant = await NewTenantAsync("more-add");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            // Route A holds wells 1, 3 (its first completion), 4 and 5; the shut-in status adds well 2.
            (await Scope.VisibleWellIdsAsync(Limited((AccessKind.Route, f.B.RouteId), (AccessKind.Status, f.B.ShutIn))))!
                .ShouldContain(f.Two.Id);
            await ShouldReachAsync(
                Limited((AccessKind.AreaOffice, f.Office), (AccessKind.WellGroup, f.Group), (AccessKind.Well, f.Five.Id)),
                new[] { f.One.Id, f.Four.Id, f.Five.Id }, new[] { f.B.BatteryId });
        });
    }

    [Fact]
    public async Task A_well_about_to_be_saved_is_judged_by_the_new_kinds_too()
    {
        var tenant = await NewTenantAsync("more-would");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            var completions = GetRequiredService<IRepository<Completion, Guid>>();

            async Task<bool> WouldSeeAsync(Well well, params (AccessKind, Guid)[] assigned)
            {
                var user = Guid.NewGuid();
                await LimitAsync(user, assigned);
                var theirs = await completions.GetListAsync(x => x.WellId == well.Id, includeDetails: true);
                return await AsUserAsync(user, () => Scope.WouldSeeAsync(well, theirs));
            }

            (await WouldSeeAsync(f.One, (AccessKind.AreaOffice, f.Office))).ShouldBeTrue();
            (await WouldSeeAsync(f.Two, (AccessKind.AreaOffice, f.Office))).ShouldBeFalse();
            (await WouldSeeAsync(f.Three, (AccessKind.Engineer, f.Engineer))).ShouldBeTrue();
            (await WouldSeeAsync(f.Five, (AccessKind.Engineer, f.Engineer))).ShouldBeFalse();
            (await WouldSeeAsync(f.Two, (AccessKind.Status, f.B.ShutIn))).ShouldBeTrue();
            (await WouldSeeAsync(f.One, (AccessKind.Status, f.B.ShutIn))).ShouldBeFalse();
            (await WouldSeeAsync(f.Four, (AccessKind.WellGroup, f.Group))).ShouldBeTrue();
            (await WouldSeeAsync(f.Five, (AccessKind.WellGroup, f.Group))).ShouldBeFalse();
            (await WouldSeeAsync(f.Five, (AccessKind.Well, f.Five.Id))).ShouldBeTrue();
            (await WouldSeeAsync(f.Four, (AccessKind.Well, f.Five.Id))).ShouldBeFalse();
        });
    }
}
