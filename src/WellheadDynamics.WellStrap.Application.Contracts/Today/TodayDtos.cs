namespace WellheadDynamics.WellStrap.Today;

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
