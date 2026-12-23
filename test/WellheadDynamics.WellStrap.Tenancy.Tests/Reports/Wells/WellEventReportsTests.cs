using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Reports.Wells;

public class WellEventReportsTests : ReportTestBase
{
    private static readonly DateOnly D1 = new(2025, 3, 1);
    private static DateOnly Day(int n) => D1.AddDays(n - 1);
    private static DateTime At(int day, int hour, int minute = 0) => Day(day).ToDateTime(new TimeOnly(hour, minute));
    private static int Col(ReportResultDto result, string key) => result.Info.Columns.FindIndex(x => x.Key == key);
    private WellEventManager Events => GetRequiredService<WellEventManager>();

    private record Field(Basics B, Well One, Completion OneCompletion, Well Two, Well Far);

    /// <summary>
    /// Well 1 on the first lease: down 6:10 to 11:40 on day 2, and again from noon on day 4 to noon on day 6,
    /// with a second event inside that stretch. Well 2 has an event that never stopped it. The well on
    /// the second lease is down from 18:00 on day 3 and still is.
    /// </summary>
    private async Task<Field> SeedFieldAsync()
    {
        var b = await SeedBasicsAsync();
        var (one, oneCompletion) = await AddWellAsync(b, "1");
        var two = (await AddWellAsync(b, "2")).well;
        var far = (await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id)).well;
        var reasons = (await StoredAsync<ListItem>(x => x.Kind == ListKind.EventReason)).ToDictionary(x => x.Name, x => x.Id);
        var complete = (await StoredAsync<ListItem>(x => x.Kind == ListKind.EventStatus && x.Name == "Complete")).Single().Id;

