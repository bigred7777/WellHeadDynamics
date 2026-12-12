using System;
using System.Linq;
using System.Text.Json;
using Shouldly;
using WellheadDynamics.WellStrap.DemoData;
using Xunit;

namespace WellheadDynamics.WellStrap.Domain.DemoData;

public class DemoDataPlanBuilderTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly DemoDataPlan Plan = DemoDataPlanBuilder.Build(Today);

    private static DemoWell Case(string number) =>
        Plan.Leases.Single(x => x.Name == "Mesa Verde Unit").Wells.Single(x => x.WellNumber == number);

    [Fact]
    public void Two_builds_are_identical()
    {
        JsonSerializer.Serialize(DemoDataPlanBuilder.Build(Today)).ShouldBe(JsonSerializer.Serialize(Plan));
    }

    [Fact]
    public void Three_completions_on_the_closed_battery_changed_interests_some_months_ago()
    {
        var changed = Plan.Leases.SelectMany(x => x.Wells).SelectMany(x => x.Wellbores).SelectMany(x => x.Completions)
            .Where(x => x.InterestChange != null).ToList();
        changed.Count.ShouldBe(3);
        foreach (var completion in changed)
        {
            var change = completion.InterestChange!;
            // The first of the month four months back: inside the days the closed battery is closed through.
            change.From.ShouldBe(new DateOnly(2026, 8, 1));
            completion.Assignments.Min(x => x.EffectiveDate).ShouldBeLessThan(change.From);
            completion.Assignments.OrderBy(x => x.EffectiveDate).Last().Battery.ShouldBe(DemoGaugingPlanBuilder.ClosedCase);
            // A smaller share than before, with net still 81.25% of working.
            change.WorkingInterest.ShouldBeLessThan(completion.WorkingInterest!.Value);
            change.NetOilInterest.ShouldBe(Math.Round(change.WorkingInterest * 0.8125m, 8));
            change.Comment.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public void Plan_has_40_leases_12_batteries_300_wells()
    {
        Plan.OperatorName.ShouldBe("Caprock Ridge Energy");
        Plan.Leases.Count.ShouldBe(40);
        Plan.Leases.Select(x => x.Name).Distinct().Count().ShouldBe(40);
        Plan.Batteries.Count.ShouldBe(12);
        Plan.Leases.Sum(x => x.Wells.Count).ShouldBe(300);
        Plan.Leases.All(x => x.Wells.Count > 0).ShouldBeTrue();
        Plan.Leases.SelectMany(x => x.Wells).Select(x => x.State).Distinct().OrderBy(x => x)
            .ShouldBe(new[] { "NM", "OK", "TX", "WY" });
        (Plan.Fields.Count, Plan.AreaOffices.Count, Plan.Superintendents.Count, Plan.Foremen.Count,
                Plan.Engineers.Count, Plan.Routes.Count, Plan.WellGroups.Count)
            .ShouldBe((8, 3, 3, 6, 4, 14, 5));
    }

    [Fact]
    public void Every_named_case_is_present()
    {
        Case("1").Wellbores.Single().Completions.Count.ShouldBe(2);

        var sidetracked = Case("2H");
        sidetracked.Wellbores.Count.ShouldBe(2);
        sidetracked.Wellbores[1].IsHorizontal.ShouldBeTrue();
        sidetracked.Wellbores.All(x => x.Completions.Count == 1).ShouldBeTrue();

        Case("3").Wellbores.Single().Completions.Single().Assignments.Count.ShouldBe(7);

        var converted = Case("4").Wellbores.Single().Completions.Single().Assignments;
        converted.First().ClassCode.ShouldBe("OIL");
        converted.Last().ClassCode.ShouldBe("WIW");

        var moved = Case("5").Wellbores.Single().Completions.Single().Assignments;
        moved.Select(x => x.Battery).Distinct().Count().ShouldBe(2);
        moved.All(x => Plan.Batteries.Contains(x.Battery!)).ShouldBeTrue();

        Case("6").Wellbores.Single().Completions.Single().Assignments.Last().StatusCode.ShouldBe("PA");
        Case("7").ApiNumber.ShouldBeNull();
        Case("8").Wellbores.Single().Latitude.ShouldBeNull();
        Case("1").Wellbores.Single().Latitude.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(2026, 12, 9)]
    [InlineData(2027, 1, 1)]
    [InlineData(2028, 3, 1)]
    public void The_cases_that_show_allocation_fall_in_the_weeks_before_the_load(int year, int month, int day)
    {
        var today = new DateOnly(year, month, day);
        var plan = DemoDataPlanBuilder.Build(today);
        DemoWell Well(string number) => plan.Leases.Single(x => x.Name == DemoDataPlanBuilder.CaseLease).Wells.Single(x => x.WellNumber == number);
        var home = Well("7").Wellbores.Single().Completions.Single().Assignments[0].Battery;

        // Moved to another battery for a while, and back: a month with two batteries in it.
        var moved = Well(DemoDataPlanBuilder.MovedCase).Wellbores.Single().Completions.Single().Assignments;
        moved.Select(x => (x.EffectiveDate, x.Battery)).TakeLast(2).ShouldBe(new[]
        {
            (today.AddDays(-DemoDataPlanBuilder.MovedAwayDaysAgo), "Cottonwood North"), (today.AddDays(-DemoDataPlanBuilder.MovedBackDaysAgo), home)
        });
        moved.ShouldAllBe(x => x.StatusCode == "A");

        // Shut in for a week.
        var shutIn = Well(DemoDataPlanBuilder.ShutInCase).Wellbores.Single().Completions.Single().Assignments;
        shutIn.Select(x => (x.EffectiveDate, x.StatusCode)).TakeLast(2).ShouldBe(new[]
        {
            (today.AddDays(-DemoDataPlanBuilder.ShutInDaysAgo), "SI"), (today.AddDays(-DemoDataPlanBuilder.ShutInDaysAgo + 7), "A")
        });

        // A zone opened uphole a few weeks ago, which waits for its first test.
        var upper = Well(DemoDataPlanBuilder.NewZoneCase).Wellbores.Single().Completions[1].Assignments.Single();
        (upper.EffectiveDate, upper.StatusCode, upper.ClassCode, upper.Battery).ShouldBe((today.AddDays(-DemoDataPlanBuilder.NewZoneDaysAgo), "A", "OIL", home));

        // Everything else about the plan is as it was: the same wells, and only these three histories differ.
        var before = DemoDataPlanBuilder.Build(today.AddDays(-400));
        plan.Leases.SelectMany(x => x.Wells).Select(x => (x.WellNumber, x.ApiNumber)).ShouldBe(before.Leases.SelectMany(x => x.Wells).Select(x => (x.WellNumber, x.ApiNumber)));
    }

    [Fact]
    public void Every_api_number_is_10_digits_unique_and_has_9_as_its_sixth_digit()
    {
        var numbers = Plan.Leases.SelectMany(x => x.Wells).Where(x => x.ApiNumber != null).Select(x => x.ApiNumber!).ToList();
        numbers.Count.ShouldBe(299);
        numbers.Distinct().Count().ShouldBe(299);
        numbers.All(x => x.Length == 10 && x.All(char.IsAsciiDigit) && x[5] == '9').ShouldBeTrue();
        Plan.Leases.SelectMany(x => x.Wells).Where(x => x.State == "NM" && x.ApiNumber != null)
            .All(x => x.ApiNumber!.StartsWith("30")).ShouldBeTrue();
    }

    [Fact]
    public void No_effective_date_is_after_today_and_none_repeats_within_a_completion()
    {
        foreach (var completion in Plan.Leases.SelectMany(x => x.Wells).SelectMany(x => x.Wellbores).SelectMany(x => x.Completions))
        {
            completion.Assignments.ShouldNotBeEmpty();
            completion.Assignments.All(x => x.EffectiveDate <= Today).ShouldBeTrue();
            completion.Assignments.Select(x => x.EffectiveDate).Distinct().Count().ShouldBe(completion.Assignments.Count);
        }
    }

    [Fact]
    public void Status_mix_is_within_3_points_of_the_targets()
    {
        var current = Plan.Leases.SelectMany(x => x.Wells)
            .Select(x => x.Wellbores.Last().Completions.First().Assignments.Last().StatusCode)
            .ToList();

        double Share(string code) => 100.0 * current.Count(x => x == code) / current.Count;

        Share("A").ShouldBeInRange(67, 73);
        Share("PA").ShouldBeInRange(9, 15);
        Share("SI").ShouldBeInRange(5, 11);
        Share("TA").ShouldBeInRange(3, 9);
        Share("SOLD").ShouldBeInRange(1, 7);
    }

    [Fact]
    public void Every_well_comment_starts_with_Demo_data()
    {
        Plan.Leases.SelectMany(x => x.Wells).All(x => x.Comments.StartsWith("Demo data.")).ShouldBeTrue();
    }

    [Fact]
    public void About_half_the_wells_have_coordinates_and_most_oil_wells_are_on_rod_pump()
    {
        var wells = Plan.Leases.SelectMany(x => x.Wells).ToList();
        var withCoordinates = wells.Count(x => x.Wellbores[0].Latitude != null);
        withCoordinates.ShouldBeInRange(120, 180);

        var oil = wells.Select(x => x.Wellbores[0].Completions[0].Assignments[0]).Where(x => x.ClassCode == "OIL").ToList();
        (100.0 * oil.Count(x => x.LiftCode == "ROD") / oil.Count).ShouldBeGreaterThan(70);
    }
}
