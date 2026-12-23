using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using WellheadDynamics.WellStrap.DemoData;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Timing;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>
/// Adds the wells of a checked file, and what they name that is not here yet, through the same
/// services a person adding them one by one would go through. It checks nothing itself and changes
/// nothing that exists. That all of it is kept or none of it rests on the work it is called within.
/// </summary>
public class WellImportLoader : ITransientDependency
{
    private readonly IOperatorsAppService _operators;
    private readonly ILeasesAppService _leases;
    private readonly IBatteriesAppService _batteries;
    private readonly IListsAppService _lists;
    private readonly IWellsAppService _wells;
    private readonly IRepository<WellImport, Guid> _imports;
    private readonly TenantClock _clock;
    private readonly IGuidGenerator _guids;
    private readonly ICurrentTenant _tenant;
    private readonly ILoadSession _session;

    public WellImportLoader(
        IOperatorsAppService operators, ILeasesAppService leases, IBatteriesAppService batteries, IListsAppService lists, IWellsAppService wells,
        IRepository<WellImport, Guid> imports, TenantClock clock, IGuidGenerator guids, ICurrentTenant tenant, ILoadSession session)
    {
        _operators = operators;
        _leases = leases;
        _batteries = batteries;
        _lists = lists;
        _wells = wells;
        _imports = imports;
        _clock = clock;
        _guids = guids;
        _tenant = tenant;
        _session = session;
    }

    /// <summary>
    /// Each of those services is written for a request of its own, and leaves what it added to be
    /// saved when the request ends. Here many follow one another in one piece of work, and the next
    /// must find what the last one added, so it is saved (not committed) after each. It is also let
    /// go of: held on to, every record written makes each later save slower, and two thousand wells
    /// take many times as long as they should.
    /// </summary>
    private async Task<Guid> AddedAsync(Task<Guid> adding)
    {
        var id = await adding;
        await _session.SaveAndReleaseAsync();
        return id;
    }

    private static async Task<Guid> IdOf<T>(Task<T> adding, Func<T, Guid> id) => id(await adding);

    public virtual async Task<WellImport> LoadAsync(IReadOnlyList<ReadyWell> ready, string fileName, int alreadyHere)
    {
        // What has been added so far, by name: the check gave every row that names a new thing the same spelling of it.
        var operators = new Dictionary<string, Guid>();
        var leases = new Dictionary<(Guid, string), Guid>();
        var batteries = new Dictionary<string, Guid>();
        var fields = new Dictionary<string, Guid>();
        var routes = new Dictionary<string, Guid>();
        var foremen = new Dictionary<string, Guid>();

        async Task<Guid?> ItemAsync(Dictionary<string, Guid> added, ListKind kind, NameRef? name)
        {
            if (name == null)
            {
                return null;
            }

            if (name.Id is { } here)
            {
                return here;
            }

            if (!added.TryGetValue(name.Name, out var id))
            {
                added[name.Name] = id = await AddedAsync(IdOf(_lists.CreateItemAsync(new SaveListItemDto { Kind = kind, Name = name.Name, IsActive = true }), x => x.Id));
            }

            return id;
        }

        foreach (var well in ready)
        {
            var operatorId = well.Operator.Id ?? Guid.Empty;
            if (well.Operator.Id == null && !operators.TryGetValue(well.Operator.Name, out operatorId))
            {
                operators[well.Operator.Name] = operatorId = await AddedAsync(IdOf(_operators.CreateAsync(new SaveOperatorDto { Name = well.Operator.Name }), x => x.Id));
            }

            var leaseId = well.Lease.Id ?? Guid.Empty;
            if (well.Lease.Id == null && !leases.TryGetValue((operatorId, well.Lease.Name), out leaseId))
            {
                leases[(operatorId, well.Lease.Name)] = leaseId = await AddedAsync(IdOf(_leases.CreateAsync(new SaveLeaseDto { OperatorId = operatorId, Name = well.Lease.Name }), x => x.Id));
            }

            Guid? batteryId = well.Battery?.Id;
            if (well.Battery is { Id: null } battery)
            {
                // A new battery is the operator's whose row first names it.
                if (!batteries.TryGetValue(battery.Name, out var made))
                {
                    batteries[battery.Name] = made = await AddedAsync(IdOf(_batteries.CreateAsync(new SaveBatteryDto { OperatorId = operatorId, Name = battery.Name, IsActive = true }), x => x.Id));
                }

                batteryId = made;
            }

            var fieldId = await ItemAsync(fields, ListKind.Field, well.Field);
            var routeId = await ItemAsync(routes, ListKind.Route, well.Route);
            var foremanId = await ItemAsync(foremen, ListKind.Foreman, well.Foreman);
            await AddedAsync(IdOf(_wells.CreateAsync(new CreateWellDto
            {
                LeaseId = leaseId, WellNumber = well.WellNumber, ApiNumber = well.ApiNumber, Comments = well.Comments,
                Wellbore = new SaveWellboreDto { SpudDate = well.SpudDate, TotalDepth = well.TotalDepth, Latitude = well.Latitude, Longitude = well.Longitude },
                Completion = new CompletionFieldsDto
                {
                    FieldId = fieldId, RegulatoryId = well.RegulatoryId, RegulatoryLeaseName = well.RegulatoryLeaseName,
                    RegulatoryWellNumber = well.RegulatoryWellNumber, WorkingInterest = well.WorkingInterest, NetOilInterest = well.NetOilInterest, NetGasInterest = well.NetGasInterest
                },
                Assignment = new SaveAssignmentDto
                {
                    EffectiveDate = well.StatusSince, StatusId = well.StatusId, ClassId = well.ClassId, LiftTypeId = well.LiftTypeId, BatteryId = batteryId,
                    RouteId = routeId, ForemanId = foremanId
                }
            }), x => x.Id));
        }

        var counts = new ImportCounts(ready.Count, operators.Count, leases.Count, batteries.Count, fields.Count, routes.Count, foremen.Count);
        return await _imports.InsertAsync(new WellImport(_guids.Create(), fileName, (await _clock.NowAsync()).Utc, counts, alreadyHere, _tenant.Id), autoSave: true);
    }
}
