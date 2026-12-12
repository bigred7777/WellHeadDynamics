using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.DemoData;

/// <summary>Writes a demo data plan into the current tenant, through the same rules real entries go through.</summary>
public class DemoDataLoader : DomainService
{
    private readonly IRepository<Operator, Guid> _operators;
    private readonly IRepository<Lease, Guid> _leases;
    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IRepository<CompletionStatus, Guid> _statuses;
    private readonly IRepository<CompletionClass, Guid> _classes;
    private readonly IRepository<LiftType, Guid> _liftTypes;
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<Completion, Guid> _completions;
    private readonly WellManager _wellManager;
    private readonly CompletionManager _completionManager;
    private readonly Volo.Abp.Uow.IUnitOfWorkManager _unitOfWorkManager;
    private readonly ILoadSession _session;

    public DemoDataLoader(
        IRepository<Operator, Guid> operators,
        IRepository<Lease, Guid> leases,
        IRepository<Battery, Guid> batteries,
        IRepository<ListItem, Guid> items,
        IRepository<CompletionStatus, Guid> statuses,
        IRepository<CompletionClass, Guid> classes,
        IRepository<LiftType, Guid> liftTypes,
        IRepository<Well, Guid> wells,
        IRepository<Completion, Guid> completions,
        WellManager wellManager,
        CompletionManager completionManager,
        Volo.Abp.Uow.IUnitOfWorkManager unitOfWorkManager,
        ILoadSession session)
    {
        _session = session;
        _unitOfWorkManager = unitOfWorkManager;
        _operators = operators;
        _leases = leases;
        _batteries = batteries;
        _items = items;
        _statuses = statuses;
        _classes = classes;
        _liftTypes = liftTypes;
        _wells = wells;
        _completions = completions;
        _wellManager = wellManager;
        _completionManager = completionManager;
    }

