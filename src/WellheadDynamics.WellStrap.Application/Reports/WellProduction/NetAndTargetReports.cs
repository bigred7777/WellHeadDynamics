using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;

namespace WellheadDynamics.WellStrap.Reports.WellProduction;

/// <summary>
/// Reports that set what a well made against its interests and its targets. Every figure comes from
/// <see cref="NetRules"/>, the same rule the well's Production tab uses, so the two cannot disagree.
/// </summary>
public abstract class NetReport : WellProductionReport
{
    public override string DataPermission => WellStrapPermissions.Production.Default;

    /// <summary>Every listed completion's interests by date, oldest first.</summary>
    protected static async Task<ILookup<Guid, InterestEntry>> InterestsAsync(ReportContext context)
    {
        var ids = context.World.Completions.Keys.ToList();
        return (await context.World.ListAsync<WellheadDynamics.WellStrap.Wells.CompletionInterest>(x => ids.Contains(x.CompletionId)))
            .OrderBy(x => x.EffectiveDate).ToLookup(x => x.CompletionId, x => new InterestEntry(x.EffectiveDate, x.ToInterests()));
    }

    /// <summary>A fraction as a percentage figure: 0.825 is 82.5.</summary>
    protected static decimal? Percent(decimal? fraction) => fraction * 100;

    protected static decimal? R(decimal? value) => NetRules.Round2(value);

    /// <summary>Says how many of the completions listed had an interest missing on a day that counts, when any had.</summary>
    protected static void NoteMissing(ReportContext context, IEnumerable<(CompletionInfo Completion, PeriodFigures Figures)> listed)
    {
        var missing = listed.GroupBy(x => x.Completion).Count(x => x.Any(p => p.Figures.DaysMissingInterest > 0));
        if (missing > 0)
        {
            context.Notes.Add(missing == 1
                ? "1 well has an interest missing. Its net figures are blank and are not in the net totals."
                : $"{missing} wells have an interest missing. Their net figures are blank and are not in the net totals.");
        }
    }

    protected static async Task<ILookup<Guid, ProductionTarget>> TargetsAsync(ReportContext context)
    {
        var ids = context.World.Completions.Keys.ToList();
        return (await context.World.ListAsync<ProductionTarget>(x => ids.Contains(x.CompletionId))).ToLookup(x => x.CompletionId);
    }
}

/// <summary>One line per well per month: what it made, and the operator's share of it.</summary>
public class NetProductionMonthlyReport : NetReport
{
    public override string Key => "net-production-monthly";
    public override string Title => "Net production, monthly";
    public override string Description => "Each well's gross and net oil, gas and water by month, with the interests each month ended on and the date they changed, if they did.";
    public override ReportDates Dates => ReportDates.MonthRange;

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("month", "Month", ColumnType.Month), new("well", "Well"), new("oil", "Oil (bbl)", ColumnType.Number, 2, Total: true),
        new("netOil", "Net oil (bbl)", ColumnType.Number, 2, Total: true), new("gas", "Gas (MCF)", ColumnType.Number, 2, Total: true),
        new("netGas", "Net gas (MCF)", ColumnType.Number, 2, Total: true), new("water", "Water (bbl)", ColumnType.Number, 2, Total: true),
        new("netWater", "Net water (bbl)", ColumnType.Number, 2, Total: true), new("wi", "Working int. %", ColumnType.Number, 4),
        new("nriOil", "Net oil int. %", ColumnType.Number, 4), new("nriGas", "Net gas int. %", ColumnType.Number, 4),
        new("interestChanged", "Interest changed", ColumnType.Date)
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var entries = await InterestsAsync(context);
        var months = (await AllocationsAsync(context)).GroupBy(x => (x.CompletionId, Month: ReportDatesRule.MonthStart(x.Date)))
            .Select(x => (
                x.Key.Month, Completion: context.World.Completions[x.Key.CompletionId],
                Changed: InterestRules.FirstChangeWithin(entries[x.Key.CompletionId], x.Min(d => d.Date), x.Max(d => d.Date)),
                Figures: NetRules.Period(x.OrderBy(d => d.Date).Select(d => new DayFigures(new Volumes(d.Oil, d.Water, d.Gas), null, InterestRules.On(entries[x.Key.CompletionId], d.Date))))))
            .ToList();
        NoteMissing(context, months.Select(x => (x.Completion, x.Figures)));
        return ByWell(months, x => x.Completion).ThenBy(x => x.Month).Select(x =>
        {
            var (month, interests) = (x.Figures, x.Figures.Known);
            return new ReportRow(
                new object?[]
                {
                    x.Month, Short(x.Completion), R(month.Gross.Oil ?? 0), NetRules.NetTotal(month.Net.Oil, interests.NetOil), R(month.Gross.Gas ?? 0),
                    NetRules.NetTotal(month.Net.Gas, interests.NetGas), R(month.Gross.Water ?? 0), NetRules.NetTotal(month.Net.Water, interests.Working),
                    Percent(interests.Working), Percent(interests.NetOil), Percent(interests.NetGas), x.Changed
                },
                WellId: x.Completion.Well.Id, Group: x.Completion.Well.Lease.Name);
        }).ToList();
    }
}

