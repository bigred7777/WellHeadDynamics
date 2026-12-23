using System;
using Volo.Abp.Timing;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Wells;

/// <summary>Which events the Events page lists.</summary>
public enum WellEventView
{
    /// <summary>Wells that are down with no back-on time, longest down first.</summary>
    DownNow = 0,

    /// <summary>Those, and events whose work has started and not ended.</summary>
    Open = 1,

    /// <summary>Every event, newest first, between two dates when they are given.</summary>
    All = 2
}

public class WellEventListInput
{
    public WellEventView View { get; set; }
    public WellEventCategory? Category { get; set; }
    public Guid? ReasonId { get; set; }
    public Guid? LeaseId { get; set; }

    /// <summary>Wells that are on the route today.</summary>
    public Guid? RouteId { get; set; }

    /// <summary>For <see cref="WellEventView.All"/>: the first and last event date wanted.</summary>
    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    [Range(0, int.MaxValue)]
    public int SkipCount { get; set; }

    /// <summary>At most 200 are answered, whatever is asked.</summary>
    [Range(1, int.MaxValue)]
    public int MaxResultCount { get; set; } = 50;
}

public class WellEventListDto : PagedResultDto<WellEventDto>
{
    /// <summary>How many of the user's wells are down now, whatever the filters.</summary>
    public int DownNowCount { get; set; }

    public int OpenCount { get; set; }
}

public class WellEventDto : EntityDto<Guid>
{
    public Guid WellId { get; set; }
    public string WellName { get; set; } = null!;

    /// <summary>The day the event is filed under.</summary>
    public DateOnly Date { get; set; }

    public string Summary { get; set; } = null!;
    public WellEventCategory Category { get; set; }
    public Guid? ReasonId { get; set; }
    public string? ReasonName { get; set; }
    public Guid? StatusId { get; set; }
    public string? StatusName { get; set; }

    /// <summary>Wall-clock time, as typed, with no time zone.</summary>
    [DisableDateTimeNormalization]
    public DateTime? DownFrom { get; set; }

    [DisableDateTimeNormalization]
    public DateTime? BackOn { get; set; }
    public bool IsDown { get; set; }
    public bool IsOpen { get; set; }

    /// <summary>From going down to coming back on, or to now for a well still down. Null when the event did not stop the well.</summary>
    public decimal? HoursDown { get; set; }

    /// <summary>The route the well is on today.</summary>
    public string? RouteName { get; set; }

    /// <summary>Nothing set beyond what field entry sets, so field entry may delete it.</summary>
    public bool IsFieldOnly { get; set; }
}

public class WellEventDetailDto : WellEventDto
{
    public DateOnly? WorkStarted { get; set; }
    public DateOnly? WorkEnded { get; set; }
    public string? Contractor { get; set; }

    /// <summary>An entry of the "What failed" list.</summary>
    public Guid? WhatFailedId { get; set; }
    public string? WhatFailedName { get; set; }

    /// <summary>False when the entry has been made inactive: it stays on this event and is not offered for others.</summary>
    public bool WhatFailedActive { get; set; }

    /// <summary>An entry of the "Failure causes" list.</summary>
    public Guid? FailureCauseId { get; set; }
    public string? FailureCauseName { get; set; }
    public bool FailureCauseActive { get; set; }
    public decimal? FailureDepth { get; set; }
    public string? Comments { get; set; }

    /// <summary>How the event's cost is budgeted. Not money: seen and set with the rest of the event.</summary>
    public ExpenseClass? ExpenseClass { get; set; }

    /// <summary>The number of the job's approved budget: a reference. Its amount is with the job costs, for those who may see them.</summary>
    public string? AfeNumber { get; set; }

    /// <summary>Set for an event of the Drilling category.</summary>
    public WellheadDynamics.WellStrap.Drilling.DrillingJobDto? Drilling { get; set; }

    /// <summary>The daily log, in the order the work was done.</summary>
    public List<WellEventDayDto> Days { get; set; } = new();

