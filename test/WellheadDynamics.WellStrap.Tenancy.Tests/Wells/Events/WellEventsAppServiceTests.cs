using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Wells.Events;

public class WellEventsAppServiceTests : WellEventTestBase
{
    private IWellEventsAppService Service => GetRequiredService<IWellEventsAppService>();
    private IWellsAppService Wells => GetRequiredService<IWellsAppService>();

    private static SaveWellEventDto Job(string summary = "Pump change") => new() { Category = WellEventCategory.Subsurface, Summary = summary };

    private record Field(Basics B, Well One, Well Two, Well Far);

    /// <summary>Two wells on the first route and one on the second.</summary>
    private async Task<Field> SeedFieldAsync()
    {
        var b = await SeedBasicsAsync();
        var one = (await AddWellAsync(b, "1")).well;
        var two = (await AddWellAsync(b, "2")).well;
        var far = (await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id)).well;
        return new Field(b, one, two, far);
    }

    [Fact]
    public async Task A_pumper_marks_a_well_down_and_back_on_and_the_well_says_so()
    {
        var tenant = await NewTenantAsync("wes-mark");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            using (Permissions.Deny(WellStrapPermissions.Wells.Edit, WellStrapPermissions.Wells.Delete))
            {
                (await Wells.GetAsync(f.One.Id)).DownSince.ShouldBeNull();

                var marked = await Service.MarkDownAsync(f.One.Id, new MarkDownDto { DownFrom = Ago(2, 14, 30), ReasonId = await ReasonAsync(), Comments = "No fluid at the bleeder." });
                (marked.Summary, marked.ReasonName, marked.IsDown, marked.IsFieldOnly, marked.WellName).ShouldBe(("Rod part", "Rod part", true, true, "Arroyo State # 1"));
                marked.HoursDown!.Value.ShouldBeGreaterThan(33);

                var overview = await Wells.GetAsync(f.One.Id);
                (overview.DownSince, overview.DownEventId, overview.DownSummary).ShouldBe((Ago(2, 14, 30), marked.Id, "Rod part"));

                var back = await Service.MarkBackOnAsync(marked.Id, new MarkBackOnDto { BackOn = Ago(1, 9), Comments = "Rods re-run." });
                (back.IsDown, back.BackOn, back.HoursDown).ShouldBe((false, Ago(1, 9), 18.5m));
                back.Comments.ShouldBe("No fluid at the bleeder.\nRods re-run.");
                (await Wells.GetAsync(f.One.Id)).DownSince.ShouldBeNull();

                // They may correct the times, the reason and the comments, and nothing else.
                var corrected = await Service.UpdateFieldAsync(marked.Id, new SaveFieldEventDto { DownFrom = Ago(2, 15), BackOn = Ago(1, 9), ReasonId = null, Comments = "Rods re-run." });
                (corrected.DownFrom, corrected.ReasonName, corrected.Summary).ShouldBe((Ago(2, 15), null, "Rod part"));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.UpdateAsync(marked.Id, Job()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.CreateAsync(f.One.Id, Job()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.AddDayAsync(marked.Id, new SaveWellEventDayDto { WorkDate = Day(1) }));
                (await StoredEventAsync(marked.Id)).Summary.ShouldBe("Rod part");

                // A bare mark made on the wrong well can be taken away again by the person who made it.
                await Service.DeleteAsync(marked.Id);
                (await Service.GetForWellAsync(f.One.Id)).Items.ShouldBeEmpty();
            }
        });
    }

    private static DateOnly Day(int daysAgo) => DateOnly.FromDateTime(DateTime.Today.AddDays(-daysAgo));

    [Fact]
    public async Task Someone_who_may_edit_wells_keeps_the_whole_event_and_its_log()
    {
        var tenant = await NewTenantAsync("wes-job");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            var status = await ItemAsync(ListKind.EventStatus, "In progress");
            var created = await Service.CreateAsync(f.One.Id, new SaveWellEventDto
            {
                Category = WellEventCategory.Subsurface, Summary = "Pump change", ReasonId = await ReasonAsync("Pump change"), StatusId = status,
                DownFrom = Ago(4, 16), WorkStarted = Day(2), Contractor = "Llano Well Service, rig 7", WhatFailedId = await ItemAsync(ListKind.FailedItem, "Pump"), FailureCauseId = await ItemAsync(ListKind.FailureCause, "Wear")
            });
            (created.StatusName, created.IsOpen, created.IsFieldOnly, created.Date).ShouldBe(("In progress", true, false, Day(4)));

            var withDay = await Service.AddDayAsync(created.Id, new SaveWellEventDayDto { WorkDate = Day(2), Hours = 9.5m, Narrative = "Pulled rods and pump." });
            withDay = await Service.AddDayAsync(created.Id, new SaveWellEventDayDto { WorkDate = Day(3), Hours = 1, Narrative = "Rigged up." });
            withDay.Days.Select(x => x.WorkDate).ShouldBe(new[] { Day(3), Day(2) });
            var changed = await Service.UpdateDayAsync(created.Id, withDay.Days[0].Id, new SaveWellEventDayDto { WorkDate = Day(3), Hours = 2, Narrative = "Rigged up late." });
            changed.Days[0].Hours.ShouldBe(2);
            (await Service.DeleteDayAsync(created.Id, withDay.Days[0].Id)).Days.Count.ShouldBe(1);
            await Should.ThrowAsync<EntityNotFoundException>(() => Service.DeleteDayAsync(created.Id, Guid.NewGuid()));

            var done = await Service.UpdateAsync(created.Id, new SaveWellEventDto
            {
                Category = WellEventCategory.Subsurface, Summary = "Pump change", StatusId = status, DownFrom = Ago(4, 16), BackOn = Ago(1, 9, 15),
                WorkStarted = Day(2), WorkEnded = Day(1)
            });
            (done.IsOpen, done.IsDown, done.HoursDown, done.Contractor).ShouldBe((false, false, 65.25m, null));
            (await Service.GetAsync(created.Id)).Days.Count.ShouldBe(1);

            // An event with a log is not a bare mark: field entry cannot delete it, Delete wells can.
            using (Permissions.Deny(WellStrapPermissions.Wells.Delete))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.DeleteAsync(created.Id));
            }

            using (Permissions.Deny(WellStrapPermissions.Wells.FieldEntry))
            {
                // Edit wells alone is enough to mark down and back on.
                var mark = await Service.MarkDownAsync(f.Two.Id, new MarkDownDto { DownFrom = Ago(1, 8) });
                await Service.MarkBackOnAsync(mark.Id, new MarkBackOnDto { BackOn = Ago(1, 10) });
                await Service.DeleteAsync(created.Id);
            }

            using (Permissions.Deny(WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Wells.Edit, WellStrapPermissions.Wells.Delete))
            {
                // A viewer sees, and changes nothing.
                (await Service.GetForWellAsync(f.Two.Id)).Items.Count.ShouldBe(1);
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.MarkDownAsync(f.Two.Id, new MarkDownDto { DownFrom = Ago(1, 12) }));
                var id = (await Service.GetForWellAsync(f.Two.Id)).Items[0].Id;
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.UpdateFieldAsync(id, new SaveFieldEventDto()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.DeleteAsync(id));
            }

            using (Permissions.Deny(WellStrapPermissions.Wells.Default))
            {
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.GetListAsync(new WellEventListInput()));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Service.GetForWellAsync(f.Two.Id));
            }
        });
    }

    [Fact]
    public async Task The_events_page_opens_on_the_wells_that_are_down_longest_first()
    {
        var tenant = await NewTenantAsync("wes-list");
        Guid markedId = default, markedWellId = default;
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            await Service.MarkDownAsync(f.Two.Id, new MarkDownDto { DownFrom = Ago(1, 8), ReasonId = await ReasonAsync("Electrical") });
            await Service.MarkDownAsync(f.Far.Id, new MarkDownDto { DownFrom = Ago(6, 8), ReasonId = await ReasonAsync("Tubing leak") });
            await Service.CreateAsync(f.One.Id, new SaveWellEventDto { Category = WellEventCategory.Surface, Summary = "Painting the unit", WorkStarted = Day(3) });
            await Service.CreateAsync(f.One.Id, new SaveWellEventDto { Category = WellEventCategory.Subsurface, Summary = "Pump change", DownFrom = Ago(40, 8), BackOn = Ago(38, 8) });

            var down = await Service.GetListAsync(new WellEventListInput());
            down.Items.Select(x => x.WellName).ShouldBe(new[] { "Bluff Unit # 1", "Arroyo State # 2" });
            (down.TotalCount, down.DownNowCount, down.OpenCount).ShouldBe((2, 2, 3));
            down.Items[0].RouteName.ShouldBe("Route B");
            down.Items[0].HoursDown!.Value.ShouldBeGreaterThan(5 * 24);

            var open = await Service.GetListAsync(new WellEventListInput { View = WellEventView.Open });
            open.Items.Select(x => x.Summary).ShouldBe(new[] { "Electrical", "Painting the unit", "Tubing leak" });

            var all = await Service.GetListAsync(new WellEventListInput { View = WellEventView.All });
            all.Items.Select(x => x.Summary).ShouldBe(new[] { "Electrical", "Painting the unit", "Tubing leak", "Pump change" });
            (await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, From = Day(10), To = Day(2) })).Items.Select(x => x.Summary).ShouldBe(new[] { "Painting the unit", "Tubing leak" });
            (await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, Category = WellEventCategory.Surface })).Items.Single().Summary.ShouldBe("Painting the unit");
            (await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, ReasonId = await ReasonAsync("Tubing leak") })).Items.Single().WellName.ShouldBe("Bluff Unit # 1");
            (await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, LeaseId = f.B.LeaseId })).TotalCount.ShouldBe(3);
            (await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, RouteId = f.B.Route2Id })).Items.Single().Summary.ShouldBe("Tubing leak");

            var page = await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, MaxResultCount = 1, SkipCount = 1 });
            (page.TotalCount, page.Items.Single().Summary).ShouldBe((4, "Painting the unit"));
            (await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, MaxResultCount = 100000 })).Items.Count.ShouldBe(4);

            // A mark that gains a line of log is no longer only a mark.
            var marked = down.Items.Single(x => x.WellName == "Arroyo State # 2");
            marked.IsFieldOnly.ShouldBeTrue();
            await Service.AddDayAsync(marked.Id, new SaveWellEventDayDto { WorkDate = Day(1), Hours = 1, Narrative = "Reset the breaker." });
            (markedId, markedWellId) = (marked.Id, f.Two.Id);

            // The well's own tab: newest first.
            (await Service.GetForWellAsync(f.One.Id)).Items.Select(x => x.Summary).ShouldBe(new[] { "Painting the unit", "Pump change" });
        });

        // Read afresh, as a later request reads it: the list says so too, not only the event's own page.
        await InTenantAsync(tenant, async () =>
        {
            (await Service.GetListAsync(new WellEventListInput())).Items.Single(x => x.Id == markedId).IsFieldOnly.ShouldBeFalse();
            (await Service.GetForWellAsync(markedWellId)).Items.Single().IsFieldOnly.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task A_limited_user_sees_and_changes_events_only_on_their_wells()
    {
        var tenant = await NewTenantAsync("wes-limited");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            var mine = await Service.MarkDownAsync(f.One.Id, new MarkDownDto { DownFrom = Ago(1, 8) });
            var theirs = await Service.MarkDownAsync(f.Far.Id, new MarkDownDto { DownFrom = Ago(2, 8) });
            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, f.B.RouteId));

            await AsUserAsync(user, async () =>
            {
                var list = await Service.GetListAsync(new WellEventListInput());
                (list.TotalCount, list.DownNowCount, list.OpenCount, list.Items.Single().Id).ShouldBe((1, 1, 1, mine.Id));
                (await Service.GetListAsync(new WellEventListInput { View = WellEventView.All, LeaseId = f.B.Lease2Id })).TotalCount.ShouldBe(0);
                (await Service.GetAsync(mine.Id)).WellName.ShouldBe("Arroyo State # 1");

                async Task NotFoundAsync(Func<Task> call) => (await Should.ThrowAsync<EntityNotFoundException>(call)).Id.ShouldBe(theirs.Id);
                await NotFoundAsync(() => Service.GetAsync(theirs.Id));
                await NotFoundAsync(() => Service.MarkBackOnAsync(theirs.Id, new MarkBackOnDto { BackOn = Ago(1, 8) }));
                await NotFoundAsync(() => Service.UpdateFieldAsync(theirs.Id, new SaveFieldEventDto()));
                await NotFoundAsync(() => Service.UpdateAsync(theirs.Id, Job()));
                await NotFoundAsync(() => Service.DeleteAsync(theirs.Id));
                await NotFoundAsync(() => Service.AddDayAsync(theirs.Id, new SaveWellEventDayDto { WorkDate = Day(1) }));
                (await Should.ThrowAsync<EntityNotFoundException>(() => Service.MarkDownAsync(f.Far.Id, new MarkDownDto { DownFrom = Ago(1, 9) }))).Id.ShouldBe(f.Far.Id);
                (await Should.ThrowAsync<EntityNotFoundException>(() => Service.GetForWellAsync(f.Far.Id))).Id.ShouldBe(f.Far.Id);
                (await Should.ThrowAsync<EntityNotFoundException>(() => Service.CreateAsync(f.Far.Id, Job()))).Id.ShouldBe(f.Far.Id);
            });

            (await StoredEventAsync(theirs.Id)).IsDown.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task An_event_says_which_closed_days_its_downtime_did_not_reach()
    {
        var tenant = await NewTenantAsync("wes-closed");
        await InTenantAsync(tenant, async () =>
        {
            var f = await SeedFieldAsync();
            var completion = (await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Completion, Guid>>().GetListAsync(x => x.WellId == f.One.Id)).Single();
            await GetRequiredService<WellheadDynamics.WellStrap.Gauging.WellTestManager>().SetAsync(
                completion, Day(30), new WellheadDynamics.WellStrap.Gauging.WellTestValues(Oil: 5, UseForAllocation: true), true);
            foreach (var day in new[] { 5, 4, 3 })
            {
                await DirectOnAsync(f.B.BatteryId, Day(day), 20, 0, 0);
            }

            await GetRequiredService<WellheadDynamics.WellStrap.Production.AllocationCalculator>().RebuildAsync(f.B.BatteryId);
            var battery = await BatteryAsync(f.B.BatteryId);
            battery.ClosedThrough = Day(4);
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.Operators.Battery, Guid>>().UpdateAsync(battery, autoSave: true);

            var e = await Service.CreateAsync(f.One.Id, new SaveWellEventDto { Category = WellEventCategory.Subsurface, Summary = "Rod part", DownFrom = Ago(5, 12), BackOn = Ago(3, 12) });
            e.ClosedDaysLeft.ShouldBe(new[] { Day(5), Day(4) });

            await GetRequiredService<WellheadDynamics.WellStrap.Production.AllocationCalculator>().DaysChangedAsync(f.B.BatteryId, Day(5), Day(4), includeClosed: true);
            (await Service.GetAsync(e.Id)).ClosedDaysLeft.ShouldBeEmpty();
        });
    }
}
