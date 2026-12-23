using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.JobCosts;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Wells;

/// <summary>
/// Well events. Everything here is inside the caller's access: an event on a well they cannot see is
/// "not found", and lists and counts hold only their wells.
/// </summary>
[Authorize(WellStrapPermissions.Wells.Default)]
public class WellEventsAppService : WellStrapAppService, IWellEventsAppService
{
    public const int MaxPage = 200;

    private readonly IRepository<WellEvent, Guid> _events;
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<Lease, Guid> _leases;
    private readonly IRepository<Completion, Guid> _completions;
    private readonly IRepository<CompletionAssignment, Guid> _assignments;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<WellDailyAllocation, Guid> _wellDays;
    private readonly WellEventManager _manager;
    private readonly DowntimeReader _downtime;
    private readonly JobCostManager _costs;

    public WellEventsAppService(
        IRepository<WellEvent, Guid> events, IRepository<Well, Guid> wells, IRepository<Lease, Guid> leases,
        IRepository<Completion, Guid> completions, IRepository<CompletionAssignment, Guid> assignments, IRepository<ListItem, Guid> items,
        IRepository<Battery, Guid> batteries, IRepository<WellDailyAllocation, Guid> wellDays, WellEventManager manager, DowntimeReader downtime, JobCostManager costs)
    {
        _costs = costs;
        _events = events;
        _wells = wells;
        _leases = leases;
        _completions = completions;
        _assignments = assignments;
        _items = items;
        _batteries = batteries;
        _wellDays = wellDays;
        _manager = manager;
        _downtime = downtime;
    }

    private DateOnly Today => TenantClock.Today;

    public async Task<WellEventListDto> GetListAsync(WellEventListInput input)
    {
        var visible = await Scope.VisibleWellIdsAsync();
        // With their log lines: whether an event is only a mark depends on its having none.
        var mine = (await _events.WithDetailsAsync()).Where(x => visible == null || visible.Contains(x.WellId));
        var downNow = mine.Where(x => x.DownFrom != null && x.BackOn == null);
        var open = mine.Where(x => (x.DownFrom != null && x.BackOn == null) || (x.WorkStarted != null && x.WorkEnded == null));

        var query = input.View switch
        {
            WellEventView.DownNow => downNow,
            WellEventView.Open => open,
            _ => mine.Where(x => (input.From == null || x.Date >= input.From) && (input.To == null || x.Date <= input.To))
        };
        if (input.Category != null)
        {
            query = query.Where(x => x.Category == input.Category);
        }

        if (input.ReasonId != null)
        {
            query = query.Where(x => x.ReasonId == input.ReasonId);
        }

        if (input.LeaseId != null)
        {
            var onLease = (await _wells.GetQueryableAsync()).Where(x => x.LeaseId == input.LeaseId).Select(x => x.Id);
            query = query.Where(x => onLease.Contains(x.WellId));
        }

        if (input.RouteId != null)
        {
            var onRoute = await WellsOnRouteAsync(input.RouteId.Value);
            query = query.Where(x => onRoute.Contains(x.WellId));
        }

        // Longest down first for the wells that are down; otherwise the newest event first.
        query = input.View == WellEventView.DownNow
            ? query.OrderBy(x => x.DownFrom).ThenBy(x => x.Id)
            : query.OrderByDescending(x => x.Date).ThenByDescending(x => x.DownFrom).ThenBy(x => x.Summary).ThenBy(x => x.Id);

        var page = await AsyncExecuter.ToListAsync(query.Skip(input.SkipCount).Take(Math.Min(input.MaxResultCount, MaxPage)));
        return new WellEventListDto
        {
            TotalCount = await AsyncExecuter.CountAsync(query),
            DownNowCount = await AsyncExecuter.CountAsync(downNow),
            OpenCount = await AsyncExecuter.CountAsync(open),
            Items = await MapAsync(page)
        };
    }

    public async Task<WellEventDetailDto> GetAsync(Guid id)
    {
        var (e, _) = await EventAsync(id);
        return await DetailAsync(e);
    }