/// <summary>
/// What each well made against its target over a range, gross or net. A product is set against its
/// target over the days that had one, so both sides cover the same days; the two day counts say how
/// many days there were and how many of them had no target.
/// </summary>
public class ProductionAgainstTargetReport : NetReport
{
    public const string Gross = "gross";
    public const string Net = "net";

    public override string Key => "production-against-target";
    public override string Title => "Production against target";
    public override string Description => "What each well made against its target over a range, gross or net.";
    public override ReportDates Dates => ReportDates.Range;
    public override string OptionLabel => "Volumes";
    public override IReadOnlyList<(string Value, string Label)> Options { get; } = new[] { (Gross, "Gross"), (Net, "Net") };

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("well", "Well"), new("days", "Days", ColumnType.Integer), new("noTarget", "Days with no target", ColumnType.Integer),
        new("oil", "Oil (bbl)", ColumnType.Number, 2, Total: true), new("oilTarget", "Target", ColumnType.Number, 2, Total: true),
        new("oilDiff", "Difference", ColumnType.Number, 2, Total: true), new("oilPct", "%", ColumnType.Number, 1, PercentOf: ("oil", "oilTarget")),
        new("gas", "Gas (MCF)", ColumnType.Number, 2, Total: true), new("gasTarget", "Target", ColumnType.Number, 2, Total: true),
        new("gasDiff", "Difference", ColumnType.Number, 2, Total: true), new("gasPct", "%", ColumnType.Number, 1, PercentOf: ("gas", "gasTarget")),
        new("water", "Water (bbl)", ColumnType.Number, 2, Total: true), new("waterTarget", "Target", ColumnType.Number, 2, Total: true),
        new("waterPct", "%", ColumnType.Number, 1, PercentOf: ("water", "waterTarget")),
        new("interestChanged", "Interest changed", ColumnType.Date)
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var net = context.Option == Net;
        var targets = await TargetsAsync(context);
        var entries = await InterestsAsync(context);
        var wells = (await AllocationsAsync(context)).GroupBy(x => x.CompletionId)
            .Select(x => (Completion: context.World.Completions[x.Key], Days: x.ToList(), Targets: targets[x.Key].ToList()))
            // A well is listed when a target of its own covered a day it has production for.
            .Where(x => x.Days.Any(d => x.Targets.Any(t => t.Covers(d.Date))))
            .Select(x => (
                x.Completion,
                Changed: InterestRules.FirstChangeWithin(entries[x.Completion.Completion.Id], x.Days.Min(d => d.Date), x.Days.Max(d => d.Date)),
                Period: NetRules.Period(x.Days.OrderBy(d => d.Date).Select(d => new DayFigures(
                new Volumes(d.Oil, d.Water, d.Gas), NetRules.DayTarget(TargetReader.Covering(x.Targets, d.Date), d.IsProducing),
                InterestRules.On(entries[x.Completion.Completion.Id], d.Date))))))
            .ToList();
        if (net)
        {
            NoteMissing(context, wells.Select(x => (x.Completion, x.Period)));
        }

