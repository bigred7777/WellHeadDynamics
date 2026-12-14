using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Reports.Wells;
using WellheadDynamics.WellStrap.Tenancy.Access;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Reports;

/// <summary>What a report run holds, and how quickly it can be asked.</summary>
public class ReportWorldTests : LargeTenantTestBase
{
    private static readonly DateOnly Today = new(2026, 12, 13);

    private async Task<ReportWorld> WorldAsync()
    {
        var scope = GetRequiredService<WellheadDynamics.WellStrap.Access.AccessScope>();
        var world = GetRequiredService<ReportWorld>();
        await world.LoadAsync(await scope.VisibleWellIdsAsync(), await scope.VisibleBatteryIdsAsync());
        return world;
    }

    [Fact]
    public async Task A_wells_completions_come_in_number_order_and_a_well_without_any_has_none()
    {
        var tenant = await NewTenantAsync("world-lookup");
        Guid two = default, one = default, none = default;
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (wellTwo, first) = await AddWellAsync(b, "2");
            var (wellOne, _) = await AddWellAsync(b, "1");
            two = wellTwo.Id;
            one = wellOne.Id;
            await GetRequiredService<IWellsAppService>().AddCompletionAsync(two, first.WellboreId, new SaveCompletionDto
            {
                Name = "Upper", FirstAssignment = new SaveAssignmentDto { EffectiveDate = new DateOnly(2021, 1, 1), StatusId = b.Active }
            });
            var bare = new Well(Guid.NewGuid(), Guid.NewGuid(), b.LeaseId, "3", null, tenant);
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Well, Guid>>().InsertAsync(bare, autoSave: true);
            none = bare.Id;
        });

        await InTenantAsync(tenant, async () =>
        {
            var world = await WorldAsync();
            world.CompletionsOf(two).Select(x => x.Completion.Number).ShouldBe(new[] { 1, 2 });
            world.CompletionsOf(one).Select(x => x.Completion.Number).ShouldBe(new[] { 1 });
            world.CompletionsOf(none).ShouldBeEmpty();
            world.CompletionsOf(Guid.NewGuid()).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Building_the_well_list_for_many_wells_does_not_search_every_completion_for_each_well()
    {
        // A tenant known only by an id, as the SQL Server check uses: the builder gives it its lists.
        using var asTenant = CurrentTenant.Change(Guid.NewGuid());
        await BuildLargeTenantAsync(10_000);
        await WithUnitOfWorkAsync(async () =>
        {
            var world = await WorldAsync();
            var clock = Stopwatch.StartNew();
            var context = new ReportContext(world, new RunReportDto { Key = "well-list" }, default, default, Today, null);
            var rows = await new WellListReport().RunAsync(context);
            clock.Stop();

            rows.Count.ShouldBe(10_000);
            // Searching every completion for each well took over three seconds here; a lookup takes a fraction of one.
            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
        });
    }

    [Fact]
    public async Task The_well_list_report_through_the_service_does_not_pay_to_have_its_reading_watched()
    {
        using var asTenant = CurrentTenant.Change(Guid.NewGuid());
        var facts = await BuildLargeTenantAsync(10_000);
        var user = Guid.NewGuid();
        await WithUnitOfWorkAsync(() => LimitAsync(user, (WellheadDynamics.WellStrap.Access.AccessKind.Lease, facts.LeaseOfMostId)));
        var reports = GetRequiredService<IReportsAppService>();

        // Once to warm up, then the one that is timed.
        await WithUnitOfWorkAsync(() => AsUserAsync(user, () => reports.RunAsync(new RunReportDto { Key = "well-list" })));
        await WithUnitOfWorkAsync(() => AsUserAsync(user, async () =>
        {
            var clock = Stopwatch.StartNew();
            var result = await reports.RunAsync(new RunReportDto { Key = "well-list" });
            clock.Stop();

            result.RowCount.ShouldBe(facts.OnLeaseOfMost);
            // With every record it read looked through for changes this took four to five seconds here.
            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2.5));
        }));
    }
}
