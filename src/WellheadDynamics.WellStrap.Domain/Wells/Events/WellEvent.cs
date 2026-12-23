using System;
using Volo.Abp.Timing;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace WellheadDynamics.WellStrap.Wells;

/// <summary>Everything about an event that someone who may edit wells sets.</summary>
public record WellEventValues(
    WellEventCategory Category, string Summary, Guid? ReasonId = null, Guid? StatusId = null,
    DateTime? DownFrom = null, DateTime? BackOn = null, DateOnly? WorkStarted = null, DateOnly? WorkEnded = null,
    string? Contractor = null, Guid? WhatFailedId = null, Guid? FailureCauseId = null, decimal? FailureDepth = null, string? Comments = null,
    ExpenseClass? ExpenseClass = null, WellheadDynamics.WellStrap.Drilling.DrillingJobValues? Drilling = null);

/// <summary>The part of an event that is entered from the field: when the well went down and came back, and why.</summary>
public record FieldEventValues(DateTime? DownFrom, DateTime? BackOn, Guid? ReasonId, string? Comments);

/// <summary>
/// Something that happened to a well: it went down, it was worked on, something failed. The same record
/// is a pumper's quick mark that a well is down and an engineer's account of the job that fixed it.
/// It belongs to the well, and its downtime applies to every completion of the well.
/// Times are wall-clock times as typed, with no time zone.
/// </summary>
public class WellEvent : AuditedAggregateRoot<Guid>, IMultiTenant
{
    private readonly List<WellEventDay> _days = new();

    public Guid? TenantId { get; private set; }
    public Guid WellId { get; private set; }
    public WellEventCategory Category { get; private set; }
    public Guid? ReasonId { get; private set; }
    public Guid? StatusId { get; private set; }
    public string Summary { get; private set; } = null!;

    /// <summary>When production stopped. Not every event stops the well.</summary>
    [DisableDateTimeNormalization]
    public DateTime? DownFrom { get; private set; }

    /// <summary>When production was restored. Without it, a well that went down is still down.</summary>
    [DisableDateTimeNormalization]
    public DateTime? BackOn { get; private set; }

    public DateOnly? WorkStarted { get; private set; }
    public DateOnly? WorkEnded { get; private set; }
    public string? Contractor { get; private set; }
    /// <summary>The part or piece of equipment that failed: an entry of the tenant's "What failed" list.</summary>
    public Guid? WhatFailedId { get; private set; }

    /// <summary>Why it failed: an entry of the tenant's "Failure causes" list.</summary>
    public Guid? FailureCauseId { get; private set; }

    /// <summary>
    /// What was typed before the two were picked from lists. Nothing sets these any more; an upgrade
    /// turns each into a list entry and empties it (<see cref="MoveFailureTextTo"/>).
    /// </summary>
    public string? WhatFailedText { get; private set; }

    public string? FailureCauseText { get; private set; }

    /// <summary>Feet.</summary>
    public decimal? FailureDepth { get; private set; }

    public string? Comments { get; private set; }

    /// <summary>How the event's cost is budgeted, when that has been said.</summary>
    public ExpenseClass? ExpenseClass { get; private set; }

    /// <summary>The number of the approved budget for the job. Several events may carry the same one.</summary>
    public string? AfeNumber { get; private set; }

    /// <summary>The approved budget, in dollars and cents. Money: sent only to those who may see job costs.</summary>
    public decimal? AfeAmount { get; private set; }

    /// <summary>The day the event was written down; its date when it has no other.</summary>
    public DateOnly Recorded { get; private set; }

    /// <summary>The day the event is filed under: when the well went down, else when work started, else when it was recorded.</summary>
    public DateOnly Date { get; private set; }

    public IReadOnlyCollection<WellEventDay> Days => _days;

    public bool IsDown => DownFrom != null && BackOn == null;

    /// <summary>Under way: the well is down, or work has started and not ended.</summary>
    public bool IsOpen => IsDown || (WorkStarted != null && WorkEnded == null);

    /// <summary>
    /// A bare mark: nothing has been set beyond what is entered from the field. Only such an event may
    /// be deleted by someone who has field entry and no more.
    /// </summary>
    public bool IsFieldOnly =>
        StatusId == null && WorkStarted == null && WorkEnded == null && Contractor == null && WhatFailedId == null && FailureCauseId == null
        && WhatFailedText == null && FailureCauseText == null && FailureDepth == null && ExpenseClass == null && AfeNumber == null && _days.Count == 0 && Category != WellEventCategory.Drilling;

    protected WellEvent()
    {
    }

    internal WellEvent(Guid id, Guid wellId, WellEventValues values, DateOnly recorded, Guid? tenantId)
        : base(id)
    {
        TenantId = tenantId;
        WellId = wellId;
        Recorded = recorded;
        Set(values);
    }

