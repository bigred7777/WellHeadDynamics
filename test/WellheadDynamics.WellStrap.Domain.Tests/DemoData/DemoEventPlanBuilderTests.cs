using System;
using System.Linq;
using System.Text.Json;
using Shouldly;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.DemoData;

public class DemoEventPlanBuilderTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 15, 20, 0);
    private static readonly DemoDataPlan Wells = DemoDataPlanBuilder.Build(DateOnly.FromDateTime(Now));
    private static readonly DemoEventPlan Plan = DemoEventPlanBuilder.Build(Wells, Now);

    [Fact]
    public void The_plan_is_the_same_every_time()
    {
        JsonSerializer.Serialize(DemoEventPlanBuilder.Build(DemoDataPlanBuilder.Build(DateOnly.FromDateTime(Now)), Now)).ShouldBe(JsonSerializer.Serialize(Plan));
    }

    [Fact]
    public void There_are_a_few_hundred_events_over_two_years_and_every_one_keeps_the_rules()
    {
        Plan.Events.Count.ShouldBeInRange(150, 600);
        Plan.Events.Min(x => x.DownFrom ?? Now).ShouldBeGreaterThan(Now.AddDays(-740));
        var wells = Wells.Leases.SelectMany(l => l.Wells.Select(w => (l.Name, w.WellNumber))).ToHashSet();
        foreach (var e in Plan.Events)
        {
            wells.ShouldContain((e.LeaseName, e.WellNumber));
            e.Summary.ShouldNotBeNullOrWhiteSpace();
            e.Summary.Length.ShouldBeLessThanOrEqualTo(WellEventConsts.MaxSummaryLength);
            e.DownFrom.ShouldNotBeNull();
            e.DownFrom!.Value.ShouldBeLessThan(Now);
            if (e.BackOn != null)
            {
                e.BackOn.Value.ShouldBeGreaterThan(e.DownFrom.Value);
                e.BackOn.Value.ShouldBeLessThanOrEqualTo(Now);
            }

            if (e.Reason != null)
            {
                DefaultListsDataSeedContributor.DefaultEventReasons.ShouldContain(e.Reason);
            }

            if (e.Status != null)
            {
                DefaultListsDataSeedContributor.DefaultEventStatuses.ShouldContain(e.Status);
            }

            e.Days.Select(x => x.WorkDate).ShouldBeUnique();
            e.Days.ShouldAllBe(x => x.Hours > 0 && x.Hours <= 24);
            if (e.FailureDepth != null)
            {
                var deepest = Wells.Leases.Single(l => l.Name == e.LeaseName).Wells.Single(w => w.WellNumber == e.WellNumber).Wellbores.Max(b => b.TotalDepth);
                e.FailureDepth.Value.ShouldBeLessThanOrEqualTo(deepest!.Value);
            }
        }

        // Some are real jobs, with a log and a failure record.
        Plan.Events.Count(x => x.Days.Count >= 2 && (x.WhatFailed ?? x.FailureCause) != null && x.Contractor != null).ShouldBeGreaterThan(15);
    }

    /// <summary>What failed and why are picked from the tenant's two lists, so the plan may only name starter entries.</summary>
    [Fact]
    public void Failures_name_only_starter_entries_and_give_the_two_failure_reports_something_to_show()
    {
        var failures = Plan.Events.Where(x => x.WhatFailed != null || x.FailureCause != null).ToList();
        foreach (var e in failures)
        {
            e.Category.ShouldNotBe(WellEventCategory.Drilling);
            if (e.WhatFailed != null)
            {
                DefaultListsDataSeedContributor.DefaultFailedItems.ShouldContain(e.WhatFailed);
            }

            if (e.FailureCause != null)
            {
                DefaultListsDataSeedContributor.DefaultFailureCauses.ShouldContain(e.FailureCause);
            }
        }

        // Several things fail, for more than one reason; some with only one side said.
        failures.Select(x => x.WhatFailed).Where(x => x != null).Distinct().Count().ShouldBeGreaterThanOrEqualTo(5);
        failures.Select(x => x.FailureCause).Where(x => x != null).Distinct().Count().ShouldBeGreaterThanOrEqualTo(3);
        failures.ShouldContain(x => x.WhatFailed == null);
        failures.ShouldContain(x => x.FailureCause == null);
        failures.GroupBy(x => x.WhatFailed).Count(x => x.Select(e => e.FailureCause).Distinct().Count() >= 2).ShouldBeGreaterThanOrEqualTo(1);

        // And some well fails again within ninety days of the time before.
        static DateOnly Filed(DemoEvent e) => DateOnly.FromDateTime(e.DownFrom ?? e.WorkStarted!.Value.ToDateTime(TimeOnly.MinValue));
        failures.GroupBy(x => (x.LeaseName, x.WellNumber))
            .Count(w => w.Select(Filed).OrderBy(d => d).ToList() is var days && days.Zip(days.Skip(1), (a, b) => b.DayNumber - a.DayNumber).Any(gap => gap < 90))
            .ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public void Six_wells_are_down_now_and_no_well_is_down_twice()
    {
        var open = Plan.Events.Where(x => x.BackOn == null).ToList();
        open.Count.ShouldBe(6);
        open.Select(x => (x.LeaseName, x.WellNumber)).ShouldBeUnique();
        // From a couple of hours to a few weeks.
        open.Min(x => (Now - x.DownFrom!.Value).TotalHours).ShouldBeLessThan(6);
        open.Max(x => (Now - x.DownFrom!.Value).TotalDays).ShouldBeGreaterThan(20);
    }

    [Fact]
    public void Some_wells_were_down_for_part_of_a_day_lately_so_allocation_shows_it()
    {
        var lately = Plan.Events.Where(x => x.BackOn != null && x.DownFrom > Now.AddDays(-30) && (x.BackOn.Value - x.DownFrom!.Value).TotalHours < 12).ToList();
        lately.Count.ShouldBeGreaterThanOrEqualTo(5);
        lately.ShouldAllBe(x => x.DownFrom!.Value.Date == x.BackOn!.Value.Date);
    }

    [Fact]
    public void The_case_lease_is_left_alone_while_its_allocation_cases_play_out_and_its_well_5_has_a_rod_job()
    {
        var onCaseLease = Plan.Events.Where(x => x.LeaseName == DemoDataPlanBuilder.CaseLease).ToList();
        onCaseLease.ShouldAllBe(x => x.BackOn != null && x.BackOn < Now.AddDays(-100));

        var job = onCaseLease.Single(x => x.WellNumber == "5" && x.Reason == "Rod part");
        job.Category.ShouldBe(WellEventCategory.Subsurface);
        job.Status.ShouldBe("Complete");
        job.Days.Count.ShouldBeGreaterThanOrEqualTo(2);
        job.WhatFailed.ShouldNotBeNull();
        job.FailureDepth.ShouldNotBeNull();
        job.WorkStarted.ShouldNotBeNull();
    }

    [Fact]
    public void Only_producing_wells_go_down()
    {
        var producers = Wells.Leases.SelectMany(l => l.Wells.Where(w =>
        {
            var last = w.Wellbores.SelectMany(b => b.Completions).First().Assignments.OrderBy(a => a.EffectiveDate).Last();
            return last.StatusCode == "A" && last.ClassCode is "OIL" or "GAS";
        }).Select(w => (l.Name, w.WellNumber))).ToHashSet();
        Plan.Events.Where(x => x.LeaseName != DemoDataPlanBuilder.CaseLease).Where(x => !producers.Contains((x.LeaseName, x.WellNumber))).ShouldBeEmpty();
    }
}
