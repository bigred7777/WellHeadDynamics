using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using WellheadDynamics.WellStrap.JobCosts;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Timing;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Reports.Wells;

/// <summary>
/// Reports on failures. A failure is a well event, not a drilling job, with what failed or its cause
/// picked. An event with neither is something that happened to the well, and is not counted here.
/// </summary>
public abstract class FailuresReportBase : WellEventsReport
{
    public const string NotGiven = "(not given)";

    protected FailuresReportBase(TenantClock tenantClock)
    {
        TenantClock = tenantClock;
    }

    protected TenantClock TenantClock { get; }

    protected static bool IsFailure(WellEvent e) =>
        e.Category != WellEventCategory.Drilling && (e.WhatFailedId != null || e.FailureCauseId != null);

    /// <summary>The failures dated in the range, on wells that were on those days where the filters ask.</summary>
    protected static async Task<List<WellEvent>> FailuresAsync(ReportContext context)
    {
        var ids = context.World.Wells.Keys.ToList();
        var (from, to) = (context.From, context.To);
        return (await context.World.ListAsync<WellEvent>(x =>
                ids.Contains(x.WellId) && x.Date >= from && x.Date <= to && (x.WhatFailedId != null || x.FailureCauseId != null)))
            .Where(x => IsFailure(x) && Includes(context, x.WellId, x.Date))
            .ToList();
    }

    /// <summary>The event's own time down, in hours; to the tenant's now when the well is still down.</summary>
    protected decimal HoursDown(WellEvent e)
    {
        if (e.DownFrom == null)
        {
            return 0;
        }

        var moment = TenantClock.Now;
        return Math.Max(0, moment.Hours(e.DownFrom.Value, e.BackOn ?? moment.Now));
    }

    /// <summary>Hours as days to one decimal; nothing where there were none.</summary>
    protected static decimal? Days(decimal hours) => hours <= 0 ? null : Math.Round(hours / 24, 1);
}

/// <summary>What failed and why, counted over the range.</summary>
public class FailuresReport : FailuresReportBase
{
    private readonly IPermissionChecker _permissions;

    public FailuresReport(TenantClock tenantClock, IPermissionChecker permissions)
        : base(tenantClock)
    {
        _permissions = permissions;
    }

    public override string Key => "failures";
    public override string Title => "Failures";
    public override string Description => "What failed and why, counted over a range of dates.";
    public override string GroupLabel => "What failed";

    /// <summary>Its lines count several wells and name none. They are counted only from the wells the user may see.</summary>
    public override bool IsAggregate => true;

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("cause", "Cause"), new("failures", "Failures", ColumnType.Integer, Total: true),
        // Not added up: a well on two lines would be counted twice.
        new("wells", "Wells", ColumnType.Integer),
        new("daysDown", "Days down", ColumnType.Number, 1, Total: true), new("jobCost", "Job cost", ColumnType.Number, 2, Total: true)
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var failures = await FailuresAsync(context);

        // Money is for those who may see job costs. Without that, the column is there and empty.
        var costs = new Dictionary<Guid, decimal>();
        if (failures.Count > 0 && await _permissions.IsGrantedAsync(WellStrapPermissions.JobCosts.Default))
        {
            var eventIds = failures.Select(x => x.Id).ToList();
            costs = (await context.World.ListAsync<EventCost>(x => eventIds.Contains(x.WellEventId)))
                .GroupBy(x => x.WellEventId).ToDictionary(x => x.Key, x => JobCostTotals.Sum(x.Select(c => c.Amount)));
        }

        var lines = failures
            .GroupBy(x => (Failed: context.World.Name(x.WhatFailedId) ?? NotGiven, Cause: context.World.Name(x.FailureCauseId) ?? NotGiven))
            .Select(x => (
                x.Key.Failed, x.Key.Cause, Failures: x.Count(), Wells: x.Select(e => e.WellId).Distinct().Count(),
                Hours: x.Sum(HoursDown), Cost: x.Where(e => costs.ContainsKey(e.Id)).Select(e => costs[e.Id]).ToList()))
            .ToList();
        var ofGroup = lines.GroupBy(x => x.Failed).ToDictionary(x => x.Key, x => x.Sum(l => l.Failures));

