using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;
using WellheadDynamics.WellStrap.Production;

namespace WellheadDynamics.WellStrap.Wells;

/// <summary>
/// A completion's share of what it makes, from an effective date onwards, until its next entry.
/// The three interests are fractions from 0 to 1 and any may be missing; an entry with none says
/// that from this day they are not known.
/// </summary>
public class CompletionInterest : AuditedEntity<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }

    public Guid CompletionId { get; private set; }

    public DateOnly EffectiveDate { get; private set; }

    public decimal? Working { get; private set; }

    public decimal? NetOil { get; private set; }

    public decimal? NetGas { get; private set; }

    public string? Comments { get; private set; }

    protected CompletionInterest()
    {
    }

    internal CompletionInterest(Guid id, Guid completionId, DateOnly effectiveDate, Interests values, string? comments, Guid? tenantId)
        : base(id)
    {
        TenantId = tenantId;
        CompletionId = completionId;
        Set(effectiveDate, values, comments);
    }

    internal void Set(DateOnly effectiveDate, Interests values, string? comments)
    {
        EffectiveDate = effectiveDate;
        Working = values.Working;
        NetOil = values.NetOil;
        NetGas = values.NetGas;
        Comments = string.IsNullOrWhiteSpace(comments) ? null : comments.Trim();
    }

    public Interests ToInterests() => new(Working, NetOil, NetGas);
}
