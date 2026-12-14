using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Tenants;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Access;

/// <summary>
/// The scope must give exactly the wells, batteries and leases the plain method gives
/// (<see cref="ReferenceReach"/>), whatever a user is assigned and however a well's history runs.
/// </summary>
public class ScopeMatchesReferenceTests : AccessTestBase
{
    private sealed record Field(Basics B, Guid Operator2Id, Guid Lease3Id, Guid Battery3Id, Guid SuperId, Well One, Completion OneC, Completion TwoC, Well Bare,
        Guid OfficeId, Guid EngineerId, Guid GroupId, Guid FourId);

    /// <summary>
    /// Wells 1 to 3 as in the scope's own tests; well 4 has two completions on different batteries and routes;
    /// well 5 has no completion at all; well 9 is another operator's.
    /// </summary>
    private async Task<Field> SeedAsync()
    {
        var b = await SeedBasicsAsync();
        var lists = GetRequiredService<IListsAppService>();
        var super = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.Superintendent, Name = "Sam Reyes" })).Id;
        var op2 = await GetRequiredService<IOperatorsAppService>().CreateAsync(new SaveOperatorDto { Name = "Outside Partners" });
        var lease3 = await GetRequiredService<ILeasesAppService>().CreateAsync(new SaveLeaseDto { OperatorId = op2.Id, Name = "Far Field" });
        var battery3 = await GetRequiredService<IBatteriesAppService>().CreateAsync(new SaveBatteryDto { OperatorId = op2.Id, Name = "Far Battery" });
        var batteries = GetRequiredService<IRepository<Battery, Guid>>();
        var battery1 = await batteries.GetAsync(b.BatteryId);
        battery1.RouteId = b.RouteId;
        await batteries.UpdateAsync(battery1, autoSave: true);

        var office = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.AreaOffice, Name = "North Office" })).Id;
        var engineer = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.Engineer, Name = "Ada Brandt" })).Id;
        var group = (await lists.CreateItemAsync(new SaveListItemDto { Kind = ListKind.WellGroup, Name = "Pilot" })).Id;

        // Well 1 is under the office and the engineer; well 2 under the engineer only; well 3 is shut in.
        var (one, oneC) = await AddWellAsync(b, "1", b.ActiveValues with { SuperintendentId = super, AreaOfficeId = office, EngineerId = engineer });
        var (_, twoC) = await AddWellAsync(b, "2", new AssignmentValues(b.Active, b.Oil, b.Rod, b.Battery2Id, ForemanId: b.Foreman2Id, RouteId: b.Route2Id, EngineerId: engineer));
        await AddWellAsync(b, "3", new AssignmentValues(b.ShutIn, b.Oil, b.Rod, b.Battery2Id, ForemanId: b.ForemanId, RouteId: b.Route2Id), leaseId: b.Lease2Id);
        await AddWellAsync(b, "9", new AssignmentValues(b.Active, b.Oil, b.Rod, battery3.Id), leaseId: lease3.Id);

        // Two completions in one well: the first on route A and battery 1, the second on no route and the far battery.
        var (four, _) = await AddWellAsync(b, "4", b.ActiveValues, leaseId: b.Lease2Id);
        var second = await GetRequiredService<CompletionManager>().CreateAsync(
            four, four.Wellbores.First().Id, null, new DateOnly(2024, 1, 1), new AssignmentValues(b.Active, b.Oil, b.Rod, battery3.Id));
        await GetRequiredService<IRepository<Completion, Guid>>().InsertAsync(second, autoSave: true);

        // Wells 4 and 5 are in the well group; 5 has no completion, so only its group or its name can reach it.
        four.WellGroupId = group;
        await GetRequiredService<IRepository<Well, Guid>>().UpdateAsync(four, autoSave: true);
        var bare = await GetRequiredService<WellManager>().CreateAsync(b.LeaseId, "5", null);
        bare.WellGroupId = group;
        await GetRequiredService<IRepository<Well, Guid>>().InsertAsync(bare, autoSave: true);
        return new Field(b, op2.Id, lease3.Id, battery3.Id, super, one, oneC, twoC, bare, office, engineer, group, four.Id);
    }

    private static IEnumerable<(string Name, AccessSelection Selection)> Selections(Field f)
    {
        var b = f.B;
        yield return ("nothing", Limited());
        yield return ("operator", Limited((AccessKind.Operator, b.OperatorId)));
        yield return ("other operator", Limited((AccessKind.Operator, f.Operator2Id)));
        yield return ("lease 1", Limited((AccessKind.Lease, b.LeaseId)));
        yield return ("lease 2", Limited((AccessKind.Lease, b.Lease2Id)));
        yield return ("far lease", Limited((AccessKind.Lease, f.Lease3Id)));
        yield return ("route A", Limited((AccessKind.Route, b.RouteId)));
        yield return ("route B", Limited((AccessKind.Route, b.Route2Id)));
        yield return ("battery 1", Limited((AccessKind.Battery, b.BatteryId)));
        yield return ("battery 2", Limited((AccessKind.Battery, b.Battery2Id)));
        yield return ("far battery", Limited((AccessKind.Battery, f.Battery3Id)));
        yield return ("foreman 1", Limited((AccessKind.Foreman, b.ForemanId)));
        yield return ("foreman 2", Limited((AccessKind.Foreman, b.Foreman2Id)));
        yield return ("superintendent", Limited((AccessKind.Superintendent, f.SuperId)));
        yield return ("area office", Limited((AccessKind.AreaOffice, f.OfficeId)));
        yield return ("engineer", Limited((AccessKind.Engineer, f.EngineerId)));
        yield return ("well group", Limited((AccessKind.WellGroup, f.GroupId)));
        yield return ("status active", Limited((AccessKind.Status, b.Active)));
        yield return ("status shut in", Limited((AccessKind.Status, b.ShutIn)));
        yield return ("one well", Limited((AccessKind.Well, f.One.Id)));
        yield return ("a well with no completion, and one that is no well", Limited((AccessKind.Well, f.Bare.Id), (AccessKind.Well, Guid.NewGuid())));
        yield return ("engineer and a named well", Limited((AccessKind.Engineer, f.EngineerId), (AccessKind.Well, f.FourId)));
        yield return ("status and route", Limited((AccessKind.Status, b.ShutIn), (AccessKind.Route, b.RouteId)));
        yield return ("someone unknown", Limited((AccessKind.Foreman, Guid.NewGuid()), (AccessKind.Route, Guid.NewGuid())));
        yield return ("lease and route", Limited((AccessKind.Lease, b.Lease2Id), (AccessKind.Route, b.RouteId)));
        yield return ("operator and battery", Limited((AccessKind.Operator, f.Operator2Id), (AccessKind.Battery, b.Battery2Id)));
        yield return ("everything", Limited(
            (AccessKind.Operator, b.OperatorId), (AccessKind.Lease, f.Lease3Id), (AccessKind.Route, b.Route2Id), (AccessKind.Battery, b.BatteryId),
            (AccessKind.Foreman, b.Foreman2Id), (AccessKind.Superintendent, f.SuperId)));
        yield return ("every kind there is", Limited(
            (AccessKind.Operator, f.Operator2Id), (AccessKind.Lease, b.Lease2Id), (AccessKind.Route, b.RouteId), (AccessKind.Battery, b.Battery2Id),
            (AccessKind.Foreman, b.ForemanId), (AccessKind.Superintendent, f.SuperId), (AccessKind.AreaOffice, f.OfficeId),
            (AccessKind.Engineer, f.EngineerId), (AccessKind.WellGroup, f.GroupId), (AccessKind.Status, b.ShutIn), (AccessKind.Well, f.Bare.Id)));
    }

    private async Task AllMatchAsync(Field f, string when)
    {
        foreach (var (name, selection) in Selections(f))
        {
            await ShouldMatchReferenceAsync(selection, $"{when}, {name}");
            var user = Guid.NewGuid();
            await LimitAsync(user, selection.Assigned.SelectMany(x => x.Value.Select(id => (x.Key, id))).ToArray());
            await LeasesShouldMatchReferenceAsync(user, $"{when}, {name}");
        }
    }

    [Theory]
    [InlineData(TenantTier.Shared)]
    [InlineData(TenantTier.Dedicated)]
    public async Task Every_kind_and_mixture_gives_the_same_on_both_tiers(TenantTier tier)
    {
        var tenant = await NewTenantAsync($"ref-{tier}".ToLowerInvariant(), tier);
        await InTenantAsync(tenant, async () => await AllMatchAsync(await SeedAsync(), "as seeded"));
    }

    [Fact]
    public async Task A_superseded_row_and_a_row_not_yet_in_force_do_not_count()
    {
        var tenant = await NewTenantAsync("ref-history");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            var b = f.B;

            // Well 1 left route A for route B ten days ago; its older row still names route A.
            await ChangeAsync(await CompletionAsync(f.OneC.Id), 10, b.ActiveValues with { RouteId = b.Route2Id, BatteryId = b.Battery2Id });
            // Well 2 came to route A three days ago.
            await ChangeAsync(await CompletionAsync(f.TwoC.Id), 3, new AssignmentValues(b.Active, b.Oil, b.Rod, b.BatteryId, RouteId: b.RouteId));
            await AllMatchAsync(f, "after the moves");

            var routeA = Limited((AccessKind.Route, b.RouteId));
            (await Scope.VisibleWellIdsAsync(routeA))!.ShouldNotContain(f.One.Id, "its row in force today names route B");

            // Five days ago, well 2's move was still in the future and well 1's was already in force.
            using (TestClock.At(DateTime.UtcNow.AddDays(-5)))
            {
                await AllMatchAsync(f, "five days ago");
                (await Scope.VisibleWellIdsAsync(routeA))!.ShouldNotContain(f.TwoC.WellId, "its move to route A had not come yet");
            }

            // Thirty days ago neither had happened.
            using (TestClock.At(DateTime.UtcNow.AddDays(-30)))
            {
                await AllMatchAsync(f, "thirty days ago");
                (await Scope.VisibleWellIdsAsync(routeA))!.ShouldContain(f.One.Id);
            }
        });
    }

    [Fact]
    public async Task A_well_seen_through_one_completion_shows_the_battery_of_its_other()
    {
        var tenant = await NewTenantAsync("ref-two");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedAsync();
            // Route A reaches well 4 through its first completion; its second flows to the far battery.
            var batteries = await Scope.VisibleBatteryIdsAsync(Limited((AccessKind.Route, f.B.RouteId)));
            batteries!.ShouldContain(f.Battery3Id);
            // A lease alone does the same, with none of the four assignment kinds.
            (await Scope.VisibleBatteryIdsAsync(Limited((AccessKind.Lease, f.B.Lease2Id))))!.ShouldContain(f.Battery3Id);
            // A well with no completion is reached by its lease and feeds nothing.
            (await Scope.VisibleWellIdsAsync(Limited((AccessKind.Lease, f.B.LeaseId))))!.ShouldContain(f.Bare.Id);
            (await Scope.VisibleWellIdsAsync(Limited((AccessKind.Route, f.B.RouteId))))!.ShouldNotContain(f.Bare.Id);
        });
    }

    [Fact]
    public async Task Rows_read_can_be_counted()
    {
        var tenant = await NewTenantAsync("ref-count");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            await AddWellAsync(b, "1");
            await AddWellAsync(b, "2");
            await AddWellAsync(b, "3");
            var wells = GetRequiredService<IRepository<Well, Guid>>();
            var query = (await wells.GetQueryableAsync()).Select(x => x.Id);

            (await RowsRead.Count(async () => (await GetRequiredService<Volo.Abp.Linq.IAsyncQueryableExecuter>().ToListAsync(query)).Count.ShouldBe(3))).ShouldBe(4, "three rows and the read that found the end");
            (await RowsRead.Count(() => Task.CompletedTask)).ShouldBe(0);
        });
    }
}

