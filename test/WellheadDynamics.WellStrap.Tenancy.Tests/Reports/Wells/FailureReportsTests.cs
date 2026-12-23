using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.JobCosts;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Reports.Wells;

/// <summary>What fails, and which wells keep failing. A failure is an event with what failed or its cause picked.</summary>
public class FailureReportsTests : ReportTestBase
{
    private static readonly DateOnly D1 = new(2025, 3, 1);
    private static DateOnly Day(int n) => D1.AddDays(n - 1);
    private static DateTime At(int day, int hour) => Day(day).ToDateTime(new TimeOnly(hour, 0));
    private static int Col(ReportResultDto result, string key) => result.Info.Columns.FindIndex(x => x.Key == key);
    private static void March(RunReportDto x) => (x.From, x.To) = (Day(1), Day(31));
    private WellEventManager Events => GetRequiredService<WellEventManager>();
    private JobCostManager Costs => GetRequiredService<JobCostManager>();

    private async Task<Guid?> ItemAsync(ListKind kind, string? name) =>
        name == null ? null : (await StoredAsync<ListItem>(x => x.Kind == kind && x.Name == name)).Single().Id;

    /// <summary>An event filed on <paramref name="day"/>, down for <paramref name="hoursDown"/> from midnight if any, with one cost line if any.</summary>
    private async Task FailAsync(Well well, int day, string? failed, string? cause, int hoursDown = 0, decimal cost = 0)
    {
        var e = await Events.CreateAsync(well, new WellEventValues(
            WellEventCategory.Subsurface, $"Job on day {day}", WorkStarted: Day(day),
            DownFrom: hoursDown > 0 ? At(day, 0) : null, BackOn: hoursDown > 0 ? At(day, 0).AddHours(hoursDown) : null,
            WhatFailedId: await ItemAsync(ListKind.FailedItem, failed), FailureCauseId: await ItemAsync(ListKind.FailureCause, cause)));
        if (cost > 0)
        {
            var item = (await GetRequiredService<IJobCostListsAppService>().GetExpenseItemsAsync(true)).Items.First().Id;
            var logged = await Events.SetDayAsync(e, null, Day(day), 8, null);
            await Costs.AddAsync(e, logged.Id, new CostValues(item, cost));
        }
    }

    private record Field(Basics B, Well One, Well Two, Well Far, Well Quiet);

    /// <summary>
    /// Well 1 of the first lease: rods to corrosion on days 2 (a day down, 1,000.00) and 20 (half a day,
    /// 500.25), and an event on day 10 with nothing picked. Well 2: rods to wear on day 5, and once
    /// before the month, on Feb 20. The well on the second lease: a pump with no cause on day 8
    /// (200.00) and wear with nothing said to have failed on day 9. Well 3 never fails.
    /// </summary>
    private async Task<Field> SeedFieldAsync()
    {
        var b = await SeedBasicsAsync();
        var one = (await AddWellAsync(b, "1")).well;
        var two = (await AddWellAsync(b, "2")).well;
        var quiet = (await AddWellAsync(b, "3")).well;
        var far = (await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id)).well;

