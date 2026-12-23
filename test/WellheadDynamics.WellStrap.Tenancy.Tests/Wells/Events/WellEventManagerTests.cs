using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Wells.Events;

public class WellEventManagerTests : WellEventTestBase
{
    private static WellEventValues Job(string summary = "Pump change") => new(WellEventCategory.Subsurface, summary);

    private async Task RefusedAsync(string code, Func<Task> action) =>
        (await Should.ThrowAsync<BusinessException>(action)).Code.ShouldBe($"WellStrap:WellEvents:{code}");

    [Fact]
    public async Task A_quick_mark_is_an_event_named_for_its_reason_and_closed_by_marking_back_on()
    {
        var tenant = await NewTenantAsync("we-mark");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");

            var marked = await Events.MarkDownAsync(well, Ago(2, 14, 30), await ReasonAsync(), " Polished rod dropping free. ");
            marked.Summary.ShouldBe("Rod part");
            marked.Category.ShouldBe(WellEventCategory.Other);
            marked.Comments.ShouldBe("Polished rod dropping free.");
            marked.IsDown.ShouldBeTrue();
            marked.IsFieldOnly.ShouldBeTrue();
            marked.Date.ShouldBe(DateOnly.FromDateTime(Ago(2, 14, 30)));
            (await Events.OpenDowntimeAsync(well.Id))!.Id.ShouldBe(marked.Id);

            // Already down: a second mark is refused and says which event.
            var again = await Should.ThrowAsync<BusinessException>(() => Events.MarkDownAsync(well, Ago(1, 8), null, null));
            again.Code.ShouldBe("WellStrap:WellEvents:AlreadyDown");
            again.Data["Summary"].ShouldBe("Rod part");

            await Events.MarkBackOnAsync(marked, Ago(1, 9, 15), "Rods fished and re-run.");
            var stored = await StoredEventAsync(marked.Id);
            stored.IsDown.ShouldBeFalse();
            stored.BackOn.ShouldBe(Ago(1, 9, 15));
            stored.Comments.ShouldBe("Polished rod dropping free.\nRods fished and re-run.");
            (await Events.OpenDowntimeAsync(well.Id)).ShouldBeNull();
            await RefusedAsync("NotDown", () => Events.MarkBackOnAsync(stored, DateTime.Now.AddMinutes(-30), null));

            // With no reason the mark still has a name.
            (await Events.MarkDownAsync(well, DateTime.Now.AddMinutes(-20), null, null)).Summary.ShouldBe("Down");
        });
    }

    [Fact]
    public async Task The_times_of_an_event_must_make_sense()
    {
        var tenant = await NewTenantAsync("we-times");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");

            await RefusedAsync("BackOnNeedsDown", () => Events.CreateAsync(well, Job() with { BackOn = Ago(1, 8) }));
            await RefusedAsync("BackOnBeforeDown", () => Events.CreateAsync(well, Job() with { DownFrom = Ago(1, 8), BackOn = Ago(1, 8) }));
            await RefusedAsync("BackOnBeforeDown", () => Events.CreateAsync(well, Job() with { DownFrom = Ago(1, 8), BackOn = Ago(2, 8) }));
            await RefusedAsync("TimeInFuture", () => Events.CreateAsync(well, Job() with { DownFrom = DateTime.Now.AddHours(2) }));
            await RefusedAsync("TimeInFuture", () => Events.CreateAsync(well, Job() with { DownFrom = Ago(1, 8), BackOn = DateTime.Now.AddHours(2) }));
            await RefusedAsync("TimeInFuture", () => Events.MarkDownAsync(well, DateTime.Now.AddHours(2), null, null));
            await RefusedAsync("WorkEndBeforeStart", () => Events.CreateAsync(well, Job() with { WorkStarted = new DateOnly(2026, 6, 3), WorkEnded = new DateOnly(2026, 6, 2) }));
            await RefusedAsync("SummaryRequired", () => Events.CreateAsync(well, Job("  ")));

            // A closed event may overlap another; only one may be open.
            var first = await Events.CreateAsync(well, Job() with { DownFrom = Ago(5, 8), BackOn = Ago(3, 8) });
            await Events.CreateAsync(well, Job("Tubing leak") with { DownFrom = Ago(4, 8), BackOn = Ago(2, 8) });
            var open = await Events.CreateAsync(well, Job("Still down") with { DownFrom = Ago(1, 8) });
            await RefusedAsync("AlreadyDown", () => Events.CreateAsync(well, Job("Another") with { DownFrom = DateTime.Now.AddMinutes(-30) }));
            await RefusedAsync("AlreadyDown", () => Events.UpdateAsync(first, Job() with { DownFrom = Ago(5, 8) }));
            // The open one may itself be changed.
            await Events.UpdateAsync(open, Job("Still down") with { DownFrom = Ago(1, 6) });

            // An event's date: when it went down, else when work started, else when it was written.
            first.Date.ShouldBe(DateOnly.FromDateTime(Ago(5, 8)));
            (await Events.CreateAsync(well, Job() with { WorkStarted = new DateOnly(2026, 6, 2) })).Date.ShouldBe(new DateOnly(2026, 6, 2));
            (await Events.CreateAsync(well, Job())).Date.ShouldBe(DateOnly.FromDateTime(DateTime.Now));

            (await Events.IntervalsAsync(well.Id, DateOnly.FromDateTime(Ago(3, 0)), DateOnly.FromDateTime(Ago(3, 0)))).Count.ShouldBe(2);
            (await Events.IntervalsAsync(well.Id, DateOnly.FromDateTime(Ago(0, 0)), DateOnly.FromDateTime(Ago(0, 0)))).ShouldBe(new[] { new DownInterval(Ago(1, 6), null) });
            (await Events.IntervalsAsync(well.Id, DateOnly.FromDateTime(Ago(9, 0)), DateOnly.FromDateTime(Ago(8, 0)))).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task The_rest_of_an_event_is_kept_within_its_limits()
    {
        var tenant = await NewTenantAsync("we-fields");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, completion) = await AddWellAsync(b, "1");
            await SeedDownholeAsync(well, completion);
            var deepest = (await GetRequiredService<IRepository<Well, Guid>>().GetAsync(well.Id)).Wellbores.Max(x => x.TotalDepth);
            deepest.ShouldNotBeNull();

            await RefusedAsync("FailureDepthTooDeep", () => Events.CreateAsync(well, Job() with { FailureDepth = deepest + 1 }));
            await RefusedAsync("FailureDepthTooDeep", () => Events.CreateAsync(well, Job() with { FailureDepth = -1 }));

            var reason = await ReasonAsync("Pump change");
            var status = await ItemAsync(ListKind.EventStatus, "Complete");
            var e = await Events.CreateAsync(well, new WellEventValues(
                WellEventCategory.Subsurface, " Pump change ", reason, status, Ago(4, 16), Ago(1, 9, 15), new DateOnly(2026, 6, 2), new DateOnly(2026, 6, 3),
                " Llano Well Service, rig 7 ", await ItemAsync(ListKind.FailedItem, "Pump"), await ItemAsync(ListKind.FailureCause, "Wear"), deepest, " "));
            e.Summary.ShouldBe("Pump change");
            e.Contractor.ShouldBe("Llano Well Service, rig 7");
            e.Comments.ShouldBeNull();
            e.IsFieldOnly.ShouldBeFalse();

            // A reason from another list, and one made inactive, are refused; an inactive one already chosen may stay.
            await RefusedAsync("UnknownReference", () => Events.CreateAsync(well, Job() with { ReasonId = status }));
            await RefusedAsync("UnknownReference", () => Events.CreateAsync(well, Job() with { StatusId = Guid.NewGuid() }));
            var items = GetRequiredService<IRepository<ListItem, Guid>>();
            var item = await items.GetAsync(reason);
            item.IsActive = false;
            await items.UpdateAsync(item, autoSave: true);
            await RefusedAsync("InactiveReference", () => Events.CreateAsync(well, Job() with { ReasonId = reason }));
            await Events.UpdateAsync(e, Job() with { ReasonId = reason });

            // The daily log: one line per date, hours within a day.
            var day = await Events.SetDayAsync(e, null, new DateOnly(2026, 6, 2), 9.5m, " Rigged up. Pulled rods and pump. ");
            day.Narrative.ShouldBe("Rigged up. Pulled rods and pump.");
            await RefusedAsync("DayTaken", () => Events.SetDayAsync(e, null, new DateOnly(2026, 6, 2), 1, null));
            await RefusedAsync("HoursOutOfRange", () => Events.SetDayAsync(e, null, new DateOnly(2026, 6, 3), 24.5m, null));
            await RefusedAsync("HoursOutOfRange", () => Events.SetDayAsync(e, null, new DateOnly(2026, 6, 3), -1, null));
            var second = await Events.SetDayAsync(e, null, new DateOnly(2026, 6, 3), null, "Hung on.");
            await RefusedAsync("DayTaken", () => Events.SetDayAsync(e, second.Id, new DateOnly(2026, 6, 2), 3, null));
            await Events.SetDayAsync(e, second.Id, new DateOnly(2026, 6, 4), 3, "Hung on.");
            (await StoredEventAsync(e.Id)).Days.OrderBy(x => x.WorkDate).Select(x => (x.WorkDate, x.Hours)).ShouldBe(new[] { (new DateOnly(2026, 6, 2), (decimal?)9.5m), (new DateOnly(2026, 6, 4), 3m) });
            await Events.RemoveDayAsync(e, day.Id, mayRemoveCosts: false);
            (await StoredEventAsync(e.Id)).Days.Count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task What_field_entry_may_set_is_kept_apart_from_the_rest()
    {
        var tenant = await NewTenantAsync("we-field");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var pump = await ItemAsync(ListKind.FailedItem, "Pump");
            var e = await Events.CreateAsync(well, Job() with { WhatFailedId = pump, DownFrom = Ago(3, 8) });

            await Events.UpdateFieldAsync(e, new FieldEventValues(Ago(3, 6), Ago(2, 6), await ReasonAsync(), "Back pumping."));
            var stored = await StoredEventAsync(e.Id);
            (stored.DownFrom, stored.BackOn, stored.Comments).ShouldBe((Ago(3, 6), Ago(2, 6), "Back pumping."));
            // Nothing else moved.
            (stored.Summary, stored.Category, stored.WhatFailedId).ShouldBe(("Pump change", WellEventCategory.Subsurface, pump));
            stored.IsFieldOnly.ShouldBeFalse();
            await RefusedAsync("BackOnBeforeDown", () => Events.UpdateFieldAsync(stored, new FieldEventValues(Ago(3, 6), Ago(4, 6), null, null)));

            // A mark with a day of log is no longer a bare mark.
            var mark = await Events.MarkDownAsync(well, Ago(1, 8), null, null);
            mark.IsFieldOnly.ShouldBeTrue();
            await Events.SetDayAsync(mark, null, DateOnly.FromDateTime(Ago(1, 8)), 2, "Looked at it.");
            (await StoredEventAsync(mark.Id)).IsFieldOnly.ShouldBeFalse();
        });
    }

    [Fact]
    public async Task Events_go_when_they_are_deleted_and_when_their_well_is()
    {
        var tenant = await NewTenantAsync("we-delete");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (well, _) = await AddWellAsync(b, "1");
            var (other, _) = await AddWellAsync(b, "2");
            var e = await Events.CreateAsync(well, Job() with { DownFrom = Ago(3, 8) });
            await Events.SetDayAsync(e, null, new DateOnly(2026, 6, 2), 1, "x");
            var kept = await Events.CreateAsync(other, Job());
            var gone = await Events.CreateAsync(other, Job("Mistake"));

            await Events.DeleteAsync(gone, mayRemoveCosts: false);
            (await EventRepository.GetListAsync()).Select(x => x.Id).ShouldBe(new[] { e.Id, kept.Id }, ignoreOrder: true);

            await GetRequiredService<IWellsAppService>().DeleteAsync(well.Id);
            (await EventRepository.GetListAsync()).Select(x => x.Id).ShouldBe(new[] { kept.Id });
        });
    }
}
