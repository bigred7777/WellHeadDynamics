using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Reports;

public record WellInfo(Well Well, Lease Lease, string OperatorName)
{
    public Guid Id => Well.Id;

    /// <summary>The well as it is written everywhere: "Mesa Verde Unit # 5".</summary>
    public string Name => $"{Lease.Name} # {Well.WellNumber}";
}

public record CompletionInfo(Completion Completion, WellInfo Well, bool OnlyOne)
{
    public Guid Id => Completion.Id;

    /// <summary>The completion by itself: its name, or "Completion 2".</summary>
    public string Label => Completion.Name.IsNullOrWhiteSpace() ? $"Completion {Completion.Number}" : Completion.Name!;

    /// <summary>The well, with the completion added when the well has more than one.</summary>
    public string Name => OnlyOne ? Well.Name : $"{Well.Name} · {Label}";

    /// <summary>The assignment in force on a day; null before the first.</summary>
    public CompletionAssignment? On(DateOnly date) =>
        Completion.Assignments.Where(x => x.EffectiveDate <= date).OrderByDescending(x => x.EffectiveDate).ThenByDescending(x => x.CreationTime).FirstOrDefault();
}

/// <summary>
/// The wells a report run may speak of, and the names of things, read once per run. For a limited
/// user it holds only the wells and batteries they can see, so a report that reads through it cannot
/// reach further.
/// </summary>
public class ReportWorld : ITransientDependency
{
    private readonly IAbpLazyServiceProvider _services;
    private Dictionary<Guid, string> _names = new();

    // Made once per run: a report that goes well by well must not search every completion for each.
    private Dictionary<Guid, List<CompletionInfo>> _completionsOfWell = new();

    public ReportWorld(IAbpLazyServiceProvider services)
    {
        _services = services;
    }

    public IReadOnlyDictionary<Guid, WellInfo> Wells { get; private set; } = new Dictionary<Guid, WellInfo>();
    public IReadOnlyDictionary<Guid, CompletionInfo> Completions { get; private set; } = new Dictionary<Guid, CompletionInfo>();
    public IReadOnlyDictionary<Guid, Battery> Batteries { get; private set; } = new Dictionary<Guid, Battery>();
    public IReadOnlyDictionary<Guid, Lease> Leases { get; private set; } = new Dictionary<Guid, Lease>();
    public IReadOnlyDictionary<Guid, Operator> Operators { get; private set; } = new Dictionary<Guid, Operator>();
    public IReadOnlyDictionary<Guid, CompletionStatus> Statuses { get; private set; } = new Dictionary<Guid, CompletionStatus>();
    public IReadOnlyList<ListItem> ListItems { get; private set; } = Array.Empty<ListItem>();

    /// <summary>Rows of any stored thing. Reports narrow by the ids this world holds.</summary>
    // Everything a report reads is read through read-only repositories, which do not keep what they
    // read under watch for changes. A report changes nothing, and on a large tenant having every
    // record it read looked through for changes when the request ended cost more than the report.
    public Task<List<T>> ListAsync<T>(Expression<Func<T, bool>> where, bool includeDetails = false) where T : class, IEntity<Guid> =>
        _services.LazyGetRequiredService<IReadOnlyRepository<T, Guid>>().GetListAsync(where, includeDetails);

    public Task<List<T>> AllAsync<T>() where T : class, IEntity<Guid> => _services.LazyGetRequiredService<IReadOnlyRepository<T, Guid>>().GetListAsync();

    /// <summary>The name of a list item, status, class, lift type, battery, lease or operator; null for none or unknown.</summary>
    public string? Name(Guid? id) => id != null && _names.TryGetValue(id.Value, out var name) ? name : null;

    /// <summary>A well's completions in number order; none for a well that has none or is not held.</summary>
    public IEnumerable<CompletionInfo> CompletionsOf(Guid wellId) =>
        _completionsOfWell.TryGetValue(wellId, out var completions) ? completions : Array.Empty<CompletionInfo>();

    /// <summary>True when the user sees only some of the tenant's wells and batteries.</summary>
    public bool Limited { get; private set; }