        await FailAsync(one, 2, "Rods", "Corrosion", hoursDown: 24, cost: 1000);
        await FailAsync(one, 20, "Rods", "Corrosion", hoursDown: 12, cost: 500.25m);
        await FailAsync(one, 10, null, null, cost: 75);
        await FailAsync(two, 5, "Rods", "Wear");
        await FailAsync(two, -8, "Rods", "Wear");
        await FailAsync(far, 8, "Pump", null, cost: 200);
        await FailAsync(far, 9, null, "Wear");
        return new Field(b, one, two, far, quiet);
    }

    [Fact]
    public async Task Failures_counts_by_what_failed_and_cause()
    {
        var tenant = await NewTenantAsync("rf-failures");
        await SetZoneAsync(tenant, "UTC");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();

            var result = await RunAsync("failures", March);

            (result.Info.Title, result.Info.GroupLabel).ShouldBe(("Failures", "What failed"));
            result.Info.Columns.Select(x => x.Label).ShouldBe(new[] { "Cause", "Failures", "Wells", "Days down", "Job cost" });
            // The group with most failures first; nothing picked on one side reads "(not given)" and comes last.
            // Two rod failures to corrosion on one well: two failures, one well. The event with nothing picked,
            // and the one before the month, are not counted.
            Lines(result).ShouldBe(new[]
            {
                "Rods | Corrosion | 2 | 1 | 1.5 | 1500.25",
                "Rods | Wear | 1 | 1 |  | ",
                "Pump | (not given) | 1 | 1 |  | 200",
                "(not given) | Wear | 1 | 1 |  | "
            });
            result.Totals![Col(result, "failures")].ShouldBe(5);
            result.Totals[Col(result, "daysDown")].ShouldBe(1.5m);
            result.Totals[Col(result, "jobCost")].ShouldBe(1700.25m);
            // Wells are not added up: a well on two lines would be counted twice.
            result.Totals[Col(result, "wells")].ShouldBeNull();

            // The usual filters narrow it.
            Lines(await RunAsync("failures", x => { March(x); x.LeaseId = f.B.Lease2Id; })).ShouldBe(new[]
            {
                "Pump | (not given) | 1 | 1 |  | 200", "(not given) | Wear | 1 | 1 |  | "
            });
            Lines(await RunAsync("failures", x => (x.From, x.To) = (Day(20), Day(31)))).ShouldBe(new[] { "Rods | Corrosion | 1 | 1 | 0.5 | 500.25" });
            // Before the month: the earlier wear failure is there on its own days.
            Lines(await RunAsync("failures", x => (x.From, x.To) = (Day(-10), Day(-1)))).ShouldBe(new[] { "Rods | Wear | 1 | 1 |  | " });
        });
    }

    [Fact]
    public async Task Failures_shows_no_money_to_someone_who_may_not_see_job_costs()
    {
        var tenant = await NewTenantAsync("rf-money");
        await SetZoneAsync(tenant, "UTC");
        await InTenantAsync(tenant, async () =>
        {
            await SeedFieldAsync();
            using (Permissions.Deny(WellStrapPermissions.JobCosts.Default, WellStrapPermissions.JobCosts.Edit))
            {
                var result = await RunAsync("failures", March);

                Lines(result).ShouldBe(new[]
                {
                    "Rods | Corrosion | 2 | 1 | 1.5 | ", "Rods | Wear | 1 | 1 |  | ", "Pump | (not given) | 1 | 1 |  | ", "(not given) | Wear | 1 | 1 |  | "
                });
                result.Totals![Col(result, "jobCost")].ShouldBeNull();
                result.Totals[Col(result, "failures")].ShouldBe(5);
                result.Groups.SelectMany(x => x.Subtotals ?? Array.Empty<object?>()).ShouldNotContain(x => x is decimal && (decimal)x >= 200);
            }
        });
    }

    [Fact]
    public async Task Failures_counts_a_well_still_down_to_now()
    {
        var tenant = await NewTenantAsync("rf-still");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var well = (await AddWellAsync(b, "1")).well;
            await Events.CreateAsync(well, new WellEventValues(
                WellEventCategory.Subsurface, "Rod part", DownFrom: DateTime.Today.AddDays(-3).AddHours(6),
                WhatFailedId: await ItemAsync(ListKind.FailedItem, "Rods")));
            var today = DateOnly.FromDateTime(DateTime.Today);

            var result = await RunAsync("failures", x => (x.From, x.To) = (today.AddDays(-7), today));

            var days = (decimal)result.Groups.Single().Rows.Single().Cells[Col(result, "daysDown")]!;
            days.ShouldBeInRange(1.5m, 4.5m);
        });
    }

    [Fact]
    public async Task Failure_frequency_ranks_the_wells_and_looks_back_for_the_one_before()
    {
        var tenant = await NewTenantAsync("rf-frequency");
        await SetZoneAsync(tenant, "UTC");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();

            var result = await RunAsync("failure-frequency", March);

            (result.Info.Title, result.Info.GroupLabel).ShouldBe(("Failure frequency by well", null));
            result.Info.Columns.Select(x => x.Label).ShouldBe(new[]
            {
                "Well", "Failures", "Per year", "Last failure", "What failed", "Cause", "Days since the one before", "Days down"
            });
            // Most failures first, then by lease and well. 2 in 31 days is 23.5 a year; 1 is 11.8.
            // Well 2's one before was on Feb 20, before the range: 13 days. The well that never failed has no line.
            Lines(result).ShouldBe(new[]
            {
                "Arroyo State # 1 | 2 | 23.5 | 2025-03-20 | Rods | Corrosion | 18 | 1.5",
                "Bluff Unit # 1 | 2 | 23.5 | 2025-03-09 |  | Wear | 1 | ",
                "Arroyo State # 2 | 1 | 11.8 | 2025-03-05 | Rods | Wear | 13 | "
            });
            result.Groups.Single().Rows.Select(x => x.Note).ShouldAllBe(x => x == "Failed again within 90 days");
            result.Totals![Col(result, "failures")].ShouldBe(5);
            result.Totals[Col(result, "daysDown")].ShouldBe(1.5m);

            Lines(await RunAsync("failure-frequency", x => { March(x); x.LeaseId = f.B.Lease2Id; })).Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task Failing_again_is_marked_under_ninety_days_and_not_at_ninety()
    {
        var tenant = await NewTenantAsync("rf-ninety");
        await SetZoneAsync(tenant, "UTC");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var soon = (await AddWellAsync(b, "1")).well;
            var later = (await AddWellAsync(b, "2")).well;
            var once = (await AddWellAsync(b, "3")).well;
            await FailAsync(soon, 1, "Pump", "Wear");
            await FailAsync(soon, 90, "Pump", "Wear");
            await FailAsync(later, 1, "Pump", "Wear");
            await FailAsync(later, 91, "Pump", "Wear");
            await FailAsync(once, 50, "Tubing", null);

            // 73 days: one failure in it is 5 a year, exactly.
            var result = await RunAsync("failure-frequency", x => (x.From, x.To) = (Day(40), Day(112)));

            Lines(result).ShouldBe(new[]
            {
                "Arroyo State # 1 | 1 | 5 | 2025-05-29 | Pump | Wear | 89 | ",
                "Arroyo State # 2 | 1 | 5 | 2025-05-30 | Pump | Wear | 90 | ",
                "Arroyo State # 3 | 1 | 5 | 2025-04-19 | Tubing |  |  | "
            });
            result.Groups.Single().Rows.Select(x => x.Note).ShouldBe(new[] { "Failed again within 90 days", null, null });
        });
    }

    /// <summary>Its lines are counts and name no well, so the counting itself must keep to what the user may see.</summary>
    [Fact]
    public async Task Failures_counts_only_what_the_user_can_see()
    {
        var tenant = await NewTenantAsync("rf-limited");
        await SetZoneAsync(tenant, "UTC");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();

            // The first route has the first lease's wells: the pump and the unexplained wear are on the other.
            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, f.B.RouteId));
            await AsUserAsync(user, async () =>
            {
                var result = await RunAsync("failures", March);
                Lines(result).ShouldBe(new[] { "Rods | Corrosion | 2 | 1 | 1.5 | 1500.25", "Rods | Wear | 1 | 1 |  | " });
                result.Totals![Col(result, "failures")].ShouldBe(3);
                result.Totals[Col(result, "jobCost")].ShouldBe(1500.25m);
                Lines(await RunAsync("failure-frequency", March)).Select(x => x.Split(" | ")[0]).ShouldBe(new[] { "Arroyo State # 1", "Arroyo State # 2" });
            });

            var nobody = Guid.NewGuid();
            await LimitAsync(nobody);
            await AsUserAsync(nobody, async () =>
            {
                (await RunAsync("failures", March)).Groups.ShouldBeEmpty();
                (await RunAsync("failure-frequency", March)).Groups.ShouldBeEmpty();
            });
        });
    }
}