        await Events.CreateAsync(one, new WellEventValues(WellEventCategory.Surface, "Breaker tripped", reasons["Electrical"], complete, At(2, 6, 10), At(2, 11, 40)));
        await Events.CreateAsync(one, new WellEventValues(
            WellEventCategory.Subsurface, "Pump change", reasons["Pump change"], complete, At(4, 12), At(6, 12),
            WhatFailedId: (await StoredAsync<ListItem>(x => x.Kind == ListKind.FailedItem && x.Name == "Pump")).Single().Id,
            FailureCauseId: (await StoredAsync<ListItem>(x => x.Kind == ListKind.FailureCause && x.Name == "Wear")).Single().Id));
        await Events.CreateAsync(one, new WellEventValues(WellEventCategory.Subsurface, "Waited on rig", DownFrom: At(5, 0), BackOn: At(5, 8)));
        await Events.CreateAsync(two, new WellEventValues(WellEventCategory.Surface, "Painted the unit", WorkStarted: Day(3), WorkEnded: Day(3)));
        await Events.MarkDownAsync(far, At(3, 18), reasons["Tubing leak"], null);
        return new Field(b, one, oneCompletion, two, far);
    }

    [Fact]
    public async Task Downtime_adds_up_each_wells_hours_inside_the_range_counting_overlaps_once()
    {
        var tenant = await NewTenantAsync("rwe-downtime");
        // The ten days are whole days of 24 hours whatever zone this machine is in.
        await SetZoneAsync(tenant, "UTC");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();

            var result = await RunAsync("downtime", x => { x.From = Day(1); x.To = Day(10); });
            result.Info.GroupLabel.ShouldBe("Lease");
            // Well 1: 5.5 hours, then 48 with the inner event not counted again. Well 2 was never down, so it is not listed.
            // The other well: 6 hours of day 3 and seven whole days.
            Lines(result).ShouldBe(new[] { "Arroyo State | 1 | 3 | 53.5 | 22.29", "Bluff Unit | 1 | 1 | 174 | 72.5" });
            result.Totals![Col(result, "hoursDown")].ShouldBe(227.5m);
            result.Groups[0].Subtotals![Col(result, "hoursDown")].ShouldBe(53.5m);

            // Only the hours inside the range: day 5 is wholly down, day 4 from noon.
            Lines(await RunAsync("downtime", x => { x.From = Day(5); x.To = Day(5); })).ShouldBe(new[] { "Arroyo State | 1 | 1 | 24 | 100", "Bluff Unit | 1 | 0 | 24 | 100" });
            Lines(await RunAsync("downtime", x => { x.From = Day(4); x.To = Day(4); x.LeaseId = f.B.LeaseId; })).ShouldBe(new[] { "Arroyo State | 1 | 1 | 12 | 50" });
            (await RunAsync("downtime", x => { x.From = new DateOnly(2025, 1, 1); x.To = new DateOnly(2025, 1, 31); })).RowCount.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Downtime_agrees_with_the_hours_stored_beside_each_days_allocation()
    {
        var tenant = await NewTenantAsync("rwe-agree");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            await GetRequiredService<WellTestManager>().SetAsync(f.OneCompletion, new DateOnly(2025, 2, 20), new WellTestValues(Oil: 6, UseForAllocation: true), true);
            for (var day = 1; day <= 8; day++)
            {
                await DirectOnAsync(f.B.BatteryId, Day(day), 20, 0, 0);
            }

            await GetRequiredService<AllocationCalculator>().RebuildAsync(f.B.BatteryId);
            var stored = (await StoredAsync<WellDailyAllocation>(x => x.CompletionId == f.OneCompletion.Id)).Sum(x => x.HoursDown);

            var result = await RunAsync("downtime", x => { x.From = Day(1); x.To = Day(8); x.LeaseId = f.B.LeaseId; });
            result.Totals![Col(result, "hoursDown")].ShouldBe(stored);
            stored.ShouldBe(53.5m);

            // And the daily allocations report shows the same hours day by day.
            var daily = await RunAsync("well-allocations-daily", x => { x.From = Day(1); x.To = Day(8); x.LeaseId = f.B.LeaseId; });
            Column(daily, "hoursDown").Cast<decimal>().Sum().ShouldBe(53.5m);
        });
    }

    [Fact]
    public async Task Well_events_lists_what_happened_by_the_day_it_is_filed_under()
    {
        var tenant = await NewTenantAsync("rwe-events");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();

            var result = await RunAsync("well-events", x => { x.From = Day(1); x.To = Day(4); });
            Lines(result).ShouldBe(new[]
            {
                "Arroyo State | 2025-03-02 | 1 | Breaker tripped | Surface | Electrical | Complete | 2025-03-02 06:10 | 2025-03-02 11:40 | 5.5 |  | ",
                "Arroyo State | 2025-03-03 | 2 | Painted the unit | Surface |  |  |  |  |  |  | ",
                "Arroyo State | 2025-03-04 | 1 | Pump change | Subsurface | Pump change | Complete | 2025-03-04 12:00 | 2025-03-06 12:00 | 48 | Pump | Wear",
                "Bluff Unit | 2025-03-03 | 1 | Tubing leak | Other | Tubing leak |  | 2025-03-03 18:00 | Still down |  |  | "
            });

            // Both need only Wells.
            using (Permissions.Deny(WellStrapPermissions.Gauging.Default, WellStrapPermissions.Production.Default))
            {
                (await Reports.GetListAsync()).Select(x => x.Key).ShouldContain("downtime");
                (await Reports.GetListAsync()).Single(x => x.Key == "well-events").Group.ShouldBe(ReportGroup.Wells);
            }

            // Someone limited to the first route sees their wells' events and downtime, and totals that are theirs.
            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, f.B.RouteId));
            await AsUserAsync(user, async () =>
            {
                (await RunAsync("well-events", x => { x.From = Day(1); x.To = Day(10); })).Groups.Select(x => x.Heading).ShouldBe(new[] { "Arroyo State" });
                var mine = await RunAsync("downtime", x => { x.From = Day(1); x.To = Day(10); });
                mine.Totals![Col(mine, "hoursDown")].ShouldBe(53.5m);
            });
        });
    }
}
