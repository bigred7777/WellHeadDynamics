using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Shouldly;
using WellheadDynamics.WellStrap.DemoData;
using WellheadDynamics.WellStrap.Gauging;
using Xunit;

namespace WellheadDynamics.WellStrap.Domain.DemoData;

public class DemoGaugingPlanBuilderTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    /// <summary>The twelve demo batteries with a spread of well counts, including one with no wells.</summary>
    private static List<DemoBatteryInfo> Batteries() => DemoDataPlanBuilder.BatteryNames
        .Select((name, i) => new DemoBatteryInfo(name, i == 9 ? 0 : 6 + i * 3, i % 5 == 0 ? 2 : 0))
        .ToList();

    private static DemoGaugingPlan Plan(DateOnly? today = null) => DemoGaugingPlanBuilder.Build(Batteries(), today ?? Today);

    private static DemoBatteryGauging Battery(DemoGaugingPlan plan, string name) => plan.Batteries.Single(x => x.Name == name);

    private static DateOnly Day(int day, DateOnly? today = null) => (today ?? Today).AddDays(-DemoGaugingPlanBuilder.Days + day);

    public static TheoryData<DateOnly> Dates => new()
    {
        new DateOnly(2026, 12, 8), new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 1), new DateOnly(2028, 2, 29),
        new DateOnly(2027, 7, 15), new DateOnly(2027, 12, 31), new DateOnly(2030, 5, 31)
    };

    [Fact]
    public void Two_builds_are_identical()
    {
        JsonSerializer.Serialize(Plan()).ShouldBe(JsonSerializer.Serialize(Plan()));
    }

    [Fact]
    public void A_batterys_plan_does_not_depend_on_the_other_batteries()
    {
        var all = Plan();
        foreach (var info in Batteries())
        {
            var alone = DemoGaugingPlanBuilder.Build(new[] { info }, Today).Batteries.Single();
            JsonSerializer.Serialize(alone).ShouldBe(JsonSerializer.Serialize(Battery(all, info.Name)), info.Name);
        }
    }

    [Theory]
    [MemberData(nameof(Dates))]
    public void Every_gauge_is_a_valid_height_within_the_tanks_capacity_and_none_is_in_the_future(DateOnly today)
    {
        var plan = Plan(today);
        plan.Batteries.Count.ShouldBe(12);
        foreach (var battery in plan.Batteries)
        {
            foreach (var tank in battery.Tanks)
            {
                tank.BarrelsPerInch.ShouldBeGreaterThan(0);
                tank.Gauges.Select(x => x.Date).ShouldBeUnique();
                foreach (var gauge in tank.Gauges)
                {
                    TankTable.IsValidHeight(gauge.Height).ShouldBeTrue($"{battery.Name} {tank.Name} {gauge.Date}");
                    gauge.Height.ShouldBeLessThan(tank.HeightInches, $"{battery.Name} tank {tank.Name} ran over on {gauge.Date}");
                    gauge.Date.ShouldBeInRange(Day(0, today), today.AddDays(-1));
                    gauge.WaterInOil.ShouldBeLessThanOrEqualTo(gauge.Height * tank.BarrelsPerInch);
                }

                foreach (var ticket in tank.Tickets)
                {
                    ticket.Date.ShouldBeInRange(Day(0, today), today.AddDays(-1));
                    (ticket.Barrels != null).ShouldBe(ticket.OpeningHeight == null);
                    tank.Gauges.ShouldContain(x => x.Date == ticket.Date, "a haul is recorded on a day the tank was gauged");
                }

                tank.Tickets.Select(x => (x.Date, x.Number)).ShouldBeUnique();
            }

            // The last day of the period is entered, so today's sheet starts from yesterday. One battery's
            // pumper has not turned yesterday in yet: everything of its stops the day before, which gives
            // the Today page a gauge to chase.
            foreach (var dates in battery.Tanks.Select(x => x.Gauges.Select(g => g.Date))
                         .Concat(battery.Meters.Select(x => x.Readings.Select(r => r.Date)))
                         .Concat(battery.Directs.Count > 0 ? new[] { battery.Directs.Select(d => d.Date) } : Array.Empty<IEnumerable<DateOnly>>()))
            {
                dates.Max().ShouldBe(today.AddDays(battery.Name == DemoGaugingPlanBuilder.MissedDaysCase ? -2 : -1), battery.Name);
                dates.Min().ShouldBe(Day(0, today), battery.Name);
            }
        }
    }

    [Fact]
    public void A_tank_never_loses_oil_except_to_a_ticket_and_no_gauge_is_missed_just_before_a_haul()
    {
        foreach (var battery in Plan().Batteries)
        {
            foreach (var tank in battery.Tanks)
            {
                var hauled = tank.Tickets.Select(x => x.Date).ToHashSet();
                for (var i = 1; i < tank.Gauges.Count; i++)
                {
                    var (before, now) = (tank.Gauges[i - 1], tank.Gauges[i]);
                    if (hauled.Contains(now.Date))
                    {
                        now.Date.ShouldBe(before.Date.AddDays(1), $"{battery.Name} {tank.Name}: a missed day before the haul of {now.Date}");
                    }
                    else
                    {
                        now.Height.ShouldBeGreaterThanOrEqualTo(before.Height, $"{battery.Name} {tank.Name} {now.Date}");
                    }

                    now.WaterInOil.ShouldBeGreaterThanOrEqualTo(before.WaterInOil);
                }
            }
        }
    }

    [Fact]
    public void Meter_readings_never_decrease_except_at_the_replacement()
    {
        foreach (var battery in Plan().Batteries)
        {
            foreach (var meter in battery.Meters)
            {
                for (var i = 1; i < meter.Readings.Count; i++)
                {
                    var (before, now) = (meter.Readings[i - 1], meter.Readings[i]);
                    var replaced = battery.Name == DemoGaugingPlanBuilder.ReplacedMeterCase && meter.Name == "Gas sales"
                                                                                             && now.Date == Day(DemoGaugingPlanBuilder.ReplacementDay);
                    if (replaced)
                    {
                        now.Reading.ShouldBeLessThan(before.Reading);
                        now.Adjustment.ShouldBe(before.Reading);
                    }
                    else
                    {
                        now.Reading.ShouldBeGreaterThanOrEqualTo(before.Reading, $"{battery.Name} {meter.Name} {now.Date}");
                        now.Adjustment.ShouldBe(0);
                    }
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Dates))]
    public void Every_named_case_is_present(DateOnly today)
    {
        var plan = Plan(today);

        // A tank on a strap table that was strapped again part-way through, and a day with two tickets.
        var strapped = Battery(plan, DemoGaugingPlanBuilder.StrapTableCase);
        var tables = strapped.Tanks[0].StrapTables;
        tables.Count.ShouldBe(2);
        tables[0].EffectiveDate.ShouldBeLessThan(Day(0, today));
        tables[1].EffectiveDate.ShouldBe(Day(DemoGaugingPlanBuilder.RestrapDay, today));
        tables[1].Rows.Count.ShouldBeGreaterThan(5);
        tables[1].Rows.Zip(tables[0].Rows).ShouldAllBe(x => x.First.Barrels > x.Second.Barrels);
        strapped.Tanks.Skip(1).ShouldAllBe(x => x.StrapTables.Count == 0);
        var pair = strapped.Tanks.Where(x => x.Product == TankProduct.Oil)
            .SelectMany(x => x.Tickets.GroupBy(t => t.Date)).Single(x => x.Count() == 2).ToList();
        pair[0].Date.ShouldBeGreaterThanOrEqualTo(Day(DemoGaugingPlanBuilder.SplitLoadFromDay, today));
        pair[0].ClosingHeight.ShouldBe(pair[1].OpeningHeight);

        // Direct entry and nothing else.
        var direct = Battery(plan, DemoGaugingPlanBuilder.DirectEntryCase);
        direct.Tanks.ShouldBeEmpty();
        direct.Meters.ShouldBeEmpty();
        direct.Directs.Count.ShouldBe(DemoGaugingPlanBuilder.Days);
        direct.Directs.ShouldAllBe(x => x.Oil > 0 && x.Gas > 0);
        plan.Batteries.Where(x => x != direct).ShouldAllBe(x => x.Directs.Count == 0 && x.Tanks.Count > 0);

        // Two days in a row that nobody gauged, with a gauge on either side.
        var missed = Battery(plan, DemoGaugingPlanBuilder.MissedDaysCase);
        var gaugedDates = missed.Tanks[0].Gauges.Select(x => x.Date).ToHashSet();
        gaugedDates.ShouldNotContain(Day(30, today));
        gaugedDates.ShouldNotContain(Day(31, today));
        gaugedDates.ShouldContain(Day(29, today));
        gaugedDates.ShouldContain(Day(32, today));
        missed.Meters.SelectMany(x => x.Readings).ShouldNotContain(x => x.Date == Day(30, today) || x.Date == Day(31, today));
        missed.Tanks.SelectMany(x => x.Tickets).ShouldNotContain(x => x.Date == Day(32, today));

        // A meter replaced: the reading drops and the adjustment makes the day good.
        var replaced = Battery(plan, DemoGaugingPlanBuilder.ReplacedMeterCase).Meters.Single(x => x.Name == "Gas sales");
        var swap = replaced.Readings.Single(x => x.Adjustment != 0);
        swap.Date.ShouldBe(Day(DemoGaugingPlanBuilder.ReplacementDay, today));
        swap.Comments.ShouldNotBeNull();

        // Water in the oil on some days.
        var wet = Battery(plan, DemoGaugingPlanBuilder.WaterInOilCase);
        wet.Tanks.Where(x => x.Product == TankProduct.Oil).SelectMany(x => x.Gauges).Count(x => x.WaterInOil > 0).ShouldBeGreaterThan(10);
        plan.Batteries.Where(x => x != wet).SelectMany(x => x.Tanks).SelectMany(x => x.Gauges).ShouldAllBe(x => x.WaterInOil == 0);

        // Loads hauled every few days, some by gauges and some by barrels.
        var tickets = plan.Batteries.SelectMany(x => x.Tanks).SelectMany(x => x.Tickets).ToList();
        tickets.Count(x => x.OpeningHeight != null).ShouldBeGreaterThan(50);
        tickets.Count(x => x.Barrels != null).ShouldBeGreaterThan(20);
        tickets.ShouldAllBe(x => x.OpeningHeight == null || x.ClosingHeight < x.OpeningHeight);

        // One battery closed through the end of last month; the others open.
        var closed = Battery(plan, DemoGaugingPlanBuilder.ClosedCase);
        closed.ClosedThrough.ShouldBe(new DateOnly(today.Year, today.Month, 1).AddDays(-1));
        plan.Batteries.Where(x => x != closed).ShouldAllBe(x => x.ClosedThrough == null);

        // Meters: a gas sales meter on every tank battery, and some batteries meter their water instead of tanking it.
        plan.Batteries.Where(x => x != direct).ShouldAllBe(x => x.Meters.Any(m => m.Name == "Gas sales"));
        plan.Batteries.Count(x => x.Meters.Any(m => m.Product == MeterProduct.Water)).ShouldBe(3);
        plan.Batteries.Where(x => x.Meters.Any(m => m.Product == MeterProduct.Water)).ShouldAllBe(x => x.Tanks.All(t => t.Product == TankProduct.Oil));
    }

    [Fact]
    public void A_few_ordinary_days_are_missed_but_never_two_in_a_row_outside_the_named_case()
    {
        var plan = Plan();
        var all = Enumerable.Range(0, DemoGaugingPlanBuilder.Days).Select(x => Day(x)).ToList();
        var total = 0;
        foreach (var battery in plan.Batteries.Where(x => x.Tanks.Count > 0))
        {
            var gauged = battery.Tanks[0].Gauges.Select(x => x.Date).ToHashSet();
            battery.Tanks.ShouldAllBe(x => x.Gauges.Select(g => g.Date).ToHashSet().SetEquals(gauged));
            var missed = all.Where(x => !gauged.Contains(x)).ToList();
            total += missed.Count;
            if (battery.Name != DemoGaugingPlanBuilder.MissedDaysCase)
            {
                missed.ShouldAllBe(x => !missed.Contains(x.AddDays(1)), battery.Name);
            }
        }

        total.ShouldBeInRange(8, 60);
    }

    [Fact]
    public void A_battery_with_no_wells_is_gauged_and_makes_nothing()
    {
        var idle = Plan().Batteries[9];
        idle.Tanks.ShouldAllBe(x => x.Gauges.Select(g => g.Height).Distinct().Count() == 1 && x.Tickets.Count == 0);
        idle.Meters.ShouldAllBe(x => x.Readings.Select(r => r.Reading).Distinct().Count() == 1);
    }
}
