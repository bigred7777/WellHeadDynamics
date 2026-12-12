using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace WellheadDynamics.WellStrap.Production;

public class GetMonthInput
{
    /// <summary>A year and month, like 2026-12.</summary>
    [Required]
    public string Month { get; set; } = null!;
}

/// <summary>Every battery's production for a month.</summary>
public class ProductionMonthDto
{
    public string Month { get; set; } = null!;

    /// <summary>The days of the month that have come: all of a past month, up to today for this one.</summary>
    public int Days { get; set; }

    /// <summary>By route, then name.</summary>
    public List<BatteryMonthSummaryDto> Batteries { get; set; } = new();
}

public class BatteryMonthSummaryDto : EntityDto<Guid>
{
    public string Name { get; set; } = null!;
    public Guid? RouteId { get; set; }
    public string? RouteName { get; set; }

    /// <summary>Completions taking part in the battery's allocation on the last day of the month it has a figure for.</summary>
    public int Wells { get; set; }

    public decimal Oil { get; set; }
    public decimal Water { get; set; }
    public decimal Gas { get; set; }

    /// <summary>Days the battery has a production figure for.</summary>
    public int DaysGauged { get; set; }

    /// <summary>Of those, the days on which oil, water or gas could not be shared among the wells.</summary>
    public int DaysNotAllocated { get; set; }
}

/// <summary>One battery's month: its days, and what each well was allocated on each.</summary>
public class BatteryMonthDto
{
    public Guid BatteryId { get; set; }
    public string BatteryName { get; set; } = null!;
    public string? RouteName { get; set; }
    public string Month { get; set; } = null!;
    public int Days { get; set; }
    public DateOnly? ClosedThrough { get; set; }

    /// <summary>Whether this user may have the month allocated again.</summary>
    public bool CanRecalculate { get; set; }

    /// <summary>The days the battery has a figure for, oldest first.</summary>
    public List<BatteryDayDto> BatteryDays { get; set; } = new();

    /// <summary>The wells that took part on any of them, by name.</summary>
    public List<BatteryMonthWellDto> Wells { get; set; } = new();
}

public class BatteryDayDto
{
    public DateOnly Date { get; set; }
    public decimal Oil { get; set; }
    public decimal Water { get; set; }
    public decimal Gas { get; set; }
    public AllocationStatus OilStatus { get; set; }
    public AllocationStatus WaterStatus { get; set; }
    public AllocationStatus GasStatus { get; set; }
    public int Participants { get; set; }
    public int Producing { get; set; }

    /// <summary>How many wells had no test, when that is why a product was not allocated.</summary>
    public int LackingTest { get; set; }

    /// <summary>The sum of the rates the wells shared by; null when the product was not shared by rates.</summary>
    public decimal? OilTestTotal { get; set; }

    public decimal? WaterTestTotal { get; set; }
    public decimal? GasTestTotal { get; set; }
}

public class BatteryMonthWellDto
{
    public Guid CompletionId { get; set; }
    public Guid? WellId { get; set; }
    public string Name { get; set; } = null!;

    /// <summary>As of the last day in the month it took part.</summary>
    public string? StatusName { get; set; }

    public bool IsProducing { get; set; }

    /// <summary>The test it shared by on that day.</summary>
    public DateOnly? TestDate { get; set; }

    public decimal? TestOilRate { get; set; }
    public decimal? TestWaterRate { get; set; }
    public decimal? TestGasRate { get; set; }

    /// <summary>Its share of oil on that day, when oil was allocated.</summary>
    public decimal? OilShare { get; set; }

    /// <summary>The days it took part. A day it was on another battery, or not yet on any, is absent.</summary>
    public List<WellVolumesDto> Days { get; set; } = new();
}

/// <summary>What a completion was allocated on a day. A volume is null when that product was not allocated.</summary>
public class WellVolumesDto
{
    public DateOnly Date { get; set; }
    public Guid CompletionId { get; set; }
    public decimal? Oil { get; set; }
    public decimal? Water { get; set; }
    public decimal? Gas { get; set; }

    /// <summary>How much of the day the well was down, from its events. Zero when it was not.</summary>
    public decimal HoursDown { get; set; }

    /// <summary>
    /// The completion's share: oil by its net oil interest, gas by its net gas interest, water by its
    /// working interest. Null when the volume or its interest is missing; never the gross figure. Not rounded.
    /// </summary>
    public decimal? NetOil { get; set; }

    public decimal? NetWater { get; set; }
    public decimal? NetGas { get; set; }
}

/// <summary>A well's production: by month, and day by day for the last ninety days.</summary>
public class WellProductionDto
{
    public List<WellProductionCompletionDto> Completions { get; set; } = new();

    /// <summary>Newest first, then by completion. At most the last thirty-six months.</summary>
    public List<WellMonthDto> Months { get; set; } = new();
}

/// <summary>How far back a well's history graph reaches. The first two are drawn by day, the others by month.</summary>
public enum WellHistoryRange
{
    Days90 = 0,
    Year1 = 1,
    Years3 = 2,
    All = 3
}

public class GetWellHistoryInput
{
    public WellHistoryRange Range { get; set; }
}

/// <summary>A well's production as points for a graph.</summary>
public class WellHistoryDto
{
    public WellHistoryRange Range { get; set; }

    /// <summary>True when a point is a month, false when it is a day.</summary>
    public bool Monthly { get; set; }

    /// <summary>The first day the graph covers.</summary>
    public DateOnly From { get; set; }

    /// <summary>Today.</summary>
    public DateOnly To { get; set; }

