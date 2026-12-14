using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Uow;
using Volo.Abp.Users;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Wells;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Access;

/// <summary>Whether a user is limited, and to what.</summary>
public record AccessSelection(bool IsLimited, IReadOnlyDictionary<AccessKind, IReadOnlyCollection<Guid>> Assigned)
{
    public static AccessSelection Unlimited { get; } = new(false, new Dictionary<AccessKind, IReadOnlyCollection<Guid>>());

    public IReadOnlyCollection<Guid> Of(AccessKind kind) => Assigned.TryGetValue(kind, out var ids) ? ids : Array.Empty<Guid>();

    public bool IsEmpty => Assigned.Values.All(x => x.Count == 0);
}

/// <summary>
/// What the current user can see. A user is not limited unless an administrator made them so; with no
/// current user (seeding, background work) nothing is limited. A limited user sees a well when its lease
/// or its lease's operator is assigned to them, when its well group or the well itself is, or when the
/// assignment in force today of any of its completions names an assigned route, battery, foreman,
/// superintendent, area office, engineer or status. They see a battery when it,
/// its route or its operator is assigned, or when a well they can see flows to it today.
/// Application services ask this before opening a well or a battery; outside the scope is "not found",
/// the same as an id that does not exist. Calculations in the domain do not ask.
/// </summary>
public class AccessScope : DomainService
{
    /// <summary>The time in the tenant's zone.</summary>
    private TenantClock TenantClock => LazyServiceProvider.LazyGetRequiredService<TenantClock>();

    private IUnitOfWorkManager UnitsOfWork => LazyServiceProvider.LazyGetRequiredService<IUnitOfWorkManager>();

    private readonly ICurrentUser _currentUser;
    private readonly IRepository<UserAccess, Guid> _users;
    private readonly IRepository<UserAccessAssignment, Guid> _assigned;
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<Lease, Guid> _leases;
    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<Completion, Guid> _completions;
    private readonly IRepository<CompletionAssignment, Guid> _history;

    public AccessScope(
        ICurrentUser currentUser,
        IRepository<UserAccess, Guid> users,
        IRepository<UserAccessAssignment, Guid> assigned,
        IRepository<Well, Guid> wells,
        IRepository<Lease, Guid> leases,
        IRepository<Battery, Guid> batteries,
        IRepository<Completion, Guid> completions,
        IRepository<CompletionAssignment, Guid> history)
    {
        _currentUser = currentUser;
        _users = users;
        _assigned = assigned;
        _wells = wells;
        _leases = leases;
        _batteries = batteries;
        _completions = completions;
        _history = history;
    }

    private DateOnly Today => TenantClock.Today;

    /// <summary>Where this request keeps the current user's scope; null with no user or no unit of work.</summary>
    private ScopeMemo.Entry? Kept() =>
        _currentUser.Id == null ? null : ScopeMemo.For(UnitsOfWork.Current, _currentUser.Id.Value, CurrentTenant.Id, Today);

    /// <summary>The current user's limit. Not limited when nobody is signed in.</summary>
    public async Task<AccessSelection> CurrentAsync()
    {
        if (_currentUser.Id == null)
        {
            return AccessSelection.Unlimited;
        }

        var kept = Kept();
        if (kept?.Selection != null)
        {
            return kept.Selection;
        }

        var selection = await OfUserAsync(_currentUser.Id.Value);
        selection = selection.IsLimited ? selection : AccessSelection.Unlimited;
        if (kept != null)
        {
            kept.Selection = selection;
        }

        return selection;
    }

    /// <summary>
    /// What the selection reaches. The current user's own is worked out once in a unit of work; a
    /// selection handed in (someone else's, being previewed) is worked out every time.
    /// The sets returned are the caller's to change.
    /// </summary>
    private async Task<(HashSet<Guid> Wells, HashSet<Guid> Batteries)> ReachOnceAsync(AccessSelection? selection)
    {
        if (selection != null)
        {
            return await ReachAsync(selection);
        }

        selection = await CurrentAsync();
        var kept = Kept();
        if (kept == null)
        {
            return await ReachAsync(selection);
        }

        kept.Reach ??= await ReachAsync(selection);
        return (new HashSet<Guid>(kept.Reach.Value.Wells), new HashSet<Guid>(kept.Reach.Value.Batteries));
    }

