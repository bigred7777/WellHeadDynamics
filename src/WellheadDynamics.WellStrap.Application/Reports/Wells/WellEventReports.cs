using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Timing;
using WellheadDynamics.WellStrap.Wells;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Reports.Wells;

/// <summary>
/// Reports on what happened to wells. A day belongs where the well was on that day: a well that changed
/// route shows its downtime under each for the days it was there.
/// </summary>
public abstract class WellEventsReport : WellsReport
{
    public override ReportDates Dates => ReportDates.Range;
    public override string GroupLabel => "Lease";

    /// <summary>Whether any completion of the well was, on the day, where the filters ask.</summary>
    protected static bool Includes(ReportContext context, Guid wellId, DateOnly day) =>
        context.World.CompletionsOf(wellId).Any(x => context.Includes(x.Id, day));

    protected static IOrderedEnumerable<T> ByWell<T>(IEnumerable<T> items, Func<T, WellInfo> of) =>
        items.OrderBy(x => of(x).Lease.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => of(x).Well.WellNumber, WellNumberOrder.Instance);
}

/// <summary>How long each well was down inside the range. A well that was never down is not listed.</summary>
public class DowntimeReport : WellEventsReport
{
    private readonly TenantClock _tenantClock;

    public DowntimeReport(TenantClock tenantClock)
    {
        _tenantClock = tenantClock;
    }

    public override string Key => "downtime";
    public override string Title => "Downtime";
    public override string Description => "Hours each well was down, and the share of the range that is.";

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("well", "Well"), new("events", "Events", ColumnType.Integer), new("hoursDown", "Hours down", ColumnType.Number, 2, Total: true),
        new("percent", "% of range down", ColumnType.Number, 2)
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var ids = context.World.Wells.Keys.ToList();
        var start = context.From.ToDateTime(TimeOnly.MinValue);
        var end = context.To.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var moment = _tenantClock.Now;
        var now = moment.Now;

        // The events dated in the range, to count; and every one whose downtime reaches into it, to add up.
        var (from, to) = (context.From, context.To);
        var events = await context.World.ListAsync<WellEvent>(x =>
            ids.Contains(x.WellId) && ((x.Date >= from && x.Date <= to) || (x.DownFrom != null && x.DownFrom < end && (x.BackOn == null || x.BackOn > start))));

        var rows = new List<(WellInfo Well, int Events, decimal Hours, decimal Of)>();
        foreach (var group in events.GroupBy(x => x.WellId))
        {
            var well = context.World.Wells[group.Key];
            var intervals = group.Where(x => x.DownFrom != null).Select(x => new DownInterval(x.DownFrom!.Value, x.BackOn)).ToList();
            decimal hours = 0;
            decimal of = 0;
            for (var day = context.From; day <= context.To; day = day.AddDays(1))
            {
                if (!Includes(context, well.Id, day))
                {
                    continue;
                }

                // A well still down is counted to now, not to the end of a range that has not happened yet.
                var dayStart = day.ToDateTime(TimeOnly.MinValue);
                hours += Downtime.HoursDown(intervals, dayStart, dayStart.AddDays(1), now, moment.Zone);
                // A day is 24 hours long but for the two the clocks change on.
                of += moment.HoursIn(day);
            }

            if (hours > 0)
            {
                rows.Add((well, group.Count(x => x.Date >= from && x.Date <= to && Includes(context, well.Id, x.Date)), hours, of));
            }
        }

        return ByWell(rows, x => x.Well).Select(x => new ReportRow(
            new object?[] { x.Well.Well.WellNumber, x.Events, Math.Round(x.Hours, 2), Math.Round(x.Hours / x.Of * 100, 2) },
            WellId: x.Well.Id, Group: x.Well.Lease.Name)).ToList();
    }
}

/// <summary>Each event filed in the range, with when the well went down and came back and what failed.</summary>
public class WellEventsListReport : WellEventsReport
{
    public override string Key => "well-events";
    public override string Title => "Well events";
    public override string Description => "What happened to each well, with downtime and what failed.";

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("date", "Date", ColumnType.Date), new("well", "Well"), new("summary", "Summary"), new("category", "Category"), new("reason", "Reason"),
        new("status", "Status"), new("downFrom", "Down from"), new("backOn", "Back on"), new("hoursDown", "Hours down", ColumnType.Number, 2),
        new("whatFailed", "What failed"), new("cause", "Cause")
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var ids = context.World.Wells.Keys.ToList();
        var (from, to) = (context.From, context.To);
        var events = (await context.World.ListAsync<WellEvent>(x => ids.Contains(x.WellId) && x.Date >= from && x.Date <= to))
            .Where(x => Includes(context, x.WellId, x.Date))
            .Select(x => (Event: x, Well: context.World.Wells[x.WellId]));

        // Times are wall-clock times as typed; written so they sort.
        static string? Time(DateTime? time) => time?.ToString("yyyy-MM-dd HH:mm");
        return events
            .OrderBy(x => x.Well.Lease.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Event.Date).ThenBy(x => x.Well.Well.WellNumber, WellNumberOrder.Instance)
            .ThenBy(x => x.Event.DownFrom).ThenBy(x => x.Event.Summary)
            .Select(x => new ReportRow(
                new object?[]
                {
                    x.Event.Date, x.Well.Well.WellNumber, x.Event.Summary, Category(x.Event.Category), context.World.Name(x.Event.ReasonId),
                    context.World.Name(x.Event.StatusId), Time(x.Event.DownFrom), x.Event.IsDown ? "Still down" : Time(x.Event.BackOn),
                    x.Event.DownFrom != null && x.Event.BackOn != null ? Math.Round((decimal)(x.Event.BackOn.Value - x.Event.DownFrom.Value).TotalHours, 2) : null,
                    context.World.Name(x.Event.WhatFailedId), context.World.Name(x.Event.FailureCauseId)
                },
                WellId: x.Well.Id, Group: x.Well.Lease.Name))
            .ToList();
    }

    private static string Category(WellEventCategory category) => category switch
    {
        WellEventCategory.Subsurface => "Subsurface",
        WellEventCategory.Surface => "Surface",
        WellEventCategory.Drilling => "Drilling",
        _ => "Other"
    };
}
