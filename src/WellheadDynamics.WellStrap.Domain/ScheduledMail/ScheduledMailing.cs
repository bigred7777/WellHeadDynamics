using System;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.ScheduledMail;

/// <summary>The choices a report is run with, less its dates: a mailed report's dates follow from when it is sent.</summary>
public record ReportChoices(
    Guid? OperatorId, Guid? LeaseId, Guid? BatteryId, Guid? RouteId, Guid? ForemanId, Guid? SuperintendentId, Guid? WellId, Guid? RecordId, string? Option)
{
    public static ReportChoices None => new(null, null, null, null, null, null, null, null, null);
}

public record ScheduledMailValues(
    ScheduledMailKind Kind, string? ReportKey, ReportChoices Choices, MailFrequency Frequency, int Hour, MailDays Days, bool SkipEmpty);

/// <summary>
/// One thing one person has asked to be mailed, and when. It belongs to its owner: it is worked out
/// as that person each time, and goes to the address on their account.
/// </summary>
public class ScheduledMailing : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    public Guid? TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public ScheduledMailKind Kind { get; private set; }

    /// <summary>The report, by its key; null for Today.</summary>
    public string? ReportKey { get; private set; }

    public Guid? OperatorId { get; private set; }
    public Guid? LeaseId { get; private set; }
    public Guid? BatteryId { get; private set; }
    public Guid? RouteId { get; private set; }
    public Guid? ForemanId { get; private set; }
    public Guid? SuperintendentId { get; private set; }
    public Guid? WellId { get; private set; }
    public Guid? RecordId { get; private set; }
    public string? Option { get; private set; }

    public MailFrequency Frequency { get; private set; }
    public int Hour { get; private set; }
    public MailDays Days { get; private set; }

    /// <summary>A Today with nothing on it is not sent.</summary>
    public bool SkipEmpty { get; private set; }

    /// <summary>
    /// The latest slot that has been dealt with, on the tenant's wall clock: sent, tried, missed or
    /// skipped. A slot is marked here before anything is sent, so it is never sent twice.
    /// </summary>
    public DateTime? DealtWithThrough { get; private set; }

    /// <summary>The slot whose send failed and is owed one more try.</summary>
    public DateTime? RetryOf { get; private set; }

    /// <summary>The moment, in UTC, before which that try is not made.</summary>
    public DateTime? RetryNotBefore { get; private set; }

    protected ScheduledMailing()
    {
    }

    internal ScheduledMailing(Guid id, Guid userId, Guid? tenantId) : base(id)
    {
        UserId = userId;
        TenantId = tenantId;
    }

    public MailSchedule Schedule => new(Frequency, Hour, Days);

    public ReportChoices Choices => new(OperatorId, LeaseId, BatteryId, RouteId, ForemanId, SuperintendentId, WellId, RecordId, Option);

    internal void Set(ScheduledMailValues values, DateTime? dealtWithThrough)
    {
        Kind = values.Kind;
        ReportKey = values.ReportKey;
        (OperatorId, LeaseId, BatteryId, RouteId, ForemanId, SuperintendentId, WellId, RecordId, Option) = values.Choices;
        Frequency = values.Frequency;
        Hour = values.Hour;
        Days = values.Days;
        SkipEmpty = values.SkipEmpty;
        DealtWithThrough = dealtWithThrough;
        RetryOf = null;
        RetryNotBefore = null;
    }

    /// <summary>Marks a slot dealt with. An earlier one than is already marked changes nothing.</summary>
    public void DealWith(DateTime slot)
    {
        if (DealtWithThrough == null || slot > DealtWithThrough)
        {
            DealtWithThrough = slot;
        }
    }

    public void OweRetry(DateTime slot, DateTime notBeforeUtc)
    {
        RetryOf = slot;
        RetryNotBefore = notBeforeUtc;
    }

    public void RetryDone()
    {
        RetryOf = null;
        RetryNotBefore = null;
    }
}