    public List<WellProductionCompletionDto> Completions { get; set; } = new();

    /// <summary>Oldest first, then by completion.</summary>
    public List<WellHistoryPointDto> Points { get; set; } = new();

    /// <summary>The targets that cover any day from From to To.</summary>
    public List<TargetDto> Targets { get; set; } = new();
}

/// <summary>
/// What a completion made per day, on a day or on average over a month. A month's figure is the volume
/// allocated in it over the days that product was allocated, so it sits beside a day's figure and a target.
/// </summary>
public class WellHistoryPointDto
{
    /// <summary>The day, or the first of the month.</summary>
    public DateOnly Date { get; set; }

    public Guid CompletionId { get; set; }

    /// <summary>Null when the product was allocated on no day of the period.</summary>
    public decimal? Oil { get; set; }

    public decimal? Water { get; set; }
    public decimal? Gas { get; set; }

    /// <summary>Null when the volume or its interest is missing; never the gross figure.</summary>
    public decimal? NetOil { get; set; }

    public decimal? NetWater { get; set; }
    public decimal? NetGas { get; set; }

    /// <summary>The days the oil figure rests on.</summary>
    public int OilDays { get; set; }

    public int WaterDays { get; set; }
    public int GasDays { get; set; }

    /// <summary>The days the completion took part in a battery's allocation in the period.</summary>
    public int Days { get; set; }
}

public class WellProductionCompletionDto
{
    public Guid CompletionId { get; set; }
    public string Name { get; set; } = null!;

    /// <summary>
    /// Fractions from 0 to 1: the completion's interests in force today. Each day's net figure uses the
    /// interests in force that day, which may differ; see <see cref="InterestChangedOn"/>.
    /// </summary>
    public decimal? WorkingInterest { get; set; }

    public decimal? NetOilInterest { get; set; }
    public decimal? NetGasInterest { get; set; }

    /// <summary>Which interests are not entered, in words ("net oil and net gas"), or null when all are.</summary>
    public string? MissingInterests { get; set; }

    /// <summary>The date of the latest change to the completion's interests within what is shown, or null when there was none.</summary>
    public DateOnly? InterestChangedOn { get; set; }

    /// <summary>Whether the completion has ever been given a target.</summary>
    public bool HasTargets { get; set; }
}

public class WellMonthDto
{
    public string Month { get; set; } = null!;
    public Guid CompletionId { get; set; }

    /// <summary>The batteries it flowed to in the month, in order.</summary>
    public List<string> BatteryNames { get; set; } = new();

    /// <summary>Sums over the days that were allocated.</summary>
    public decimal Oil { get; set; }

    public decimal Water { get; set; }
    public decimal Gas { get; set; }

    /// <summary>Days it took part in a battery's allocation.</summary>
    public int Days { get; set; }

    /// <summary>Of those, the days on which all three products were allocated.</summary>
    public int DaysAllocated { get; set; }

    public int DaysProducing { get; set; }

    /// <summary>The month's net volumes: the sum of its days' net, to two decimals. Null when the interest is missing.</summary>
    public decimal? NetOil { get; set; }

    public decimal? NetWater { get; set; }
    public decimal? NetGas { get; set; }

    /// <summary>The oil target over the days oil was allocated. Null when no such day had one.</summary>
    public decimal? OilTarget { get; set; }

    public decimal? NetOilTarget { get; set; }

    /// <summary>Oil made on the days that had a target, less the target; so both sides cover the same days.</summary>
    public decimal? OilDifference { get; set; }

    /// <summary>Oil made on the days that had a target as a percentage of the target. Null when the target is nothing.</summary>
    public decimal? OilPercent { get; set; }

    public decimal? NetOilDifference { get; set; }
    public decimal? NetOilPercent { get; set; }

    /// <summary>Days of the month with production on which the completion was producing and had no target.</summary>
    public int DaysWithoutTarget { get; set; }
}

public class WellDayDto : WellVolumesDto
{
    public Guid BatteryId { get; set; }
    public string BatteryName { get; set; } = null!;
    public decimal? OilShare { get; set; }
    public AllocationStatus OilStatus { get; set; }
    public AllocationStatus WaterStatus { get; set; }
    public AllocationStatus GasStatus { get; set; }
    public DateOnly? TestDate { get; set; }
    public decimal? TestOilRate { get; set; }
    public decimal? TestWaterRate { get; set; }
    public decimal? TestGasRate { get; set; }
    public bool IsProducing { get; set; }
}

public class RecalculateInput : GetMonthInput
{
    /// <summary>Also work out the month's closed days again, as things now stand.</summary>
    public bool IncludeClosed { get; set; }
}

/// <summary>What batteries made and how it was shared among their wells.</summary>
public interface IProductionAppService : IApplicationService
{
    Task<ProductionMonthDto> GetMonthAsync(GetMonthInput input);

    Task<BatteryMonthDto> GetBatteryMonthAsync(Guid id, GetMonthInput input);

    /// <summary>By the well's id.</summary>
    Task<WellProductionDto> GetForWellAsync(Guid id);

    /// <summary>A well's days in one month, newest first.</summary>
    Task<ListResultDto<WellDayDto>> GetWellMonthAsync(Guid id, GetMonthInput input);

    /// <summary>A well's production as points for a graph: by day for a year or less, by month beyond.</summary>
    Task<WellHistoryDto> GetWellHistoryAsync(Guid id, GetWellHistoryInput input);

    /// <summary>Has a battery's month allocated again, and answers the month as it then is.</summary>
    Task<BatteryMonthDto> RecalculateAsync(Guid id, RecalculateInput input);
}
