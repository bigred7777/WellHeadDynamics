using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Drilling;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Tenancy.Production;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Drilling;

public class DrillingJobTests : NetTestBase
{
    private IWellEventsAppService Events => GetRequiredService<IWellEventsAppService>();
    private IWellsAppService Wells => GetRequiredService<IWellsAppService>();

    private static SaveWellEventDto Job(Guid? wellboreId, Action<SaveWellEventDto>? change = null)
    {
        var dto = new SaveWellEventDto
        {
            Category = WellEventCategory.Drilling, Summary = "Drill new well", Contractor = "Llano Drilling",
            Drilling = wellboreId == null ? null : new SaveDrillingJobDto { WellboreId = wellboreId.Value, Rig = " Rig 14 ", Supervisor = "R. Castellanos", ProposedDepth = 8400 }
        };
        change?.Invoke(dto);
        return dto;
    }

    private static async Task RefusedAsync(string code, Func<Task> action) =>
        (await Should.ThrowAsync<BusinessException>(action)).Code.ShouldBe($"WellStrap:Drilling:{code}");

    [Fact]
    public async Task A_drilling_event_needs_a_wellbore_of_its_own_well()
    {
        var tenant = await NewTenantAsync("drl-job");
        Guid eventId = default;
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var bore = s.One.Wellbores.Single().Id;
            await RefusedAsync("WellboreRequired", () => Events.CreateAsync(s.One.Id, Job(null)));
            await RefusedAsync("UnknownWellbore", () => Events.CreateAsync(s.One.Id, Job(s.Two.Wellbores.Single().Id)));
            await RefusedAsync("OutOfRange", () => Events.CreateAsync(s.One.Id, Job(bore, x => x.Drilling!.ProposedDepth = 40000.5m)));
            await RefusedAsync("TooFine", () => Events.CreateAsync(s.One.Id, Job(bore, x => x.Drilling!.ProposedDepth = 8400.25m)));
            (await Events.GetForWellAsync(s.One.Id)).Items.ShouldBeEmpty();

            var made = await Events.CreateAsync(s.One.Id, Job(bore));
            eventId = made.Id;
            (made.Category, made.ExpenseClass, made.IsDown, made.IsFieldOnly).ShouldBe((WellEventCategory.Drilling, ExpenseClass.Capital, false, false));
            (made.Drilling!.WellboreId, made.Drilling.Rig, made.Drilling.Supervisor, made.Drilling.ProposedDepth).ShouldBe((bore, "Rig 14", "R. Castellanos", 8400m));
        });

        await InTenantAsync(tenant, async () =>
        {
            var read = await Events.GetAsync(eventId);
            (read.Drilling!.Rig, read.Contractor).ShouldBe(("Rig 14", "Llano Drilling"));

            var changed = await Events.UpdateAsync(eventId, Job(read.Drilling.WellboreId, x => { x.Drilling!.Rig = null; x.ExpenseClass = ExpenseClass.Workover; }));
            (changed.Drilling!.Rig, changed.ExpenseClass).ShouldBe((null, ExpenseClass.Workover));

            var listed = (await Events.GetForWellAsync(read.WellId)).Items.Single();
            (listed.Category, listed.DownFrom, listed.HoursDown).ShouldBe((WellEventCategory.Drilling, null, null));
        });
    }

    [Fact]
    public async Task A_drilling_event_refuses_a_down_time_a_reason_and_failure_fields()
    {
        var tenant = await NewTenantAsync("drl-job-down");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var bore = s.One.Wellbores.Single().Id;
            var reason = (await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.Lists.ListItem, Guid>>()
                .GetListAsync(x => x.Kind == WellheadDynamics.WellStrap.Lists.ListKind.EventReason)).First().Id;
            var failed = (await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.Lists.ListItem, Guid>>()
                .GetListAsync(x => x.Kind == WellheadDynamics.WellStrap.Lists.ListKind.FailedItem)).First().Id;
            var cause = (await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.Lists.ListItem, Guid>>()
                .GetListAsync(x => x.Kind == WellheadDynamics.WellStrap.Lists.ListKind.FailureCause)).First().Id;
            var yesterday = DateTime.Today.AddDays(-1);

            await RefusedAsync("DownTimeNotAllowed", () => Events.CreateAsync(s.One.Id, Job(bore, x => x.DownFrom = yesterday)));
            await RefusedAsync("DownTimeNotAllowed", () => Events.CreateAsync(s.One.Id, Job(bore, x => x.ReasonId = reason)));
            await RefusedAsync("DownTimeNotAllowed", () => Events.CreateAsync(s.One.Id, Job(bore, x => x.WhatFailedId = failed)));
            await RefusedAsync("DownTimeNotAllowed", () => Events.CreateAsync(s.One.Id, Job(bore, x => x.FailureCauseId = cause)));
            await RefusedAsync("DownTimeNotAllowed", () => Events.CreateAsync(s.One.Id, Job(bore, x => x.FailureDepth = 100)));

            // A workover that is down cannot be turned into a drilling job while it says so.
            var workover = await Events.CreateAsync(s.One.Id, new SaveWellEventDto { Category = WellEventCategory.Subsurface, Summary = "Pump change", DownFrom = yesterday });
            await RefusedAsync("DownTimeNotAllowed", () => Events.UpdateAsync(workover.Id, Job(bore, x => x.DownFrom = yesterday)));
            (await Events.GetAsync(workover.Id)).Category.ShouldBe(WellEventCategory.Subsurface);
        });
    }

    [Fact]
    public async Task A_workover_sent_drilling_values_ignores_them_and_a_job_turned_into_a_workover_loses_them()
    {
        var tenant = await NewTenantAsync("drl-job-workover");
        Guid jobId = default;
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var bore = s.One.Wellbores.Single().Id;
            var workover = await Events.CreateAsync(s.One.Id, Job(bore, x => x.Category = WellEventCategory.Surface));
            (workover.Drilling, workover.ExpenseClass).ShouldBe((null, null));

            jobId = (await Events.CreateAsync(s.Two.Id, Job(s.Two.Wellbores.Single().Id))).Id;
            (await Events.UpdateAsync(jobId, new SaveWellEventDto { Category = WellEventCategory.Other, Summary = "Not drilling after all" })).Drilling.ShouldBeNull();
        });

        await InTenantAsync(tenant, async () => (await StoredAsync<DrillingJob>(x => x.WellEventId == jobId)).ShouldBeEmpty());
    }

    [Fact]
    public async Task Field_entry_cannot_change_or_delete_a_drilling_event()
    {
        var tenant = await NewTenantAsync("drl-job-field");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var job = await Events.CreateAsync(s.One.Id, Job(s.One.Wellbores.Single().Id));
            using (Permissions.Deny(WellStrapPermissions.Wells.Edit, WellStrapPermissions.Wells.Delete))
            {
                await RefusedAsync("DownTimeNotAllowed", () => Events.UpdateFieldAsync(job.Id, new SaveFieldEventDto { Comments = "Mine now" }));
                (await Should.ThrowAsync<BusinessException>(() => Events.MarkBackOnAsync(job.Id, new MarkBackOnDto { BackOn = DateTime.Today.AddDays(-1) })))
                    .Code.ShouldBe("WellStrap:WellEvents:NotDown");
                await Should.ThrowAsync<AbpAuthorizationException>(() => Events.DeleteAsync(job.Id));
                await Should.ThrowAsync<AbpAuthorizationException>(() => Events.CreateAsync(s.One.Id, Job(s.One.Wellbores.Single().Id)));
            }
        });
    }

    [Fact]
    public async Task A_drilling_job_on_a_producing_well_leaves_its_allocation_alone()
    {
        var tenant = await NewTenantAsync("drl-job-alloc");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            async Task<string> AllocatedAsync() => string.Join(";", (await StoredAsync<WellDailyAllocation>(x => true))
                .OrderBy(x => x.Date).ThenBy(x => x.CompletionId).Select(x => $"{x.Date:MMdd} {x.CompletionId} {x.Oil} {x.Water} {x.Gas}"));
            var before = await AllocatedAsync();
            before.ShouldNotBeEmpty();

            var job = await Events.CreateAsync(s.One.Id, Job(s.One.Wellbores.Single().Id, x => { x.WorkStarted = LastMonth(1); x.WorkEnded = LastMonth(3); }));
            await Events.AddDayAsync(job.Id, new SaveWellEventDayDto { WorkDate = LastMonth(2), Hours = 24 });

            (await AllocatedAsync()).ShouldBe(before);
            (await Wells.GetAsync(s.One.Id)).DownSince.ShouldBeNull();
        });
    }

    [Fact]
    public async Task A_wellbore_keeps_its_spud_and_td_dates_and_the_job_shows_them()
    {
        var tenant = await NewTenantAsync("drl-job-bore");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var bore = s.One.Wellbores.Single().Id;
            var overview = await Wells.UpdateWellboreAsync(s.One.Id, bore, new SaveWellboreDto
            {
                SpudDate = new DateOnly(2026, 3, 2), TotalDepthDate = new DateOnly(2026, 3, 10), ProposedDepth = 8400
            });
            var saved = overview.Wellbores.Single();
            (saved.SpudDate, saved.TotalDepthDate, saved.ProposedDepth).ShouldBe((new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 10), 8400m));

            var job = await Events.CreateAsync(s.One.Id, Job(bore));
            (job.Drilling!.SpudDate, job.Drilling.TotalDepthDate, job.Drilling.WellboreName).ShouldBe((new DateOnly(2026, 3, 2), new DateOnly(2026, 3, 10), "Wellbore 1"));
        });
    }

    [Fact]
    public async Task Deleting_the_event_the_wellbore_or_the_well_removes_the_job()
    {
        var tenant = await NewTenantAsync("drl-job-del");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var first = await Events.CreateAsync(s.One.Id, Job(s.One.Wellbores.Single().Id));
            await Events.DeleteAsync(first.Id);
            (await StoredAsync<DrillingJob>(x => true)).ShouldBeEmpty();

            var sidetrack = (await Wells.AddWellboreAsync(s.One.Id, new SaveWellboreDto { Name = "ST1" })).Wellbores.Single(x => x.Number == 2).Id;
            var onSidetrack = await Events.CreateAsync(s.One.Id, Job(sidetrack));
            await Wells.DeleteWellboreAsync(s.One.Id, sidetrack);
            (await StoredAsync<DrillingJob>(x => true)).ShouldBeEmpty();
            // The job was the drilling of that wellbore, so its event goes with it.
            await Should.ThrowAsync<EntityNotFoundException>(() => Events.GetAsync(onSidetrack.Id));

            await Events.CreateAsync(s.Two.Id, Job(s.Two.Wellbores.Single().Id));
            await Wells.DeleteAsync(s.Two.Id);
            (await StoredAsync<DrillingJob>(x => true)).ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task A_limited_user_cannot_reach_a_job_outside_their_wells()
    {
        var tenant = await NewTenantAsync("drl-job-limit");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var near = (await AddWellAsync(b, "1")).well;
            var far = (await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id)).well;
            var theirs = await Events.CreateAsync(far.Id, Job(far.Wellbores.Single().Id));
            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, b.RouteId));

            await AsUserAsync(user, async () =>
            {
                await Should.ThrowAsync<EntityNotFoundException>(() => Events.GetAsync(theirs.Id));
                await Should.ThrowAsync<EntityNotFoundException>(() => Events.CreateAsync(far.Id, Job(far.Wellbores.Single().Id)));
                // A wellbore of a well they cannot see is no more usable through a well they can.
                await RefusedAsync("UnknownWellbore", () => Events.CreateAsync(near.Id, Job(far.Wellbores.Single().Id)));
            });
        });
    }
}
