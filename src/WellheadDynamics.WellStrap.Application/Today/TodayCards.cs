using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Reports.WellProduction;
using WellheadDynamics.WellStrap.Timing;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Today;

/// <summary>
/// The six cards of the Today page. Three are made from the rows of the report they lead to, run for
/// the same person, so they cannot disagree with it. Three have rules of their own, because their
/// reports read more than a page opened every morning should; tests hold those to their reports.
/// Every card counts everything that qualifies and lists the first five.
/// </summary>
public class TodayCards : ITransientDependency
{
    public const int LinesShown = 5;
    public const int TargetDays = 7;
    public const int AgainDays = 30;

    public const string DownNow = "down-now";
    public const string NoGauge = "no-gauge";
    public const string TestsOverdue = "tests-overdue";
    public const string UnderTarget = "under-target";
    public const string UnitsDue = "units-due";
    public const string FailedAgain = "failed-again";

    private readonly ReportRunner _runner;
    private readonly IReadOnlyRepository<WellEvent, Guid> _events;
    private readonly IReadOnlyRepository<Tank, Guid> _tanks;
    private readonly IReadOnlyRepository<Meter, Guid> _meters;
    private readonly IReadOnlyRepository<TankGauge, Guid> _gauges;
    private readonly IReadOnlyRepository<MeterReading, Guid> _readings;
    private readonly IReadOnlyRepository<WellTest, Guid> _tests;
    private readonly IAsyncQueryableExecuter _executer;

    public TodayCards(
        ReportRunner runner,
        IReadOnlyRepository<WellEvent, Guid> events,
        IReadOnlyRepository<Tank, Guid> tanks,
        IReadOnlyRepository<Meter, Guid> meters,
        IReadOnlyRepository<TankGauge, Guid> gauges,
        IReadOnlyRepository<MeterReading, Guid> readings,
        IReadOnlyRepository<WellTest, Guid> tests,
        IAsyncQueryableExecuter executer)
    {
        _runner = runner;
        _events = events;
        _tanks = tanks;
        _meters = meters;
        _gauges = gauges;
        _readings = readings;
        _tests = tests;
        _executer = executer;
    }

    private static TodayCardDto Card<T>(string key, IReadOnlyCollection<T> all, Func<T, TodayLineDto> line, int? count = null, DateOnly? from = null, DateOnly? to = null) =>
        new()
        {
            Key = key, Count = count ?? all.Count, Lines = all.Take(LinesShown).Select(line).ToList(), More = Math.Max(0, all.Count - LinesShown), From = from,
            To = to
        };

    private static string Plural(long n, string one) => n == 1 ? $"1 {one}" : $"{n} {one}s";