    public async Task<ListResultDto<WellEventDto>> GetForWellAsync(Guid id)
    {
        var well = await Scope.WellAsync(id);
        var events = (await _events.GetListAsync(x => x.WellId == well.Id, includeDetails: true))
            .OrderByDescending(x => x.Date).ThenByDescending(x => x.DownFrom).ThenBy(x => x.Summary).ToList();
        return new ListResultDto<WellEventDto>(await MapAsync(events));
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellEventDetailDto> CreateAsync(Guid id, SaveWellEventDto input)
    {
        var well = await Scope.WellAsync(id);
        return await DetailAsync(await _manager.CreateAsync(well, ToValues(input)));
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellEventDetailDto> UpdateAsync(Guid id, SaveWellEventDto input)
    {
        var (e, _) = await EventAsync(id);
        await _manager.UpdateAsync(e, ToValues(input));
        return await DetailAsync(e);
    }

    // What is entered from the field. A pumper does these, so the narrower field entry permission is enough.

    public async Task<WellEventDetailDto> UpdateFieldAsync(Guid id, SaveFieldEventDto input)
    {
        await CheckAnyAsync(WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Wells.Edit);
        var (e, _) = await EventAsync(id);
        await _manager.UpdateFieldAsync(e, new FieldEventValues(input.DownFrom, input.BackOn, input.ReasonId, input.Comments));
        return await DetailAsync(e);
    }

    public async Task<WellEventDetailDto> MarkDownAsync(Guid id, MarkDownDto input)
    {
        await CheckAnyAsync(WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Wells.Edit);
        var well = await Scope.WellAsync(id);
        return await DetailAsync(await _manager.MarkDownAsync(well, input.DownFrom, input.ReasonId, input.Comments));
    }

    public async Task<WellEventDetailDto> MarkBackOnAsync(Guid id, MarkBackOnDto input)
    {
        await CheckAnyAsync(WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Wells.Edit);
        var (e, _) = await EventAsync(id);
        await _manager.MarkBackOnAsync(e, input.BackOn, input.Comments);
        return await DetailAsync(e);
    }

    public async Task DeleteAsync(Guid id)
    {
        var (e, _) = await EventAsync(id);

        // A bare mark may be taken away by whoever could have made it; anything more is a record of the well.
        var withCosts = await _costs.EventsWithCostsAsync(new[] { e.Id });
        if (e.IsFieldOnly && withCosts.Count == 0)
        {
            await CheckAnyAsync(WellStrapPermissions.Wells.FieldEntry, WellStrapPermissions.Wells.Delete);
        }
        else
        {
            await CheckAnyAsync(WellStrapPermissions.Wells.Delete);
        }

        await _manager.DeleteAsync(e, await MayRemoveCostsAsync());
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellEventDetailDto> AddDayAsync(Guid id, SaveWellEventDayDto input)
    {
        var (e, _) = await EventAsync(id);
        await _manager.SetDayAsync(e, null, input.WorkDate, input.Hours, input.Narrative);
        return await DetailAsync(e);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellEventDetailDto> UpdateDayAsync(Guid id, Guid dayId, SaveWellEventDayDto input)
    {
        var (e, _) = await EventAsync(id);
        await _manager.SetDayAsync(e, dayId, input.WorkDate, input.Hours, input.Narrative);
        return await DetailAsync(e);
    }

    [Authorize(WellStrapPermissions.Wells.Edit)]
    public async Task<WellEventDetailDto> DeleteDayAsync(Guid id, Guid dayId)
    {
        var (e, _) = await EventAsync(id);
        await _manager.RemoveDayAsync(e, dayId, await MayRemoveCostsAsync());
        return await DetailAsync(e);
    }

    /// <summary>Cost lines go with what they hang on only for someone who could have removed them one by one.</summary>
    private Task<bool> MayRemoveCostsAsync() =>
        LazyServiceProvider.LazyGetRequiredService<Volo.Abp.Authorization.Permissions.IPermissionChecker>().IsGrantedAsync(WellStrapPermissions.JobCosts.Edit);

    /// <summary>The event, if it is on a well the caller can see. Otherwise it is as if it were not there.</summary>
    private async Task<(WellEvent Event, Well Well)> EventAsync(Guid id)
    {
        var e = await _events.FindAsync(id);
        if (e == null || !await Scope.CanSeeWellAsync(e.WellId))
        {
            throw new EntityNotFoundException(typeof(WellEvent), id);
        }

        return (e, await Scope.WellAsync(e.WellId));
    }

    /// <summary>Wells with a completion whose assignment today is on the route.</summary>
    private async Task<List<Guid>> WellsOnRouteAsync(Guid routeId)
    {
        // Only completions that were ever on the route are read.
        var ever = (await _assignments.GetListAsync(x => x.RouteId == routeId)).Select(x => x.CompletionId).Distinct().ToList();
        var today = Today;
        return (await _completions.GetListAsync(x => ever.Contains(x.Id), includeDetails: true))
            .Where(x => Gauging.EntryDay.AssignmentOn(x, today)?.RouteId == routeId)
            .Select(x => x.WellId).Distinct().ToList();
    }

    private static WellEventValues ToValues(SaveWellEventDto x) => new(
        x.Category, x.Summary, x.ReasonId, x.StatusId, x.DownFrom, x.BackOn, x.WorkStarted, x.WorkEnded, x.Contractor, x.WhatFailedId, x.FailureCauseId,
        x.FailureDepth, x.Comments, x.ExpenseClass,
        x.Drilling == null ? null : new Drilling.DrillingJobValues(x.Drilling.WellboreId, x.Drilling.Rig, x.Drilling.Supervisor, x.Drilling.ProposedDepth));

    private async Task<List<WellEventDto>> MapAsync(IReadOnlyList<WellEvent> events)
    {
        var names = await NamesAsync(events);
        return events.Select(x => Fill(new WellEventDto(), x, names)).ToList();
    }

    private async Task<WellEventDetailDto> DetailAsync(WellEvent e)
    {
        var names = await NamesAsync(new[] { e });
        var dto = Fill(new WellEventDetailDto(), e, names);
        dto.WorkStarted = e.WorkStarted;
        dto.WorkEnded = e.WorkEnded;
        dto.Contractor = e.Contractor;
        dto.WhatFailedId = e.WhatFailedId;
        dto.WhatFailedName = e.WhatFailedId == null ? null : names.Items.GetValueOrDefault(e.WhatFailedId.Value);
        dto.WhatFailedActive = e.WhatFailedId != null && !names.Inactive.Contains(e.WhatFailedId.Value);
        dto.FailureCauseId = e.FailureCauseId;
        dto.FailureCauseName = e.FailureCauseId == null ? null : names.Items.GetValueOrDefault(e.FailureCauseId.Value);
        dto.FailureCauseActive = e.FailureCauseId != null && !names.Inactive.Contains(e.FailureCauseId.Value);
        dto.FailureDepth = e.FailureDepth;
        dto.Comments = e.Comments;
        dto.ExpenseClass = e.ExpenseClass;
        dto.AfeNumber = e.AfeNumber;
        dto.Days = e.Days.OrderBy(x => x.WorkDate)
            .Select(x => new WellEventDayDto { Id = x.Id, WorkDate = x.WorkDate, Hours = x.Hours, Narrative = x.Narrative }).ToList();
        dto.ClosedDaysLeft = await ClosedDaysLeftAsync(e);
        dto.Drilling = await DrillingAsync(e);
        return dto;
    }

    private async Task<Drilling.DrillingJobDto?> DrillingAsync(WellEvent e)
    {
        var job = e.Category != WellEventCategory.Drilling ? null
            : await LazyServiceProvider.LazyGetRequiredService<IRepository<Drilling.DrillingJob, Guid>>().FirstOrDefaultAsync(x => x.WellEventId == e.Id);
        if (job == null)
        {
            return null;
        }

        var bore = (await _wells.GetAsync(e.WellId)).GetWellbore(job.WellboreId);
        return new Drilling.DrillingJobDto
        {
            WellboreId = bore.Id, WellboreName = Reports.ReportText.Wellbore(bore), Rig = job.Rig, Supervisor = job.Supervisor,
            ProposedDepth = job.ProposedDepth, SpudDate = bore.SpudDate, TotalDepthDate = bore.TotalDepthDate
        };
    }

    private record Names(Dictionary<Guid, string> Wells, Dictionary<Guid, string?> Routes, Dictionary<Guid, string> Items, HashSet<Guid> WithCosts, HashSet<Guid> Inactive);

    /// <summary>The names a page of events needs: its wells, the route each is on today, its reasons and statuses.</summary>
    private async Task<Names> NamesAsync(IReadOnlyCollection<WellEvent> events)
    {
        var wellIds = events.Select(x => x.WellId).Distinct().ToList();
        var wells = await _wells.GetListAsync(x => wellIds.Contains(x.Id), includeDetails: false);
        var leaseIds = wells.Select(x => x.LeaseId).Distinct().ToList();
        var leases = (await _leases.GetListAsync(x => leaseIds.Contains(x.Id))).ToDictionary(x => x.Id, x => x.Name);
        var today = Today;
        var routeOfWell = (await _completions.GetListAsync(x => wellIds.Contains(x.WellId), includeDetails: true))
            .GroupBy(x => x.WellId)
            .ToDictionary(x => x.Key, x => x.OrderBy(c => c.Number).Select(c => Gauging.EntryDay.AssignmentOn(c, today)?.RouteId).FirstOrDefault(r => r != null));
        var itemIds = events.SelectMany(x => new[] { x.ReasonId, x.StatusId, x.WhatFailedId, x.FailureCauseId }).Concat(routeOfWell.Values).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var listed = await _items.GetListAsync(x => itemIds.Contains(x.Id));
        var items = listed.ToDictionary(x => x.Id, x => x.Name);
        return new Names(
            wells.ToDictionary(x => x.Id, x => $"{leases.GetValueOrDefault(x.LeaseId)} # {x.WellNumber}"),
            routeOfWell.ToDictionary(x => x.Key, x => x.Value == null ? null : items.GetValueOrDefault(x.Value.Value)),
            items,
            // Whether an event has costs is not money, and decides who may delete it.
            await _costs.EventsWithCostsAsync(events.Select(x => x.Id).ToList()),
            listed.Where(x => !x.IsActive).Select(x => x.Id).ToHashSet());
    }

    private T Fill<T>(T dto, WellEvent e, Names names) where T : WellEventDto
    {
        dto.Id = e.Id;
        dto.WellId = e.WellId;
        dto.WellName = names.Wells.GetValueOrDefault(e.WellId) ?? "";
        dto.Date = e.Date;
        dto.Summary = e.Summary;
        dto.Category = e.Category;
        dto.ReasonId = e.ReasonId;
        dto.ReasonName = e.ReasonId == null ? null : names.Items.GetValueOrDefault(e.ReasonId.Value);
        dto.StatusId = e.StatusId;
        dto.StatusName = e.StatusId == null ? null : names.Items.GetValueOrDefault(e.StatusId.Value);
        dto.DownFrom = e.DownFrom;
        dto.BackOn = e.BackOn;
        dto.IsDown = e.IsDown;
        dto.IsOpen = e.IsOpen;
        var now = TenantClock.Now;
        // A well still down is counted to the tenant's now, in real hours: a night the clocks change is an hour short or long.
        dto.HoursDown = e.DownFrom == null ? null : Math.Round(now.Hours(e.DownFrom.Value, e.BackOn ?? now.Now), 2);
        dto.RouteName = names.Routes.GetValueOrDefault(e.WellId);
        dto.IsFieldOnly = e.IsFieldOnly && !names.WithCosts.Contains(e.Id);
        return dto;
    }

    /// <summary>
    /// The closed days this event's downtime covers on which the stored hours down are not what the well's
    /// events now say. Closed days are never changed by an event, so these wait for a redo.
    /// </summary>
    private async Task<List<DateOnly>> ClosedDaysLeftAsync(WellEvent e)
    {
        if (e.DownFrom == null)
        {
            return new List<DateOnly>();
        }

        var touched = Downtime.DaysTouched(new[] { new DownInterval(e.DownFrom.Value, e.BackOn) }, Today)!.Value;
        var completionIds = (await _completions.GetListAsync(x => x.WellId == e.WellId, includeDetails: false)).Select(x => x.Id).ToList();
        var stored = await _wellDays.GetListAsync(x => completionIds.Contains(x.CompletionId) && x.Date >= touched.From && x.Date <= touched.To);
        if (stored.Count == 0)
        {
            return new List<DateOnly>();
        }

        var batteryIds = stored.Select(x => x.BatteryId).Distinct().ToList();
        var closedThrough = (await _batteries.GetListAsync(x => batteryIds.Contains(x.Id))).ToDictionary(x => x.Id, x => x.ClosedThrough);
        var intervals = (await _downtime.IntervalsAsync(new[] { e.WellId }, touched.From, touched.To)).GetValueOrDefault(e.WellId) ?? new List<DownInterval>();
        var zone = TenantClock.Now.Zone;
        return stored
            .Where(x => closedThrough.GetValueOrDefault(x.BatteryId) is { } closed && x.Date <= closed
                        && x.HoursDown != Math.Round(Downtime.HoursDown(intervals, x.Date, zone), 2))
            .Select(x => x.Date).Distinct().OrderBy(x => x).ToList();
    }
}