        return ByWell(wells, x => x.Completion).Select(x =>
        {
            var period = x.Period;
            var (made, target) = net ? (period.NetTargeted, period.NetTarget) : (period.Targeted, period.Target);
            var oil = NetRules.Against(made.Oil, target.Oil);
            var gas = NetRules.Against(made.Gas, target.Gas);
            var water = NetRules.Against(made.Water, target.Water);
            return new ReportRow(
                new object?[]
                {
                    Short(x.Completion), period.Days, period.DaysWithoutTarget, R(made.Oil), R(target.Oil), R(oil.Difference), oil.Percent, R(made.Gas), R(target.Gas),
                    R(gas.Difference), gas.Percent, R(made.Water), R(target.Water), water.Percent, x.Changed
                },
                WellId: x.Completion.Well.Id, Group: x.Completion.Well.Lease.Name);
        }).ToList();
    }
}

/// <summary>Every target in force on some day of the range.</summary>
public class TargetsReport : NetReport
{
    public override string Key => "targets";
    public override string Title => "Targets";
    public override string Description => "Every target in force in a range: from, to, oil, water, gas and comment.";
    public override ReportDates Dates => ReportDates.Range;

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("well", "Well"), new("from", "From", ColumnType.Date), new("to", "To", ColumnType.Date), new("oil", "Oil (bbl/day)", ColumnType.Number, 2),
        new("water", "Water (bbl/day)", ColumnType.Number, 2), new("gas", "Gas (MCF/day)", ColumnType.Number, 2), new("comment", "Comment")
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var rows = (await TargetsAsync(context)).SelectMany(x => x)
            .Where(x => x.From <= context.To && (x.To == null || x.To >= context.From))
            .Select(x => (Target: x, Completion: context.World.Completions[x.CompletionId]))
            // Where the well was on the first day of the range the target covers decides whether it is listed.
            .Where(x => context.Includes(x.Completion.Id, x.Target.From > context.From ? x.Target.From : context.From));
        return ByWell(rows, x => x.Completion).ThenBy(x => x.Target.From).Select(x => new ReportRow(
            new object?[] { Short(x.Completion), x.Target.From, x.Target.To, x.Target.Oil, x.Target.Water, x.Target.Gas, x.Target.Comment },
            WellId: x.Completion.Well.Id, Group: x.Completion.Well.Lease.Name)).ToList();
    }
}

/// <summary>Runs of days on which a well was producing and nothing had been said about what it should make.</summary>
public class MissingTargetsReport : NetReport
{
    public const string Targeted = "targeted";
    public const string All = "all";

    public override string Key => "missing-targets";
    public override string Title => "Missing targets";
    public override string Description => "Runs of days on which a producing well had no target.";
    public override ReportDates Dates => ReportDates.Range;
    public override string OptionLabel => "Wells";

    public override IReadOnlyList<(string Value, string Label)> Options { get; } =
        new[] { (Targeted, "Wells that have had a target"), (All, "Every producing well") };

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("well", "Well"), new("from", "From", ColumnType.Date), new("to", "To", ColumnType.Date), new("days", "Days", ColumnType.Integer, Total: true)
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var targets = await TargetsAsync(context);
        // A day that has not come is not missing a target yet.
        var last = context.To < context.Today ? context.To : context.Today;
        var runs = new List<(CompletionInfo Completion, DateOnly From, DateOnly To)>();
        foreach (var completion in context.Completions)
        {
            var own = targets[completion.Id].ToList();
            if (own.Count == 0 && context.Option != All)
            {
                continue;
            }

            DateOnly? start = null;
            for (var day = context.From; day <= last; day = day.AddDays(1))
            {
                var missing = context.Includes(completion.Id, day)
                              && completion.On(day) is { } assignment
                              && context.World.Statuses.TryGetValue(assignment.StatusId, out var status) && status.IsProducing
                              && !own.Any(x => x.Covers(day));
                if (missing)
                {
                    start ??= day;
                }
                else if (start != null)
                {
                    runs.Add((completion, start.Value, day.AddDays(-1)));
                    start = null;
                }
            }

            if (start != null)
            {
                runs.Add((completion, start.Value, last));
            }
        }

        return ByWell(runs, x => x.Completion).ThenBy(x => x.From).Select(x => new ReportRow(
            new object?[] { Short(x.Completion), x.From, x.To, x.To.DayNumber - x.From.DayNumber + 1 },
            WellId: x.Completion.Well.Id, Group: x.Completion.Well.Lease.Name)).ToList();
    }
}