    /// <summary>
    /// Days in a closed period whose stored allocation does not reflect this well's downtime as it now
    /// stands. They stay as they are until someone who may close periods has them worked out again.
    /// </summary>
    public List<DateOnly> ClosedDaysLeft { get; set; } = new();
}

public class WellEventDayDto : EntityDto<Guid>
{
    public DateOnly WorkDate { get; set; }
    public decimal? Hours { get; set; }
    public string? Narrative { get; set; }
}

public class SaveWellEventDto
{
    [EnumDataType(typeof(WellEventCategory))]
    public WellEventCategory Category { get; set; }

    [Required]
    [StringLength(WellEventConsts.MaxSummaryLength)]
    public string Summary { get; set; } = null!;

    public Guid? ReasonId { get; set; }
    public Guid? StatusId { get; set; }
    [DisableDateTimeNormalization]
    public DateTime? DownFrom { get; set; }
    [DisableDateTimeNormalization]
    public DateTime? BackOn { get; set; }
    public DateOnly? WorkStarted { get; set; }
    public DateOnly? WorkEnded { get; set; }

    [StringLength(WellEventConsts.MaxContractorLength)]
    public string? Contractor { get; set; }

    public Guid? WhatFailedId { get; set; }

    public Guid? FailureCauseId { get; set; }

    public decimal? FailureDepth { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }

    public ExpenseClass? ExpenseClass { get; set; }

    /// <summary>Needed when the category is Drilling; ignored otherwise.</summary>
    public WellheadDynamics.WellStrap.Drilling.SaveDrillingJobDto? Drilling { get; set; }
}

/// <summary>The part of an event entered from the field.</summary>
public class SaveFieldEventDto
{
    [DisableDateTimeNormalization]
    public DateTime? DownFrom { get; set; }
    [DisableDateTimeNormalization]
    public DateTime? BackOn { get; set; }
    public Guid? ReasonId { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }
}

public class MarkDownDto
{
    [DisableDateTimeNormalization]
    public DateTime DownFrom { get; set; }
    public Guid? ReasonId { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }
}

public class MarkBackOnDto
{
    [DisableDateTimeNormalization]
    public DateTime BackOn { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Comments { get; set; }
}

public class SaveWellEventDayDto
{
    public DateOnly WorkDate { get; set; }
    public decimal? Hours { get; set; }

    [StringLength(WellConsts.MaxCommentsLength)]
    public string? Narrative { get; set; }
}

/// <summary>
/// Well events: what happened to a well, and when it was down. Methods that start an event take the
/// well's id; the others take the event's.
/// </summary>
public interface IWellEventsAppService : IApplicationService
{
    Task<WellEventListDto> GetListAsync(WellEventListInput input);

    /// <summary>By the event's id, with its daily log.</summary>
    Task<WellEventDetailDto> GetAsync(Guid id);

    /// <summary>By the well's id: its events, newest first.</summary>
    Task<ListResultDto<WellEventDto>> GetForWellAsync(Guid id);

    /// <summary>By the well's id.</summary>
    Task<WellEventDetailDto> CreateAsync(Guid id, SaveWellEventDto input);

    Task<WellEventDetailDto> UpdateAsync(Guid id, SaveWellEventDto input);

    /// <summary>Changes the down time, the back-on time, the reason and the comments, and nothing else.</summary>
    Task<WellEventDetailDto> UpdateFieldAsync(Guid id, SaveFieldEventDto input);

    /// <summary>By the well's id: the well stopped producing.</summary>
    Task<WellEventDetailDto> MarkDownAsync(Guid id, MarkDownDto input);

    Task<WellEventDetailDto> MarkBackOnAsync(Guid id, MarkBackOnDto input);

    Task DeleteAsync(Guid id);

    Task<WellEventDetailDto> AddDayAsync(Guid id, SaveWellEventDayDto input);

    Task<WellEventDetailDto> UpdateDayAsync(Guid id, Guid dayId, SaveWellEventDayDto input);

    Task<WellEventDetailDto> DeleteDayAsync(Guid id, Guid dayId);
}
