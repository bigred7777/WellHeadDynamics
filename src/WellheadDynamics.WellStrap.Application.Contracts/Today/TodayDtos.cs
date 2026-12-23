using System;
using System.Collections.Generic;

namespace WellheadDynamics.WellStrap.Today;

/// <summary>What needs a look this morning, among the wells the person may see.</summary>
public class TodayDto
{
    /// <summary>The tenant's today.</summary>
    public DateOnly Date { get; set; }

    /// <summary>When it was worked out, by the tenant's clock: "6:42 AM CST".</summary>
    public string WorkedOutAtText { get; set; } = null!;

    /// <summary>How many wells the person may see.</summary>
    public int Wells { get; set; }

    /// <summary>The cards' counts added up.</summary>
    public int Things { get; set; }

    public TodayLimitsDto Limits { get; set; } = null!;

    /// <summary>Whether the person may open the report a card leads to.</summary>
    public bool MayRunReports { get; set; }

    /// <summary>Only the cards for data the person may see, in the page's order. None at all means no Today for them.</summary>
    public List<TodayCardDto> Cards { get; set; } = new();
}

public class TodayCardDto
{
    /// <summary>down-now, no-gauge, tests-overdue, under-target, units-due or failed-again.</summary>
    public string Key { get; set; } = null!;

    /// <summary>Everything that qualifies, not only the lines sent.</summary>
    public int Count { get; set; }

    /// <summary>The first five.</summary>
    public List<TodayLineDto> Lines { get; set; } = new();

    /// <summary>How many lines there are beyond those sent. Not always the count less the lines: one line may be several things.</summary>
    public int More { get; set; }

    /// <summary>The dates the card used, for the report it leads to.</summary>
    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }
}

public class TodayLineDto
{
    public Guid? WellId { get; set; }
    public Guid? BatteryId { get; set; }

    /// <summary>The well or battery.</summary>
    public string Name { get; set; } = null!;

    /// <summary>What it is about: a reason, the tanks, what failed.</summary>
    public string? What { get; set; }

    /// <summary>The figure: "12.4 days", "2 tanks", "never tested".</summary>
    public string Detail { get; set; } = null!;

    /// <summary>Past the tenant's limit, on a card that lists things on either side of it.</summary>
    public bool Marked { get; set; }
}

/// <summary>The three limits behind the Today page.</summary>
public class TodayLimitsDto
{
    /// <summary>A well down longer than this many days is marked. 1 to 365.</summary>
    public int DaysDown { get; set; }

    /// <summary>A producing well not tested for longer than this many days is overdue. 1 to 730.</summary>
    public int DaysBetweenTests { get; set; }

    /// <summary>A well whose oil over seven days is below target by more than this percent is listed. 1 to 100.</summary>
    public int PercentUnderTarget { get; set; }
}