    /// <summary>Reads the world. Null for either set means the user is not limited.</summary>
    public async Task LoadAsync(HashSet<Guid>? visibleWells, HashSet<Guid>? visibleBatteries)
    {
        Limited = visibleWells != null || visibleBatteries != null;
        Operators = (await AllAsync<Operator>()).ToDictionary(x => x.Id);
        Leases = (await AllAsync<Lease>()).ToDictionary(x => x.Id);
        Batteries = (await AllAsync<Battery>()).Where(x => visibleBatteries == null || visibleBatteries.Contains(x.Id)).ToDictionary(x => x.Id);
        Statuses = (await AllAsync<CompletionStatus>()).ToDictionary(x => x.Id);
        ListItems = await AllAsync<ListItem>();

        var readWhole = visibleWells == null || await IsLargeShareAsync(visibleWells.Count);

        // With their wellbores: depths and locations are on the wellbore.
        var wells = readWhole
            ? await _services.LazyGetRequiredService<IReadOnlyRepository<Well, Guid>>().GetListAsync(includeDetails: true)
            : await ListAsync<Well>(x => visibleWells!.Contains(x.Id), includeDetails: true);
        Wells = wells.Where(x => visibleWells == null || visibleWells.Contains(x.Id))
            .Where(x => Leases.ContainsKey(x.LeaseId))
            .Select(x => new WellInfo(x, Leases[x.LeaseId], Operators.GetValueOrDefault(Leases[x.LeaseId].OperatorId)?.Name ?? ""))
            .ToDictionary(x => x.Id);

        var completions = (readWhole
                ? await _services.LazyGetRequiredService<IReadOnlyRepository<Completion, Guid>>().GetListAsync(includeDetails: true)
                : await ListAsync<Completion>(x => visibleWells!.Contains(x.WellId), includeDetails: true))
            .Where(x => visibleWells == null || visibleWells.Contains(x.WellId))
            .ToList();
        var perWell = completions.GroupBy(x => x.WellId).ToDictionary(x => x.Key, x => x.Count());
        Completions = completions.Where(x => Wells.ContainsKey(x.WellId))
            .Select(x => new CompletionInfo(x, Wells[x.WellId], perWell[x.WellId] == 1))
            .ToDictionary(x => x.Id);
        _completionsOfWell = Completions.Values.GroupBy(x => x.Well.Id)
            .ToDictionary(x => x.Key, x => x.OrderBy(c => c.Completion.Number).ToList());

        // Names of everything a row may mention. All of a tenant's batteries are named, seen or not: a
        // well a user can see may once have flowed to one they cannot, and its history says so by name.
        _names = new Dictionary<Guid, string>();
        foreach (var x in await AllAsync<Battery>()) _names[x.Id] = x.Name;
        foreach (var x in Operators.Values) _names[x.Id] = x.Name;
        foreach (var x in Leases.Values) _names[x.Id] = x.Name;
        foreach (var x in Statuses.Values) _names[x.Id] = x.Name;
        foreach (var x in ListItems) _names[x.Id] = x.Name;
        foreach (var x in await AllAsync<CompletionClass>()) _names[x.Id] = x.Name;
        foreach (var x in await AllAsync<LiftType>()) _names[x.Id] = x.Name;
        foreach (var x in await AllAsync<StringType>()) _names[x.Id] = x.Name;
        foreach (var x in await AllAsync<ComponentType>()) _names[x.Id] = x.Name;
        foreach (var x in await AllAsync<PlugType>()) _names[x.Id] = x.Name;
        foreach (var x in await AllAsync<CementTopMethod>()) _names[x.Id] = x.Name;
    }

    /// <summary>
    /// True when a limited user's wells are many and a good share of the tenant's: then the tenant's
    /// wells are read once and theirs kept, which is quicker than asking by a long list of ids.
    /// </summary>
    private async Task<bool> IsLargeShareAsync(int visible)
    {
        var options = _services.LazyGetRequiredService<IOptions<ReportWorldOptions>>().Value;
        if (visible <= options.ManyWells)
        {
            return false;
        }

        var all = await _services.LazyGetRequiredService<IReadOnlyRepository<Well, Guid>>().GetCountAsync();
        return visible >= all * options.WholeFromShare;
    }
}