    internal void Set(WellEventValues values)
    {
        if (!Enum.IsDefined(values.Category))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.UnknownReference).WithData("Field", "category");
        }

        var summary = Text(values.Summary, WellEventConsts.MaxSummaryLength);
        if (summary == null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.SummaryRequired);
        }

        if (values.ExpenseClass != null && !Enum.IsDefined(values.ExpenseClass.Value))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.UnknownReference).WithData("Field", "expense class");
        }

        if (values.WorkStarted != null && values.WorkEnded != null && values.WorkEnded < values.WorkStarted)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.WorkEndBeforeStart);
        }

        var field = new FieldEventValues(values.DownFrom, values.BackOn, values.ReasonId, values.Comments);
        CheckTimes(field);

        // Everything has been checked: nothing is changed unless all of it can be.
        Category = values.Category;
        Summary = summary;
        StatusId = values.StatusId;
        WorkStarted = values.WorkStarted;
        WorkEnded = values.WorkEnded;
        Contractor = Text(values.Contractor, WellEventConsts.MaxContractorLength);
        WhatFailedId = values.WhatFailedId;
        FailureCauseId = values.FailureCauseId;
        FailureDepth = values.FailureDepth;
        ExpenseClass = values.ExpenseClass;
        SetField(field);
    }

    /// <summary>
    /// Replaces what was typed with the list entries it became. A side already picked is left as it
    /// is. <paramref name="comments"/> is given when typed text had to be cut to fit an entry's name,
    /// and then carries the whole of it.
    /// </summary>
    internal void MoveFailureTextTo(Guid? whatFailedId, Guid? failureCauseId, string? comments = null)
    {
        WhatFailedId ??= whatFailedId;
        FailureCauseId ??= failureCauseId;
        WhatFailedText = null;
        FailureCauseText = null;
        if (comments != null)
        {
            Comments = comments;
        }
    }

    internal void SetField(FieldEventValues values)
    {
        CheckTimes(values);
        DownFrom = Minute(values.DownFrom);
        BackOn = Minute(values.BackOn);
        ReasonId = values.ReasonId;
        Comments = Text(values.Comments, WellConsts.MaxCommentsLength);
        Date = DownFrom != null ? DateOnly.FromDateTime(DownFrom.Value) : WorkStarted ?? Recorded;
    }

    private static void CheckTimes(FieldEventValues values)
    {
        if (values.BackOn != null && values.DownFrom == null)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.BackOnNeedsDown);
        }

        if (values.BackOn != null && values.BackOn <= values.DownFrom)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.BackOnBeforeDown);
        }
    }

    /// <summary>The class alone, for the demo loader: nothing else about the event changes, so nothing is allocated again.</summary>
    internal void SetExpenseClass(ExpenseClass? expenseClass) => ExpenseClass = expenseClass;

    /// <summary>Set by the job cost manager, which keeps the rules for it.</summary>
    internal void SetAfe(string? number, decimal? amount)
    {
        AfeNumber = number;
        AfeAmount = number == null ? null : amount;
    }

    internal WellEventDay SetDay(Guid? dayId, Guid newId, DateOnly workDate, decimal? hours, string? narrative)
    {
        if (hours is < 0 or > 24)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.HoursOutOfRange);
        }

        if (_days.Any(x => x.WorkDate == workDate && x.Id != dayId))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellEvents.DayTaken);
        }

        var day = dayId == null ? null : _days.FirstOrDefault(x => x.Id == dayId) ?? throw new EntityNotFoundException(typeof(WellEventDay), dayId);
        if (day == null)
        {
            day = new WellEventDay(newId, Id);
            _days.Add(day);
        }

        day.Set(workDate, hours == null ? null : Math.Round(hours.Value, 2), Text(narrative, WellConsts.MaxCommentsLength));
        return day;
    }

    internal void RemoveDay(Guid dayId)
    {
        var day = _days.FirstOrDefault(x => x.Id == dayId) ?? throw new EntityNotFoundException(typeof(WellEventDay), dayId);
        _days.Remove(day);
    }

    /// <summary>Times are kept to the minute; nobody reads a pump to the second.</summary>
    private static DateTime? Minute(DateTime? time) =>
        time == null ? null : new DateTime(time.Value.Year, time.Value.Month, time.Value.Day, time.Value.Hour, time.Value.Minute, 0, DateTimeKind.Unspecified);

    private static string? Text(string? text, int max)
    {
        var trimmed = text?.Trim();
        return trimmed.IsNullOrEmpty() ? null : Check.Length(trimmed, nameof(text), max);
    }
}

/// <summary>One day of work on an event: how long, and what was done.</summary>
public class WellEventDay : Entity<Guid>
{
    public Guid WellEventId { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public decimal? Hours { get; private set; }
    public string? Narrative { get; private set; }

    protected WellEventDay()
    {
    }

    internal WellEventDay(Guid id, Guid wellEventId)
        : base(id)
    {
        WellEventId = wellEventId;
    }

    internal void Set(DateOnly workDate, decimal? hours, string? narrative)
    {
        WorkDate = workDate;
        Hours = hours;
        Narrative = narrative;
    }
}
