using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Production;

/// <summary>
/// Reads completions' interests by date, for working out net figures. With <see cref="InterestRules"/>
/// it is the one way a screen or a report learns what a completion's interests were on a day.
/// </summary>
public class InterestReader : ITransientDependency
{
    private readonly IRepository<CompletionInterest, Guid> _entries;

    public InterestReader(IRepository<CompletionInterest, Guid> entries)
    {
        _entries = entries;
    }

    /// <summary>Each completion's entries, oldest first. A completion with none has an empty group.</summary>
    public async Task<ILookup<Guid, InterestEntry>> ForAsync(IReadOnlyCollection<Guid> completionIds)
    {
        var ids = completionIds.Distinct().ToList();
        var rows = ids.Count == 0 ? new List<CompletionInterest>() : await _entries.GetListAsync(x => ids.Contains(x.CompletionId));
        return rows.OrderBy(x => x.EffectiveDate).ToLookup(x => x.CompletionId, x => new InterestEntry(x.EffectiveDate, x.ToInterests()));
    }
}