    /// <summary>A user's switch and assignments as stored, kept assignments included when the switch is off.</summary>
    public async Task<AccessSelection> OfUserAsync(Guid userId)
    {
        var access = await _users.FirstOrDefaultAsync(x => x.UserId == userId);
        var rows = await _assigned.GetListAsync(x => x.UserId == userId);
        return new AccessSelection(access?.IsLimited == true, Group(rows.Select(x => (x.Kind, x.TargetId))));
    }

    public static IReadOnlyDictionary<AccessKind, IReadOnlyCollection<Guid>> Group(IEnumerable<(AccessKind Kind, Guid Id)> assigned) =>
        assigned.GroupBy(x => x.Kind).ToDictionary(x => x.Key, x => (IReadOnlyCollection<Guid>)x.Select(a => a.Id).Distinct().ToList());

    /// <summary>The wells the selection reaches; null means every well. Without a selection, the current user's.</summary>
    public async Task<HashSet<Guid>?> VisibleWellIdsAsync(AccessSelection? selection = null)
    {
        var limited = (selection ?? await CurrentAsync()).IsLimited;
        return limited ? (await ReachOnceAsync(selection)).Wells : null;
    }

    /// <summary>The batteries the selection reaches; null means every battery. Without a selection, the current user's.</summary>
    public async Task<HashSet<Guid>?> VisibleBatteryIdsAsync(AccessSelection? selection = null)
    {
        var limited = (selection ?? await CurrentAsync()).IsLimited;
        return limited ? (await ReachOnceAsync(selection)).Batteries : null;
    }

    /// <summary>
    /// The leases the current user may pick from: those assigned, those of an assigned operator, and those
    /// of the wells they can see. Null means every lease.
    /// </summary>
    public async Task<HashSet<Guid>?> VisibleLeaseIdsAsync()
    {
        var selection = await CurrentAsync();
        if (!selection.IsLimited)
        {
            return null;
        }

        var leases = new HashSet<Guid>(selection.Of(AccessKind.Lease));
        var operators = selection.Of(AccessKind.Operator);
        if (operators.Count > 0)
        {
            leases.UnionWith((await _leases.GetListAsync(x => operators.Contains(x.OperatorId))).Select(x => x.Id));
        }

        var wells = (await ReachOnceAsync(null)).Wells;
        var query = (await _wells.GetQueryableAsync()).Where(x => wells.Contains(x.Id)).Select(x => x.LeaseId).Distinct();
        leases.UnionWith(await AsyncExecuter.ToListAsync(query));
        return leases;
    }

    public async Task<bool> CanSeeWellAsync(Guid id)
    {
        var visible = await VisibleWellIdsAsync();
        return visible == null || visible.Contains(id);
    }

    public async Task<bool> CanSeeBatteryAsync(Guid id)
    {
        var visible = await VisibleBatteryIdsAsync();
        return visible == null || visible.Contains(id);
    }

    /// <summary>The well, for someone who can see it. Otherwise it is not found, whether or not it exists.</summary>
    public async Task<Well> WellAsync(Guid id)
    {
        if (!await CanSeeWellAsync(id))
        {
            throw new EntityNotFoundException(typeof(Well), id);
        }

        return await _wells.GetAsync(id);
    }

    /// <summary>The battery, for someone who can see it. Otherwise it is not found, whether or not it exists.</summary>
    public async Task<Battery> BatteryAsync(Guid id)
    {
        if (!await CanSeeBatteryAsync(id))
        {
            throw new EntityNotFoundException(typeof(Battery), id);
        }

        return await _batteries.GetAsync(id);
    }

