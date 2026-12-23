using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.DemoData;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Tenancy.Production;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.DemoData;

[Collection(SharedDemoLoad.Collection)]
public class DemoEventsTests : ProductionTestBase
{
    private IDemoDataAppService Demo => GetRequiredService<IDemoDataAppService>();
    private IRepository<WellEvent, Guid> EventRepository => GetRequiredService<IRepository<WellEvent, Guid>>();

    [Fact]
    public async Task A_demo_load_has_events_and_its_allocations_already_take_the_downtime_into_account()
    {
        var tenant = await LoadedDemoTenantAsync();
        await InTenantAsync(tenant, async () =>
        {
            (await Demo.GetStatusAsync()).CanAddEvents.ShouldBeFalse();
            (await Should.ThrowAsync<BusinessException>(() => Demo.AddEventsAsync())).Code.ShouldBe("WellStrap:DemoData:EventsAlreadyLoaded");

            // A drilling job is not down time and has no reason; DemoDrillingTests checks those.
            var events = (await EventRepository.GetListAsync(includeDetails: true)).Where(x => x.Category != WellEventCategory.Drilling).ToList();
            events.Count.ShouldBeGreaterThan(150);
            events.Count(x => x.IsDown).ShouldBe(6);
            events.Count(x => x.Days.Count >= 2).ShouldBeGreaterThan(15);
            events.ShouldAllBe(x => x.ReasonId != null);

            var list = await GetRequiredService<IWellEventsAppService>().GetListAsync(new WellEventListInput());
            list.DownNowCount.ShouldBe(6);
            list.Items.Select(x => x.HoursDown).ShouldBe(list.Items.Select(x => x.HoursDown).OrderByDescending(x => x));

            // The failures pick from the starter lists, so the two failure reports have something to show.
            events.Count(x => x.WhatFailedId != null || x.FailureCauseId != null).ShouldBeGreaterThan(100);
            events.ShouldAllBe(x => x.WhatFailedText == null && x.FailureCauseText == null);
            var reports = GetRequiredService<WellheadDynamics.WellStrap.Reports.IReportsAppService>();
            var today = DateOnly.FromDateTime(DateTime.Today);
            var failures = await reports.RunAsync(new WellheadDynamics.WellStrap.Reports.RunReportDto { Key = "failures", From = today.AddDays(-365), To = today });
            failures.Groups.Count.ShouldBeGreaterThanOrEqualTo(5);
            failures.Groups.ShouldContain(x => x.Heading == "(not given)");
            failures.Groups.ShouldContain(x => x.Rows.Count >= 2);
            failures.Groups.SelectMany(x => x.Rows).ShouldContain(x => (string?)x.Cells[0] == "(not given)");
            var frequency = await reports.RunAsync(new WellheadDynamics.WellStrap.Reports.RunReportDto { Key = "failure-frequency", From = today.AddDays(-365), To = today });
            frequency.Groups.SelectMany(x => x.Rows).ShouldContain(x => x.Note == "Failed again within 90 days");

            // The Today page has something in every card.
            var page = await GetRequiredService<WellheadDynamics.WellStrap.Today.ITodayAppService>().GetAsync();
            var counts = string.Join(", ", page.Cards.Select(x => $"{x.Key} {x.Count}"));
            page.Cards.Count.ShouldBe(6, counts);
            page.Cards.ShouldAllBe(x => x.Count >= 1, counts);
            page.Cards.Single(x => x.Key == "down-now").Lines.ShouldContain(x => x.Marked, counts);

            // Wells that were down in the gauged days took less, and everything stored is what a rebuild gives.
            var days = await GetRequiredService<IRepository<WellDailyAllocation, Guid>>().GetListAsync(x => x.HoursDown > 0);
            days.Count.ShouldBeGreaterThan(10);
            days.Where(x => x.HoursDown == 24 && x.IsProducing).ShouldAllBe(x => x.Oil == null || x.Oil == 0);
            foreach (var battery in await GetRequiredService<IRepository<Battery, Guid>>().GetListAsync())
            {
                (await Allocations.MatchesRebuildAsync(battery.Id)).ShouldBeTrue(battery.Name);
            }
        });
    }

    [Fact]
    public async Task Add_events_completes_a_tenant_loaded_before_this_stage_once()
    {
        var tenant = await NewTenantAsync("demo-events-add");

        // Wells only, the way an earlier stage loaded them.
        await InTenantAsync(tenant, () => GetRequiredService<DemoDataLoader>().LoadAsync(DemoDataPlanBuilder.Build(Today)));
        await InTenantAsync(tenant, async () =>
        {
            (await EventRepository.GetCountAsync()).ShouldBe(0);
            (await Demo.GetStatusAsync()).CanAddEvents.ShouldBeTrue();
            await Demo.AddEventsAsync();
        });
        await InTenantAsync(tenant, async () =>
        {
            (await Demo.GetStatusAsync()).CanAddEvents.ShouldBeFalse();
            (await Should.ThrowAsync<BusinessException>(() => Demo.AddEventsAsync())).Code.ShouldBe("WellStrap:DemoData:EventsAlreadyLoaded");
            (await EventRepository.GetCountAsync()).ShouldBeGreaterThan(150);
            (await EventRepository.GetListAsync(x => x.DownFrom != null && x.BackOn == null)).Count.ShouldBe(6);
        });
    }

    [Fact]
    public async Task A_tenant_with_no_demo_wells_is_not_offered_events()
    {
        var tenant = await NewTenantAsync("demo-events-none");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            await AddWellAsync(b, "1");
            (await Demo.GetStatusAsync()).CanAddEvents.ShouldBeFalse();
            (await Should.ThrowAsync<BusinessException>(() => Demo.AddEventsAsync())).Code.ShouldBe("WellStrap:DemoData:NoDemoWells");
        });
    }
}
