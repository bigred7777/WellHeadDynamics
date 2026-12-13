using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.Domain.Entities;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Reports;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Reports;

/// <summary>
/// A limited user with many wells has the tenant's wells read once and theirs kept. These hold that
/// way of reading to the same limits as the other: nothing outside the user's access is held.
/// </summary>
public class ReportWorldReadingTests : ReportTestBase
{
    private ReportWorldOptions Options => GetRequiredService<IOptions<ReportWorldOptions>>().Value;

    private async Task<ReportWorld> WorldAsync()
    {
        var scope = GetRequiredService<AccessScope>();
        var world = GetRequiredService<ReportWorld>();
        await world.LoadAsync(await scope.VisibleWellIdsAsync(), await scope.VisibleBatteryIdsAsync());
        return world;
    }

    [Fact]
    public void A_scope_is_read_whole_past_two_thousand_wells_when_it_is_a_quarter_of_the_tenant()
    {
        new ReportWorldOptions().ManyWells.ShouldBe(2000);
        new ReportWorldOptions().WholeFromShare.ShouldBe(0.25m);
    }

    /// <summary>
    /// Reading the whole tenant costs by the tenant's size, so it is only done for a user who sees a
    /// good part of it. A user with many wells that are a small part of a very large tenant keeps
    /// the id list, and is no slower than before.
    /// </summary>
    [Fact]
    public async Task Many_wells_that_are_a_small_share_of_the_tenant_are_still_asked_for_by_id()
    {
        var tenant = await NewTenantAsync("world-share");
        await InTenantAsync(tenant, async () =>
        {
            var w = await SeedEverythingAsync();
            var routeOne = Guid.NewGuid();
            await LimitAsync(routeOne, (AccessKind.Route, w.Basics.RouteId));

            await AsUserAsync(routeOne, async () =>
            {
                var scope = GetRequiredService<AccessScope>();
                var visible = (await scope.VisibleWellIdsAsync())!;
                var batteries = await scope.VisibleBatteryIdsAsync();
                var all = await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.Wells.Well, Guid>>().GetCountAsync();
                visible.Count.ShouldBeLessThan((int)all);
                Options.ManyWells = 0;

                Options.WholeFromShare = (decimal)visible.Count / all;
                (await WellsAskedForByIdAsync(visible, batteries)).ShouldBeFalse("seeing exactly the share set, the tenant's wells are read whole");
                Options.WholeFromShare = (decimal)(visible.Count + 1) / all;
                (await WellsAskedForByIdAsync(visible, batteries)).ShouldBeTrue("seeing less than the share set, the id list is used");
            });
        });
    }

    private async Task<bool> WellsAskedForByIdAsync(HashSet<Guid> visible, HashSet<Guid>? batteries)
    {
        var commands = await RowsRead.Commands(() => GetRequiredService<ReportWorld>().LoadAsync(visible, batteries));
        var wells = commands.Where(x => x.Text.Contains("FROM \"WsWells\"") && !x.Text.Contains("COUNT(")).ToList();
        wells.ShouldNotBeEmpty();
        return wells.Any(x => x.Parameters.Count > 0 && x.Text.Contains(" IN ("));
    }

    [Fact]
    public async Task Read_whole_the_world_still_holds_only_what_the_user_can_see()
    {
        var tenant = await NewTenantAsync("world-whole");
        await InTenantAsync(tenant, async () =>
        {
            var w = await SeedEverythingAsync();
            var routeOne = Guid.NewGuid();
            var nobody = Guid.NewGuid();
            await LimitAsync(routeOne, (AccessKind.Route, w.Basics.RouteId));
            await LimitAsync(nobody);
            Options.ManyWells = 0;
            Options.WholeFromShare = 0;

            await AsUserAsync(routeOne, async () =>
            {
                var visible = (await GetRequiredService<AccessScope>().VisibleWellIdsAsync())!;
                var world = await WorldAsync();
                world.Limited.ShouldBeTrue();
                world.Wells.Keys.OrderBy(x => x).ShouldBe(visible.OrderBy(x => x));
                world.Wells.ContainsKey(w.OtherWellId).ShouldBeFalse();
                world.Completions.Values.ShouldAllBe(x => visible.Contains(x.Completion.WellId));
                world.Completions.ShouldNotBeEmpty();
                world.CompletionsOf(w.OtherWellId).ShouldBeEmpty();
            });

            await AsUserAsync(nobody, async () =>
            {
                var world = await WorldAsync();
                world.Wells.ShouldBeEmpty();
                world.Completions.ShouldBeEmpty();
            });
        });
    }

    [Fact]
    public async Task Read_whole_a_well_or_lease_outside_the_users_access_is_still_not_there()
    {
        var tenant = await NewTenantAsync("world-whole-filters");
        await InTenantAsync(tenant, async () =>
        {
            var w = await SeedEverythingAsync();
            var routeOne = Guid.NewGuid();
            await LimitAsync(routeOne, (AccessKind.Route, w.Basics.RouteId));
            Options.ManyWells = 0;
            Options.WholeFromShare = 0;

            await AsUserAsync(routeOne, async () =>
            {
                await Should.ThrowAsync<EntityNotFoundException>(() => RunAsync("pre-pull", x => x.WellId = w.OtherWellId));

                var byLease = await RunAsync("well-list", x => x.LeaseId = w.Basics.Lease2Id);
                Lines(byLease).ShouldBeEmpty();
                byLease.FiltersText.ShouldContain("Lease: not found");
            });
        });
    }

    [Fact]
    public async Task The_id_list_is_used_up_to_the_point_set_and_not_beyond_it()
    {
        var tenant = await NewTenantAsync("world-boundary");
        await InTenantAsync(tenant, async () =>
        {
            var w = await SeedEverythingAsync();
            var routeOne = Guid.NewGuid();
            await LimitAsync(routeOne, (AccessKind.Route, w.Basics.RouteId));

            await AsUserAsync(routeOne, async () =>
            {
                var scope = GetRequiredService<AccessScope>();
                var visible = (await scope.VisibleWellIdsAsync())!;
                var batteries = await scope.VisibleBatteryIdsAsync();

                Options.WholeFromShare = 0;
                Options.ManyWells = visible.Count;
                (await WellsAskedForByIdAsync(visible, batteries)).ShouldBeTrue("at the point set, the id list is still used");
                Options.ManyWells = visible.Count - 1;
                (await WellsAskedForByIdAsync(visible, batteries)).ShouldBeFalse("one past the point set, the tenant's wells are read whole");
            });
        });
    }
}
