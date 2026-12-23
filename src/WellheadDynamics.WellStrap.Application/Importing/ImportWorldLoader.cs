using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>Reads what the current tenant has that a file of wells is judged against. The whole of it: importing is for an account that sees everything.</summary>
public class ImportWorldLoader : ITransientDependency
{
    private readonly IRepository<Operator, Guid> _operators;
    private readonly IRepository<Lease, Guid> _leases;
    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<CompletionStatus, Guid> _statuses;
    private readonly IRepository<CompletionClass, Guid> _classes;
    private readonly IRepository<LiftType, Guid> _liftTypes;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IRepository<Well, Guid> _wells;

    public ImportWorldLoader(
        IRepository<Operator, Guid> operators, IRepository<Lease, Guid> leases, IRepository<Battery, Guid> batteries, IRepository<CompletionStatus, Guid> statuses,
        IRepository<CompletionClass, Guid> classes, IRepository<LiftType, Guid> liftTypes, IRepository<ListItem, Guid> items, IRepository<Well, Guid> wells)
    {
        _operators = operators;
        _leases = leases;
        _batteries = batteries;
        _statuses = statuses;
        _classes = classes;
        _liftTypes = liftTypes;
        _items = items;
        _wells = wells;
    }

    public virtual async Task<ImportWorld> LoadAsync()
    {
        var world = new ImportWorld();
        world.Operators.AddRange((await _operators.GetListAsync()).Select(x => new WorldName(x.Id, x.Name)));
        world.Leases.AddRange((await _leases.GetListAsync()).Select(x => new WorldLease(x.Id, x.OperatorId, x.Name)));
        world.Batteries.AddRange((await _batteries.GetListAsync()).Select(x => new WorldBattery(x.Id, x.OperatorId, x.Name, x.IsActive)));
        world.Statuses.AddRange((await _statuses.GetListAsync()).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new WorldName(x.Id, x.Name, x.IsActive)));
        world.Classes.AddRange((await _classes.GetListAsync()).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new WorldName(x.Id, x.Name, x.IsActive)));
        world.LiftTypes.AddRange((await _liftTypes.GetListAsync()).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new WorldName(x.Id, x.Name, x.IsActive)));
        var items = await _items.GetListAsync(x => x.Kind == ListKind.Field || x.Kind == ListKind.Route || x.Kind == ListKind.Foreman);
        world.Fields.AddRange(items.Where(x => x.Kind == ListKind.Field).Select(x => new WorldName(x.Id, x.Name, x.IsActive)));
        world.Routes.AddRange(items.Where(x => x.Kind == ListKind.Route).Select(x => new WorldName(x.Id, x.Name, x.IsActive)));
        world.Foremen.AddRange(items.Where(x => x.Kind == ListKind.Foreman).Select(x => new WorldName(x.Id, x.Name, x.IsActive)));
        var wells = await _wells.GetQueryableAsync();
        world.Wells.AddRange((await AsyncExecuter.ToListAsync(wells.Select(x => new { x.LeaseId, x.WellNumber, x.ApiWellPart }))).Select(x => new WorldWell(x.LeaseId, x.WellNumber, x.ApiWellPart)));
        return world;
    }

    public Volo.Abp.Linq.IAsyncQueryableExecuter AsyncExecuter { get; set; } = null!;
}