        return lines
            // What fails most first; whatever was not said to have failed, last.
            .OrderBy(x => x.Failed == NotGiven).ThenByDescending(x => ofGroup[x.Failed]).ThenBy(x => x.Failed, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Cause == NotGiven).ThenByDescending(x => x.Failures).ThenBy(x => x.Cause, StringComparer.OrdinalIgnoreCase)
            .Select(x => new ReportRow(
                new object?[] { x.Cause, x.Failures, x.Wells, Days(x.Hours), x.Cost.Count == 0 ? null : JobCostTotals.Sum(x.Cost) },
                Group: x.Failed))
            .ToList();
    }
}

/// <summary>Which wells fail most often, and how soon after the time before.</summary>
public class FailureFrequencyReport : FailuresReportBase
{
    /// <summary>Two failures fewer than this many days apart are a well failing again.</summary>
    public const int AgainWithinDays = 90;

    public const string AgainNote = "Failed again within 90 days";

    public FailureFrequencyReport(TenantClock tenantClock)
        : base(tenantClock)
    {
    }

    public override string Key => "failure-frequency";
    public override string Title => "Failure frequency by well";
    public override string Description => "Which wells fail most often, and how soon after the time before.";

    /// <summary>Ranked across leases, so not grouped by lease; each line names its lease.</summary>
    public override string? GroupLabel => null;

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("well", "Well"), new("failures", "Failures", ColumnType.Integer, Total: true), new("perYear", "Per year", ColumnType.Number, 1),
        new("last", "Last failure", ColumnType.Date), new("whatFailed", "What failed"), new("cause", "Cause"),
        new("daysSince", "Days since the one before", ColumnType.Integer), new("daysDown", "Days down", ColumnType.Number, 1, Total: true)
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var inRange = (await FailuresAsync(context)).GroupBy(x => x.WellId).ToDictionary(x => x.Key, x => InOrder(x).ToList());
        if (inRange.Count == 0)
        {
            return Array.Empty<ReportRow>();
        }

        // The one before the last may be from before the range.
        var wellIds = inRange.Keys.ToList();
        var to = context.To;
        var earlier = (await context.World.ListAsync<WellEvent>(x =>
                wellIds.Contains(x.WellId) && x.Date <= to && (x.WhatFailedId != null || x.FailureCauseId != null)))
            .Where(IsFailure).ToLookup(x => x.WellId);

        var daysInRange = context.To.DayNumber - context.From.DayNumber + 1;
        var rows = new List<(WellInfo Well, int Failures, WellEvent Last, int? Since, decimal Hours)>();
        foreach (var (wellId, failures) in inRange)
        {
            var last = failures[^1];
            var history = InOrder(earlier[wellId]).ToList();
            var at = history.FindIndex(x => x.Id == last.Id);
            int? since = at > 0 ? last.Date.DayNumber - history[at - 1].Date.DayNumber : null;
            rows.Add((context.World.Wells[wellId], failures.Count, last, since, failures.Sum(HoursDown)));
        }

        return rows
            .OrderByDescending(x => x.Failures)
            .ThenBy(x => x.Well.Lease.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Well.Well.WellNumber, WellNumberOrder.Instance)
            .Select(x => new ReportRow(
                new object?[]
                {
                    $"{x.Well.Lease.Name} # {x.Well.Well.WellNumber}", x.Failures, Math.Round(x.Failures * 365m / daysInRange, 1), x.Last.Date,
                    context.World.Name(x.Last.WhatFailedId), context.World.Name(x.Last.FailureCauseId), x.Since, Days(x.Hours)
                },
                WellId: x.Well.Id, Note: x.Since < AgainWithinDays ? AgainNote : null))
            .ToList();
    }

    private static IOrderedEnumerable<WellEvent> InOrder(IEnumerable<WellEvent> events) =>
        events.OrderBy(x => x.Date).ThenBy(x => x.DownFrom).ThenBy(x => x.CreationTime).ThenBy(x => x.Id);
}
