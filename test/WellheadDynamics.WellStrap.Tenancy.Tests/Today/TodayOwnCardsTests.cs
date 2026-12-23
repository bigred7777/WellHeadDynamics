using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Today;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Today;

/// <summary>
/// The three cards with rules of their own: down now, no gauge yesterday, well tests overdue. Each is
/// held to the number its report or list gives.
/// </summary>
public class TodayOwnCardsTests : TodayTestBase
{
    private async Task DownAsync(Well well, double hoursAgo, Guid? reason = null, DateTime? backOn = null) =>
        await Events.CreateAsync(well, new WellEventValues(
            WellEventCategory.Surface, "Unit down", DownFrom: DateTime.Now.AddHours(-hoursAgo), BackOn: backOn, ReasonId: reason));

    [Fact]
    public async Task Down_now_lists_wells_that_are_down_longest_first_and_marks_those_past_the_limit()
    {
        var tenant = await NewTenantAsync("to-down");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var wells = new Well[5];
            for (var n = 0; n < 5; n++)
            {
                wells[n] = (await AddWellAsync(b, (n + 1).ToString())).well;
            }

            var reason = (await ItemAsync(WellheadDynamics.WellStrap.Lists.ListKind.EventReason, "Rod part"))!.Value;
            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 2, DaysBetweenTests = 90, PercentUnderTarget = 20 });
            await DownAsync(wells[0], 12);
            await DownAsync(wells[1], 49, reason);
            await DownAsync(wells[2], 47);
            await DownAsync(wells[3], 300);
            // Back on: not down now.
            await Events.CreateAsync(wells[4], new WellEventValues(
                WellEventCategory.Surface, "Was down", DownFrom: DateTime.Now.AddHours(-30), BackOn: DateTime.Now.AddHours(-20)));

            var card = await CardAsync("down-now");

            // Two days is 48 hours: 47 is not past it, 49 is.
            Lines(card).ShouldBe(new[]
            {
                "Arroyo State # 4 · Unit down | MARKED 12.5 days",
                "Arroyo State # 2 · Rod part | MARKED 2.0 days",
                "Arroyo State # 3 · Unit down | 2.0 days",
                "Arroyo State # 1 · Unit down | 0.5 days"
            });
            card.Count.ShouldBe(4);
            card.Lines[0].WellId.ShouldBe(wells[3].Id);

            // The number the events list gives as down now.
            var list = await GetRequiredService<IWellEventsAppService>().GetListAsync(new WellEventListInput());
            list.DownNowCount.ShouldBe(card.Count);

            // The limit is the tenant's: at twenty days nothing is past it but the count is the same.
            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 20, DaysBetweenTests = 90, PercentUnderTarget = 20 });
            var relaxed = await CardAsync("down-now");
            (relaxed.Count, relaxed.Lines.Count(x => x.Marked)).ShouldBe((4, 0));
        });
    }

    [Fact]
    public async Task No_gauge_yesterday_lists_what_is_in_use_and_was_not_entered()
    {
        var tenant = await NewTenantAsync("to-gauge");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var missed1 = (await AddTankAsync(b.BatteryId, "Tank 1")).Id;
            var missed2 = (await AddTankAsync(b.BatteryId, "Tank 2")).Id;
            var gauged = (await AddTankAsync(b.BatteryId, "Tank 3")).Id;
            var newToday = (await AddTankAsync(b.BatteryId, "Tank 4")).Id;
            await AddTankAsync(b.BatteryId, "Tank 5 never gauged");
            var retired = await AddTankAsync(b.BatteryId, "Tank 6 retired");
            var meter = (await AddMeterAsync(b.BatteryId, "Sales meter")).Id;
            var readMeter = (await AddMeterAsync(b.BatteryId, "Check meter")).Id;
            var other = (await AddTankAsync(b.Battery2Id, "Tank A")).Id;

            await GaugeOnAsync(missed1, Day(2), 60);
            await GaugeOnAsync(missed2, Day(5), 60);
            // Gauged again today is no excuse for yesterday.
            await GaugeOnAsync(missed2, Day(0), 70);
            await GaugeOnAsync(gauged, Day(2), 60);
            await GaugeOnAsync(gauged, Day(1), 62);
            await GaugeOnAsync(newToday, Day(0), 10);
            await GaugeOnAsync(retired.Id, Day(3), 60);
            await Equipment.UpdateTankAsync(b.BatteryId, retired.Id, new SaveTankDto
            {
                Name = retired.Name, Product = retired.Product, BarrelsPerInch = 1.67m, NominalCapacity = 500, IsActive = false
            });
            await ReadOnAsync(meter, Day(3), 1000);
            await ReadOnAsync(readMeter, Day(2), 1000);
            await ReadOnAsync(readMeter, Day(1), 1100);
            await GaugeOnAsync(other, Day(4), 30);

            var card = await CardAsync("no-gauge");

            // A line for each battery, the one missing most first; tanks before meters.
            Lines(card).ShouldBe(new[] { "Arroyo Central · Tank 1, Tank 2, Sales meter | 2 tanks, 1 meter", "Bluff North · Tank A | 1 tank" });
            // Four things on two batteries, both shown: nothing more to say there is.
            (card.Count, card.More).ShouldBe((4, 0));
            (card.From, card.To).ShouldBe((Day(1), Day(1)));
            card.Lines.Select(x => x.BatteryId).ShouldBe(new Guid?[] { b.BatteryId, b.Battery2Id });

            // The number of lines the Missing gauges report has for yesterday alone.
            var report = await RunAsync("missing-gauges", x => (x.From, x.To) = (Day(1), Day(1)));
            report.Groups.Sum(x => x.Rows.Count).ShouldBe(card.Count);
        });
    }

    [Fact]
    public async Task Yesterday_is_the_tenants_own()
    {
        // Twenty-five hours apart on the clock, so never on the same day.
        var east = await NewTenantAsync("to-east");
        var west = await NewTenantAsync("to-west");
        await SetZoneAsync(east, "Pacific/Kiritimati");
        await SetZoneAsync(west, "Pacific/Pago_Pago");

        DateOnly eastToday = default, westToday = default;
        await InTenantAsync(east, async () =>
        {
            var today = await Service.GetAsync();
            eastToday = today.Date;
            var b = await SeedBasicsAsync();
            var tank = (await AddTankAsync(b.BatteryId, "Tank 1")).Id;
            await GaugeOnAsync(tank, eastToday.AddDays(-2), 60);
            var card = await CardAsync("no-gauge");
            (card.Count, card.To).ShouldBe((1, eastToday.AddDays(-1)));
        });
        await InTenantAsync(west, async () =>
        {
            westToday = (await Service.GetAsync()).Date;
            var b = await SeedBasicsAsync();
            var tank = (await AddTankAsync(b.BatteryId, "Tank 1")).Id;
            // The same calendar day the eastern tenant's tank was gauged: here it is yesterday, or still to come.
            await GaugeOnAsync(tank, eastToday.AddDays(-2), 60);
            var card = await CardAsync("no-gauge");
            (card.Count, card.To).ShouldBe((0, westToday.AddDays(-1)));
        });
        westToday.ShouldBeLessThan(eastToday);
    }

    [Fact]
    public async Task Well_tests_overdue_lists_producing_wells_not_tested_within_the_limit()
    {
        var tenant = await NewTenantAsync("to-tests");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var atLimit = await AddWellAsync(b, "1");
            var past = await AddWellAsync(b, "2");
            var never = await AddWellAsync(b, "3");
            var shutIn = await AddWellAsync(b, "4", b.ActiveValues with { StatusId = b.ShutIn });
            var long_ = await AddWellAsync(b, "5");
            var twoZones = await AddWellAsync(b, "6");
            var upper = await GetRequiredService<IWellsAppService>().AddCompletionAsync(twoZones.well.Id, twoZones.completion.WellboreId, new SaveCompletionDto
            {
                Name = "Upper", FirstAssignment = new SaveAssignmentDto { EffectiveDate = new DateOnly(2018, 1, 1), StatusId = b.Active }
            });
            var upperId = upper.Wellbores.SelectMany(x => x.Completions).Single(x => x.Id != twoZones.completion.Id).Id;

            await TestAsync(atLimit.completion, 90, 5m);
            await TestAsync(past.completion, 91, 5m);
            await TestAsync(past.completion, 200, 5m);
            await TestAsync(long_.completion, 400, 5m);
            // One zone tested long ago, the other last week: the well has been tested.
            await TestAsync(twoZones.completion, 300, 5m);
            await TestAsync((await StoredAsync<Completion>(x => x.Id == upperId)).Single(), 7, 3m);

            var card = await CardAsync("tests-overdue");

            // Never tested first, then the longest. Ninety days ago is not more than ninety.
            Lines(card).ShouldBe(new[] { "Arroyo State # 3 | never tested", "Arroyo State # 5 | 400 days", "Arroyo State # 2 | 91 days" });
            card.Count.ShouldBe(3);
            card.Lines[0].WellId.ShouldBe(never.well.Id);

            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 7, DaysBetweenTests = 89, PercentUnderTarget = 20 });
            (await CardAsync("tests-overdue")).Count.ShouldBe(4);
            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 7, DaysBetweenTests = 400, PercentUnderTarget = 20 });
            Lines(await CardAsync("tests-overdue")).ShouldBe(new[] { "Arroyo State # 3 | never tested" });
        });
    }
}