    /// <summary>
    /// Whether the current user would see the well as it stands in memory, with these completions: used
    /// before saving something new or changed, when the stored rows cannot answer yet.
    /// </summary>
    public async Task<bool> WouldSeeAsync(Well well, IEnumerable<Completion> completions)
    {
        var selection = await CurrentAsync();
        if (!selection.IsLimited)
        {
            return true;
        }

        if (selection.Of(AccessKind.Lease).Contains(well.LeaseId)
            || selection.Of(AccessKind.Well).Contains(well.Id)
            || (well.WellGroupId != null && selection.Of(AccessKind.WellGroup).Contains(well.WellGroupId.Value)))
        {
            return true;
        }

        var operators = selection.Of(AccessKind.Operator);
        if (operators.Count > 0 && await _leases.AnyAsync(x => x.Id == well.LeaseId && operators.Contains(x.OperatorId)))
        {
            return true;
        }

        var today = Today;
        return completions
            .Select(x => x.Assignments.Where(a => a.EffectiveDate <= today).OrderByDescending(a => a.EffectiveDate).FirstOrDefault())
            .Any(x => x != null && (Names(selection, x.RouteId, x.BatteryId, x.ForemanId, x.SuperintendentId) || NamesMore(selection, x)));
    }

    private static bool Names(AccessSelection selection, Guid? routeId, Guid? batteryId, Guid? foremanId, Guid? superintendentId) =>
        (routeId != null && selection.Of(AccessKind.Route).Contains(routeId.Value))
        || (batteryId != null && selection.Of(AccessKind.Battery).Contains(batteryId.Value))
        || (foremanId != null && selection.Of(AccessKind.Foreman).Contains(foremanId.Value))
        || (superintendentId != null && selection.Of(AccessKind.Superintendent).Contains(superintendentId.Value));

    private static bool NamesMore(AccessSelection selection, CompletionAssignment row) =>
        (row.AreaOfficeId != null && selection.Of(AccessKind.AreaOffice).Contains(row.AreaOfficeId.Value))
        || (row.EngineerId != null && selection.Of(AccessKind.Engineer).Contains(row.EngineerId.Value))
        || selection.Of(AccessKind.Status).Contains(row.StatusId);

    /// <summary>
    /// The history rows in force on the day: for each completion, its row dated that day or earlier with
    /// no later such row. The database picks them out, so only rows that count are read.
    /// </summary>
    private static IQueryable<CompletionAssignment> InForce(IQueryable<CompletionAssignment> history, DateOnly today) =>
        history.Where(h => h.EffectiveDate <= today
            && !history.Any(l => l.CompletionId == h.CompletionId && l.EffectiveDate <= today && l.EffectiveDate > h.EffectiveDate));