    /// <summary>Wells with an open down time, longest first. A well is marked when it has been down longer than the limit.</summary>
    public async Task<TodayCardDto> DownNowAsync(ReportWorld world, TenantNow moment, TodayLimits limits)
    {
        // The events list's "down now": a time down with no time back on.
        var open = (await _events.GetListAsync(x => x.DownFrom != null && x.BackOn == null))
            .Where(x => world.Wells.ContainsKey(x.WellId))
            .Select(x => (Event: x, Well: world.Wells[x.WellId], Hours: Math.Max(0, moment.Hours(x.DownFrom!.Value, moment.Now))))
            .OrderByDescending(x => x.Hours).ThenBy(x => x.Well.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Card(DownNow, open, x => new TodayLineDto
        {
            WellId = x.Well.Id, Name = x.Well.Name, What = world.Name(x.Event.ReasonId) ?? x.Event.Summary,
            Detail = $"{(x.Hours / 24).ToString("0.0", CultureInfo.InvariantCulture)} days", Marked = x.Hours > limits.DaysDown * 24m
        });
    }

    /// <summary>
    /// Tanks and meters in use with no entry dated yesterday, a line for each battery. The Missing
    /// gauges report's rule for one day: in use from its first entry, so one with an entry before
    /// yesterday and none on it; one made inactive is not chased.
    /// </summary>
    public async Task<TodayCardDto> NoGaugeAsync(ReportWorld world, DateOnly yesterday)
    {
        var batteryIds = world.Batteries.Keys.ToList();
        var tanks = (await _tanks.GetListAsync(x => batteryIds.Contains(x.BatteryId) && x.IsActive)).ToList();
        var meters = (await _meters.GetListAsync(x => batteryIds.Contains(x.BatteryId) && x.IsActive)).ToList();

        // Which ids have an entry before the day, and which on it: two short lists each, never the entries themselves.
        var gauges = await _gauges.GetQueryableAsync();
        var readings = await _readings.GetQueryableAsync();
        var gaugedBefore = (await _executer.ToListAsync(gauges.Where(x => batteryIds.Contains(x.BatteryId) && x.Date < yesterday).Select(x => x.TankId).Distinct())).ToHashSet();
        var gaugedThen = (await _executer.ToListAsync(gauges.Where(x => batteryIds.Contains(x.BatteryId) && x.Date == yesterday).Select(x => x.TankId).Distinct())).ToHashSet();
        var readBefore = (await _executer.ToListAsync(readings.Where(x => batteryIds.Contains(x.BatteryId) && x.Date < yesterday).Select(x => x.MeterId).Distinct())).ToHashSet();
        var readThen = (await _executer.ToListAsync(readings.Where(x => batteryIds.Contains(x.BatteryId) && x.Date == yesterday).Select(x => x.MeterId).Distinct())).ToHashSet();

        var missing = tanks.Where(x => gaugedBefore.Contains(x.Id) && !gaugedThen.Contains(x.Id)).Select(x => (x.BatteryId, IsTank: true, x.Name))
            .Concat(meters.Where(x => readBefore.Contains(x.Id) && !readThen.Contains(x.Id)).Select(x => (x.BatteryId, IsTank: false, x.Name)))
            .ToList();

        var batteries = missing.GroupBy(x => x.BatteryId)
            .Select(x => (
                Battery: world.Batteries[x.Key],
                Items: x.OrderByDescending(i => i.IsTank).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList()))
            .OrderByDescending(x => x.Items.Count).ThenBy(x => x.Battery.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Card(NoGauge, batteries, x =>
        {
            var tankCount = x.Items.Count(i => i.IsTank);
            var meterCount = x.Items.Count - tankCount;
            return new TodayLineDto
            {
                BatteryId = x.Battery.Id, Name = x.Battery.Name, What = string.Join(", ", x.Items.Select(i => i.Name)),
                Detail = string.Join(", ", new[] { tankCount > 0 ? Plural(tankCount, "tank") : null, meterCount > 0 ? Plural(meterCount, "meter") : null }.Where(s => s != null))
            };
        }, count: missing.Count, from: yesterday, to: yesterday);
    }

    /// <summary>
    /// Wells producing today whose last test, over all their completions, is more than the limit of
    /// days ago, or that have never been tested. Never tested first, then the longest.
    /// </summary>
    public async Task<TodayCardDto> TestsOverdueAsync(ReportWorld world, DateOnly today, TodayLimits limits)
    {
        var producing = world.Completions.Values
            .Where(x => x.On(today) is { } now && world.Statuses.TryGetValue(now.StatusId, out var status) && status.IsProducing)
            .Select(x => x.Well.Id).ToHashSet();
        if (producing.Count == 0)
        {
            return Card(TestsOverdue, Array.Empty<int>(), _ => new TodayLineDto());
        }

        // The latest test of each completion, asked of the database as one grouped question.
        var tests = await _tests.GetQueryableAsync();
        var latest = (await _executer.ToListAsync(tests.GroupBy(x => x.CompletionId).Select(x => new { CompletionId = x.Key, Last = x.Max(t => t.Date) })))
            .ToDictionary(x => x.CompletionId, x => x.Last);

        var overdue = producing
            .Select(id => (
                Well: world.Wells[id],
                Last: world.CompletionsOf(id).Select(c => latest.TryGetValue(c.Id, out var last) ? last : (DateOnly?)null).Where(x => x != null).Max()))
            .Select(x => (x.Well, x.Last, Days: x.Last == null ? (int?)null : today.DayNumber - x.Last.Value.DayNumber))
            .Where(x => x.Days == null || x.Days > limits.DaysBetweenTests)
            .OrderBy(x => x.Days != null).ThenByDescending(x => x.Days).ThenBy(x => x.Well.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Card(TestsOverdue, overdue, x => new TodayLineDto
        {
            WellId = x.Well.Id, Name = x.Well.Name, Detail = x.Days == null ? "never tested" : $"{x.Days} days"
        });
    }

    /// <summary>What the Production against target report lists, gross, for the seven days to yesterday, that is more than the limit under.</summary>
    public async Task<TodayCardDto> UnderTargetAsync(DateOnly today, TodayLimits limits)
    {
        var (from, to) = (today.AddDays(-TargetDays), today.AddDays(-1));
        var run = await _runner.RowsAsync(
            new RunReportDto { Key = "production-against-target", From = from, To = to, Option = ProductionAgainstTargetReport.Gross }, asReport: false);
        var (well, oil, target) = (Index(run, "well"), Index(run, "oil"), Index(run, "oilTarget"));

        var under = run.Rows
            .Select(x => (Row: x, Oil: x.Cells[oil] as decimal? ?? 0, Target: x.Cells[target] as decimal? ?? 0))
            .Where(x => x.Target > 0)
            .Select(x => (x.Row, x.Oil, x.Target, Under: (x.Target - x.Oil) / x.Target * 100))
            .Select(x => (x.Row, x.Oil, x.Target, x.Under, Percent: Math.Round(x.Under, MidpointRounding.AwayFromZero)))
            .Where(x => x.Percent > limits.PercentUnderTarget)
            .Select(x => (x.Row, x.Oil, x.Target, x.Under, x.Percent, Name: $"{x.Row.Group} # {x.Row.Cells[well]}"))
            .OrderByDescending(x => x.Under).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Card(UnderTarget, under, x => new TodayLineDto
        {
            WellId = x.Row.WellId, Name = x.Name,
            Detail = $"{x.Oil.ToString("0", CultureInfo.InvariantCulture)} of {x.Target.ToString("0", CultureInfo.InvariantCulture)} bbl · {x.Percent.ToString("0", CultureInfo.InvariantCulture)}% under"
        }, from: from, to: to);
    }

    /// <summary>Every line of the Pumping units due report as of today, in its order: most overdue first.</summary>
    public async Task<TodayCardDto> UnitsDueAsync(DateOnly today)
    {
        var run = await _runner.RowsAsync(new RunReportDto { Key = "pumping-units-due", To = today }, asReport: false);
        var (well, due, overdue) = (Index(run, "well"), Index(run, "due"), Index(run, "overdue"));

        return Card(UnitsDue, run.Rows, x =>
        {
            var over = Convert.ToInt64(x.Cells[overdue] ?? 0L);
            return new TodayLineDto
            {
                WellId = x.WellId, Name = (string)x.Cells[well]!,
                Detail = over <= 0 ? "due today" : $"due {((DateOnly)x.Cells[due]!).ToString("MMM d", CultureInfo.InvariantCulture)} · {Plural(over, "day")} over"
            };
        }, to: today);
    }

    /// <summary>
    /// The wells the Failure frequency report marks, run for the thirty days to today: a last failure
    /// in those days within ninety of the one before. The latest failure first.
    /// </summary>
    public async Task<TodayCardDto> FailedAgainAsync(DateOnly today)
    {
        var from = today.AddDays(-(AgainDays - 1));
        var run = await _runner.RowsAsync(new RunReportDto { Key = "failure-frequency", From = from, To = today }, asReport: false);
        var (well, last, failed, cause, since) = (Index(run, "well"), Index(run, "last"), Index(run, "whatFailed"), Index(run, "cause"), Index(run, "daysSince"));

        var again = run.Rows.Where(x => x.Note != null)
            .OrderByDescending(x => (DateOnly)x.Cells[last]!).ThenBy(x => (string)x.Cells[well]!, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return Card(FailedAgain, again, x => new TodayLineDto
        {
            WellId = x.WellId, Name = (string)x.Cells[well]!, What = Said(x.Cells[failed] as string, x.Cells[cause] as string),
            Detail = $"{Plural(Convert.ToInt64(x.Cells[since]), "day")} after the one before"
        }, from: from, to: today);
    }

    /// <summary>"Rods, corrosion"; either side alone when the other was not picked.</summary>
    private static string? Said(string? failed, string? cause)
    {
        if (failed.IsNullOrWhiteSpace())
        {
            return cause.IsNullOrWhiteSpace() ? null : cause;
        }

        return cause.IsNullOrWhiteSpace() ? failed : $"{failed}, {char.ToLowerInvariant(cause![0])}{cause[1..]}";
    }

    private static int Index(ReportRunner.Run run, string key)
    {
        for (var i = 0; i < run.Report.Columns.Count; i++)
        {
            if (run.Report.Columns[i].Key == key)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"The report {run.Report.Key} has no column {key}.");
    }
}