/// <summary>The same comparison over the demo tenant, with selections drawn from what the demo data holds.</summary>
[Collection(SharedDemoLoad.Collection)]
public class ScopeMatchesReferenceOnDemoTests : AccessTestBase
{
    [Fact]
    public async Task The_demo_tenant_gives_the_same_wells_and_batteries()
    {
        var tenant = await LoadedDemoTenantAsync();
        await InTenantAsync(tenant, async () =>
        {
            var history = await GetRequiredService<IRepository<CompletionAssignment, Guid>>().GetListAsync();
            var pools = new Dictionary<AccessKind, Guid[]>
            {
                [AccessKind.Operator] = (await GetRequiredService<IRepository<Operator, Guid>>().GetListAsync()).Select(x => x.Id).OrderBy(x => x).ToArray(),
                [AccessKind.Lease] = (await GetRequiredService<IRepository<Lease, Guid>>().GetListAsync()).Select(x => x.Id).OrderBy(x => x).ToArray(),
                [AccessKind.Battery] = (await GetRequiredService<IRepository<Battery, Guid>>().GetListAsync()).Select(x => x.Id).OrderBy(x => x).ToArray(),
                [AccessKind.Route] = history.Where(x => x.RouteId != null).Select(x => x.RouteId!.Value).Distinct().OrderBy(x => x).ToArray(),
                [AccessKind.Foreman] = history.Where(x => x.ForemanId != null).Select(x => x.ForemanId!.Value).Distinct().OrderBy(x => x).ToArray(),
                [AccessKind.Superintendent] = history.Where(x => x.SuperintendentId != null).Select(x => x.SuperintendentId!.Value).Distinct().OrderBy(x => x).ToArray()
            };
            var kinds = pools.Where(x => x.Value.Length > 0).Select(x => x.Key).OrderBy(x => x).ToArray();
            kinds.Length.ShouldBeGreaterThanOrEqualTo(4);

            // Each kind alone, one id at a time.
            foreach (var kind in kinds)
            {
                foreach (var id in pools[kind].Take(6))
                {
                    await ShouldMatchReferenceAsync(Limited((kind, id)), $"{kind} {id}");
                }
            }

            // Mixtures: one to three kinds, one to four ids of each.
            for (var seed = 1; seed <= 24; seed++)
            {
                var random = new Random(seed);
                var assigned = kinds.OrderBy(_ => random.Next()).Take(random.Next(1, 4))
                    .SelectMany(kind => pools[kind].OrderBy(_ => random.Next()).Take(random.Next(1, 5)).Select(id => (kind, id))).ToArray();
                await ShouldMatchReferenceAsync(Limited(assigned), $"seed {seed}");
            }
        });
    }
}
