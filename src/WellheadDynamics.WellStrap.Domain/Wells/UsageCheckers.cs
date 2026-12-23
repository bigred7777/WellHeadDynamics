using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;

namespace WellheadDynamics.WellStrap.Wells;

public class ListUsageChecker : IListUsageChecker, ITransientDependency
{
    private readonly IRepository<CompletionAssignment, Guid> _assignments;
    private readonly IRepository<Completion, Guid> _completions;
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<TubularString, Guid> _strings;
    private readonly IRepository<StringComponent, Guid> _components;
    private readonly IRepository<Plug, Guid> _plugs;
    private readonly IRepository<CementJob, Guid> _cementJobs;
    private readonly IRepository<FormationTop, Guid> _formationTops;
    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<Meter, Guid> _meters;
    private readonly IRepository<RunTicket, Guid> _tickets;
    private readonly IRepository<WellEvent, Guid> _events;

    public ListUsageChecker(
        IRepository<CompletionAssignment, Guid> assignments,
        IRepository<Completion, Guid> completions,
        IRepository<Well, Guid> wells,
        IRepository<TubularString, Guid> strings,
        IRepository<StringComponent, Guid> components,
        IRepository<Plug, Guid> plugs,
        IRepository<CementJob, Guid> cementJobs,
        IRepository<FormationTop, Guid> formationTops,
        IRepository<Battery, Guid> batteries,
        IRepository<Meter, Guid> meters,
        IRepository<RunTicket, Guid> tickets,
        IRepository<WellEvent, Guid> events)
    {
        _events = events;
        _tickets = tickets;
        _batteries = batteries;
        _meters = meters;
        _plugs = plugs;
        _cementJobs = cementJobs;
        _formationTops = formationTops;
        _strings = strings;
        _components = components;
        _assignments = assignments;
        _completions = completions;
        _wells = wells;
    }

    public async Task<bool> IsInUseAsync(ListKind kind, Guid id)
    {
        return await (kind switch
        {
            ListKind.Field => _completions.AnyAsync(x => x.FieldId == id),
            ListKind.WellGroup => _wells.AnyAsync(x => x.WellGroupId == id),
            ListKind.AreaOffice => _assignments.AnyAsync(x => x.AreaOfficeId == id),
            ListKind.Superintendent => _assignments.AnyAsync(x => x.SuperintendentId == id),
            ListKind.Foreman => _assignments.AnyAsync(x => x.ForemanId == id),
            ListKind.Engineer => _assignments.AnyAsync(x => x.EngineerId == id),
            ListKind.Route => RouteInUseAsync(id),
            ListKind.MeterType => _meters.AnyAsync(x => x.MeterTypeId == id),
            ListKind.RunTicketDisposition => _tickets.AnyAsync(x => x.DispositionId == id),
            ListKind.PurchaserTransporter => _tickets.AnyAsync(x => x.PurchaserTransporterId == id),
            ListKind.Formation => _formationTops.AnyAsync(x => x.FormationId == id),
            ListKind.EventReason => _events.AnyAsync(x => x.ReasonId == id),
            ListKind.EventStatus => _events.AnyAsync(x => x.StatusId == id),
            ListKind.FailedItem => _events.AnyAsync(x => x.WhatFailedId == id),
            ListKind.FailureCause => _events.AnyAsync(x => x.FailureCauseId == id),
            _ => Task.FromResult(false)
        });
    }

    private async Task<bool> RouteInUseAsync(Guid id) =>
        await _assignments.AnyAsync(x => x.RouteId == id) || await _batteries.AnyAsync(x => x.RouteId == id);

    public Task<bool> IsStatusInUseAsync(Guid id) => _assignments.AnyAsync(x => x.StatusId == id);

    public Task<bool> IsClassInUseAsync(Guid id) => _assignments.AnyAsync(x => x.ClassId == id);

    public Task<bool> IsLiftTypeInUseAsync(Guid id) => _assignments.AnyAsync(x => x.LiftTypeId == id);

    public virtual Task<bool> IsStringTypeInUseAsync(Guid id) => _strings.AnyAsync(x => x.StringTypeId == id);

    public virtual Task<bool> IsComponentTypeInUseAsync(Guid id) => _components.AnyAsync(x => x.ComponentTypeId == id);

    public virtual Task<bool> IsPlugTypeInUseAsync(Guid id) => _plugs.AnyAsync(x => x.PlugTypeId == id);

    public virtual Task<bool> IsCementTopMethodInUseAsync(Guid id) => _cementJobs.AnyAsync(x => x.TopMethodId == id);
}

public class BatteryUsageChecker : IBatteryUsageChecker, ITransientDependency
{
    private readonly IRepository<CompletionAssignment, Guid> _assignments;
    private readonly IRepository<Tank, Guid> _tanks;
    private readonly IRepository<Meter, Guid> _meters;
    private readonly IRepository<DirectEntry, Guid> _directs;

    public BatteryUsageChecker(
        IRepository<CompletionAssignment, Guid> assignments,
        IRepository<Tank, Guid> tanks,
        IRepository<Meter, Guid> meters,
        IRepository<DirectEntry, Guid> directs)
    {
        _assignments = assignments;
        _tanks = tanks;
        _meters = meters;
        _directs = directs;
    }

    /// <summary>A battery is in use while a completion points at it, or it has a tank, a meter or a direct entry.</summary>
    public async Task<bool> IsInUseAsync(Guid batteryId) =>
        await _assignments.AnyAsync(x => x.BatteryId == batteryId)
        || await _tanks.AnyAsync(x => x.BatteryId == batteryId)
        || await _meters.AnyAsync(x => x.BatteryId == batteryId)
        || await _directs.AnyAsync(x => x.BatteryId == batteryId);
}