    /// <summary>
    /// What the selection reaches. Every question is put to the database with the selection in it, so
    /// what is read follows what the user is assigned and not the size of the tenant.
    /// </summary>
    private async Task<(HashSet<Guid> Wells, HashSet<Guid> Batteries)> ReachAsync(AccessSelection selection)
    {
        var wells = new HashSet<Guid>();
        var batteries = new HashSet<Guid>(selection.Of(AccessKind.Battery));
        if (selection.IsEmpty)
        {
            return (wells, batteries);
        }

        var operators = selection.Of(AccessKind.Operator);
        var routes = selection.Of(AccessKind.Route);
        var assignedBatteries = selection.Of(AccessKind.Battery);
        var foremen = selection.Of(AccessKind.Foreman);
        var superintendents = selection.Of(AccessKind.Superintendent);
        var offices = selection.Of(AccessKind.AreaOffice);
        var engineers = selection.Of(AccessKind.Engineer);
        var statuses = selection.Of(AccessKind.Status);
        var completions = await _completions.GetQueryableAsync();
        var inForce = InForce(await _history.GetQueryableAsync(), Today);

        // Through the lease: leases assigned, and every lease of an assigned operator.
        var leases = new HashSet<Guid>(selection.Of(AccessKind.Lease));
        if (operators.Count > 0)
        {
            leases.UnionWith((await _leases.GetListAsync(x => operators.Contains(x.OperatorId))).Select(x => x.Id));
        }

        // Through the well itself: its lease, its well group, or the well named outright. Each is asked for
        // by itself and the answers united, like the kinds below. A named id that is no well of this
        // tenant finds nothing.
        var groups = selection.Of(AccessKind.WellGroup).ToList();
        var named = selection.Of(AccessKind.Well).ToList();
        var allWells = await _wells.GetQueryableAsync();
        var byWell = new List<IQueryable<Guid>>();
        if (leases.Count > 0)
        {
            var leaseIds = leases.ToList();
            byWell.Add(allWells.Where(x => leaseIds.Contains(x.LeaseId)).Select(x => x.Id));
        }

        if (groups.Count > 0)
        {
            byWell.Add(allWells.Where(x => x.WellGroupId != null && groups.Contains(x.WellGroupId.Value)).Select(x => x.Id));
        }

        if (named.Count > 0)
        {
            byWell.Add(allWells.Where(x => named.Contains(x.Id)).Select(x => x.Id));
        }

        IQueryable<Guid>? throughWell = null;
        if (byWell.Count > 0)
        {
            throughWell = byWell.Aggregate((united, next) => united.Union(next));
            wells.UnionWith(await AsyncExecuter.ToListAsync(throughWell));
        }

        // Through where a completion stands today: its row in force names an assigned route, battery, foreman,
        // superintendent, area office, engineer or status. Each kind is asked for by itself, so that each can be answered from the index on its own
        // column, and the answers are united; a kind the user has nothing assigned for is not asked about.
        var byKind = new List<IQueryable<CompletionAssignment>>();
        if (routes.Count > 0)
        {
            byKind.Add(inForce.Where(h => h.RouteId != null && routes.Contains(h.RouteId.Value)));
        }

        if (assignedBatteries.Count > 0)
        {
            byKind.Add(inForce.Where(h => h.BatteryId != null && assignedBatteries.Contains(h.BatteryId.Value)));
        }

        if (foremen.Count > 0)
        {
            byKind.Add(inForce.Where(h => h.ForemanId != null && foremen.Contains(h.ForemanId.Value)));
        }

        if (superintendents.Count > 0)
        {
            byKind.Add(inForce.Where(h => h.SuperintendentId != null && superintendents.Contains(h.SuperintendentId.Value)));
        }

        if (offices.Count > 0)
        {
            byKind.Add(inForce.Where(h => h.AreaOfficeId != null && offices.Contains(h.AreaOfficeId.Value)));
        }

        if (engineers.Count > 0)
        {
            byKind.Add(inForce.Where(h => h.EngineerId != null && engineers.Contains(h.EngineerId.Value)));
        }

        if (statuses.Count > 0)
        {
            byKind.Add(inForce.Where(h => statuses.Contains(h.StatusId)));
        }

        IQueryable<Guid>? throughAssignment = null;
        if (byKind.Count > 0)
        {
            throughAssignment = byKind
                .Select(rows => rows.Join(completions, h => h.CompletionId, c => c.Id, (h, c) => c.WellId))
                .Aggregate((united, next) => united.Union(next));
            wells.UnionWith(await AsyncExecuter.ToListAsync(throughAssignment));
        }

        // Batteries: assigned, on an assigned route, of an assigned operator, or fed today by a well that is seen.
        if (routes.Count > 0 || operators.Count > 0)
        {
            var own = (await _batteries.GetQueryableAsync())
                .Where(x => (x.RouteId != null && routes.Contains(x.RouteId.Value)) || operators.Contains(x.OperatorId)).Select(x => x.Id);
            batteries.UnionWith(await AsyncExecuter.ToListAsync(own));
        }

        // Fed today: the battery of the row in force of any completion of a seen well, that well's other completions included.
        var flowing = inForce.Where(h => h.BatteryId != null)
            .Join(completions, h => h.CompletionId, c => c.Id, (h, c) => new { c.WellId, BatteryId = h.BatteryId!.Value });
        var fed = (throughWell, throughAssignment) switch
        {
            (not null, not null) => flowing.Where(x => throughWell.Contains(x.WellId) || throughAssignment.Contains(x.WellId)),
            (not null, null) => flowing.Where(x => throughWell.Contains(x.WellId)),
            (null, not null) => flowing.Where(x => throughAssignment.Contains(x.WellId)),
            _ => null
        };
        if (fed != null)
        {
            batteries.UnionWith(await AsyncExecuter.ToListAsync(fed.Select(x => x.BatteryId).Distinct()));
        }

        return (wells, batteries);
    }
}