    public async Task LoadAsync(DemoDataPlan plan)
    {
        var tenantId = CurrentTenant.Id;

        var foundOperator = await _operators.FirstOrDefaultAsync(x => x.Name == plan.OperatorName)
                            ?? await _operators.InsertAsync(new Operator(GuidGenerator.Create(), plan.OperatorName, tenantId), autoSave: true);
        var operatorId = foundOperator.Id;

        async Task<Dictionary<string, Guid>> ItemsAsync(ListKind kind, List<string> names)
        {
            var existing = await _items.GetListAsync(x => x.Kind == kind);
            var result = existing.ToDictionary(x => x.Name, x => x.Id, StringComparer.OrdinalIgnoreCase);
            var order = 0;
            foreach (var name in names)
            {
                order += 10;
                if (!result.ContainsKey(name))
                {
                    var item = new ListItem(GuidGenerator.Create(), kind, name, tenantId) { SortOrder = order };
                    await _items.InsertAsync(item);
                    result[name] = item.Id;
                }
            }

            return result;
        }

        var fields = await ItemsAsync(ListKind.Field, plan.Fields);
        var offices = await ItemsAsync(ListKind.AreaOffice, plan.AreaOffices);
        var superintendents = await ItemsAsync(ListKind.Superintendent, plan.Superintendents);
        var foremen = await ItemsAsync(ListKind.Foreman, plan.Foremen);
        var engineers = await ItemsAsync(ListKind.Engineer, plan.Engineers);
        var routes = await ItemsAsync(ListKind.Route, plan.Routes);
        var groups = await ItemsAsync(ListKind.WellGroup, plan.WellGroups);

        var batteries = (await _batteries.GetListAsync()).ToDictionary(x => x.Name, x => x.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var name in plan.Batteries.Where(x => !batteries.ContainsKey(x)))
        {
            var battery = new Battery(GuidGenerator.Create(), operatorId, name, tenantId);
            await _batteries.InsertAsync(battery);
            batteries[name] = battery.Id;
        }

        var statuses = (await _statuses.GetListAsync()).ToDictionary(x => x.Code, x => x.Id);
        var classes = (await _classes.GetListAsync()).ToDictionary(x => x.Code, x => x.Id);
        var lifts = (await _liftTypes.GetListAsync()).ToDictionary(x => x.Code, x => x.Id);
        await _unitOfWorkManager.Current!.SaveChangesAsync();

        static Guid? Find(Dictionary<string, Guid> source, string? key) =>
            key != null && source.TryGetValue(key, out var id) ? id : null;

        AssignmentValues Values(DemoAssignment a) => new(
            statuses[a.StatusCode],
            Find(classes, a.ClassCode),
            Find(lifts, a.LiftCode),
            Find(batteries, a.Battery),
            Find(offices, a.AreaOffice),
            Find(superintendents, a.Superintendent),
            Find(foremen, a.Foreman),
            Find(engineers, a.Engineer),
            Find(routes, a.Route),
            a.Comments);

        foreach (var planLease in plan.Leases)
        {
            // Only identifiers are carried from one lease to the next, so the lease before can be let go.
            await _session.SaveAndReleaseAsync();
            var lease = new Lease(GuidGenerator.Create(), operatorId, planLease.Name, tenantId);
            await _leases.InsertAsync(lease, autoSave: true);

            foreach (var planWell in planLease.Wells)
            {
                var well = await _wellManager.CreateAsync(lease.Id, planWell.WellNumber, planWell.ApiNumber);
                well.SetState(planWell.State);
                well.County = planWell.County;
                well.WellGroupId = Find(groups, planWell.WellGroup);
                well.Comments = planWell.Comments;

                var wellbores = new List<(Wellbore entity, DemoWellbore plan)>();
                for (var i = 0; i < planWell.Wellbores.Count; i++)
                {
                    var planBore = planWell.Wellbores[i];
                    var bore = i == 0 ? well.Wellbores.Single() : well.AddWellbore(GuidGenerator.Create());
                    bore.Name = planBore.Name;
                    bore.SetCoordinates(planBore.Latitude, planBore.Longitude);
                    bore.SetDepths(planBore.TotalDepth, planBore.PlugBackDepth);
                    bore.GroundElevation = planBore.GroundElevation;
                    bore.KellyBushingHeight = planBore.KellyBushingHeight;
                    bore.DepthReference = planBore.DepthReference;
                    bore.IsHorizontal = planBore.IsHorizontal;
                    bore.KickOffPoint = planBore.KickOffPoint;
                    wellbores.Add((bore, planBore));
                }

                foreach (var (bore, planBore) in wellbores.Where(x => x.plan.ParentNumber != null))
                {
                    well.SetWellboreParent(bore.Id, wellbores[planBore.ParentNumber!.Value - 1].entity.Id);
                }

                await _wells.InsertAsync(well, autoSave: true);

                foreach (var (bore, planBore) in wellbores)
                {
                    foreach (var planCompletion in planBore.Completions)
                    {
                        var history = planCompletion.Assignments.OrderBy(x => x.EffectiveDate).ToList();
                        var completion = await _completionManager.CreateAsync(
                            well, bore.Id, planCompletion.Name, history[0].EffectiveDate, Values(history[0]));
                        foreach (var later in history.Skip(1))
                        {
                            await _completionManager.RecordChangeAsync(completion, later.EffectiveDate, Values(later));
                        }

                        await _completionManager.SetFieldAsync(completion, Find(fields, planCompletion.Field));
                        if (planCompletion.WorkingInterest != null || planCompletion.NetOilInterest != null)
                        {
                            completion.RecordInterest(
                                GuidGenerator.Create(), history[0].EffectiveDate, new Interests(planCompletion.WorkingInterest, planCompletion.NetOilInterest, null),
                                null, _completionManager.Today);
                        }
                        if (planCompletion.InterestChange is { } change)
                        {
                            completion.RecordInterest(
                                GuidGenerator.Create(), change.From, new Interests(change.WorkingInterest, change.NetOilInterest, null), change.Comment,
                                _completionManager.Today);
                        }

                        await _completions.InsertAsync(completion, autoSave: true);
                    }
                }
            }
        }
    }
}
