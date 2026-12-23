using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.DemoData;

/// <summary>
/// Writes the planned demo events onto the tenant's demo wells, through the same rules as an event
/// entered by hand, so each one that stops a well has the open days it covers allocated again.
/// </summary>
public class DemoEventLoader : DomainService
{
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<Lease, Guid> _leases;
    private readonly IRepository<WellEvent, Guid> _events;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly WellEventManager _manager;

    public DemoEventLoader(
        IRepository<Well, Guid> wells, IRepository<Lease, Guid> leases, IRepository<WellEvent, Guid> events, IRepository<ListItem, Guid> items,
        WellEventManager manager)
    {
        _wells = wells;
        _leases = leases;
        _events = events;
        _items = items;
        _manager = manager;
    }

    /// <summary>True when any of these wells already has an event.</summary>
    public Task<bool> AnyEventsAsync(List<Guid> wellIds) => _events.AnyAsync(x => wellIds.Contains(x.WellId));

    public async Task LoadAsync(DemoEventPlan plan, List<Guid> demoWellIds)
    {
        var leases = (await _leases.GetListAsync()).ToDictionary(x => x.Id, x => x.Name);
        var wells = (await _wells.GetListAsync(x => demoWellIds.Contains(x.Id), includeDetails: true))
            .ToLookup(x => (leases.GetValueOrDefault(x.LeaseId, ""), x.WellNumber));

        // A reason or status the tenant has renamed, removed or switched off is simply left empty.
        var kinds = new[] { ListKind.EventReason, ListKind.EventStatus, ListKind.FailedItem, ListKind.FailureCause };
        var items = (await _items.GetListAsync(x => kinds.Contains(x.Kind) && x.IsActive))
            .GroupBy(x => (x.Kind, x.Name.ToLowerInvariant())).ToDictionary(x => x.Key, x => (Guid?)x.First().Id);
        Guid? Item(ListKind kind, string? name) => name == null ? null : items.GetValueOrDefault((kind, name.ToLowerInvariant()));

        foreach (var planned in plan.Events.OrderBy(x => x.DownFrom))
        {
            // A well that was renamed or deleted since the demo was loaded simply gets no events.
            var well = wells[(planned.LeaseName, planned.WellNumber)].FirstOrDefault();
            if (well == null)
            {
                continue;
            }

            var deepest = well.Wellbores.Max(x => x.TotalDepth);
            var depth = planned.FailureDepth != null && deepest != null && planned.FailureDepth > deepest ? deepest : planned.FailureDepth;
            var e = await _manager.CreateAsync(well, new WellEventValues(
                planned.Category, planned.Summary, Item(ListKind.EventReason, planned.Reason), Item(ListKind.EventStatus, planned.Status), planned.DownFrom,
                planned.BackOn, planned.WorkStarted, planned.WorkEnded, planned.Contractor, Item(ListKind.FailedItem, planned.WhatFailed), Item(ListKind.FailureCause, planned.FailureCause), depth, planned.Comments));
            foreach (var day in planned.Days)
            {
                await _manager.SetDayAsync(e, null, day.WorkDate, day.Hours, day.Narrative);
            }
        }
    }
}
