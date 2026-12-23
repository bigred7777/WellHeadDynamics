using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Timing;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Wells;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Reports;

/// <summary>
/// Runs a report: finds it, checks the caller may run it, settles its dates, narrows the world to what
/// the caller can see and asked for, and arranges the rows. Every report goes through here, for the
/// screen and for the workbook alike.
/// </summary>
public class ReportRunner : ITransientDependency
{
    public const string WellRequired = "WellStrap:Reports:WellRequired";
    public const string RecordRequired = "WellStrap:Reports:RecordRequired";
    public const string UnknownOption = "WellStrap:Reports:UnknownOption";

    private static readonly (ReportFilterSet Filter, string Name)[] FilterNames =
    {
        (ReportFilterSet.Operator, "operator"), (ReportFilterSet.Lease, "lease"), (ReportFilterSet.Battery, "battery"),
        (ReportFilterSet.Route, "route"), (ReportFilterSet.Foreman, "foreman"), (ReportFilterSet.Superintendent, "superintendent")
    };

    private readonly IEnumerable<Report> _reports;
    private readonly IPermissionChecker _permissions;
    private readonly AccessScope _scope;
    private readonly ReportWorld _world;
    private readonly TenantClock _tenantClock;
    private readonly IEntityChangeTrackingProvider _tracking;

    public ReportRunner(IEnumerable<Report> reports, IPermissionChecker permissions, AccessScope scope, ReportWorld world, TenantClock tenantClock,
        IEntityChangeTrackingProvider tracking)
    {
        _reports = reports;
        _permissions = permissions;
        _scope = scope;
        _world = world;
        _tenantClock = tenantClock;
        _tracking = tracking;
    }

    public static ReportInfoDto Describe(Report report) => new()
    {
        Key = report.Key,
        Group = report.Group,
        Title = report.Title,
        Description = report.Description,
        Dates = report.Dates,
        Filters = FilterNames.Where(x => report.Filters.HasFlag(x.Filter)).Select(x => x.Name).ToList(),
        NeedsWell = report.NeedsWell,
        NeedsRecord = report.NeedsRecord,
        OptionLabel = report.OptionLabel,
        GroupLabel = report.GroupLabel,
        Options = report.Options.Select(x => new ReportOptionDto { Value = x.Value, Label = x.Label, Dates = report.DatesFor(x.Value) }).ToList(),
        Columns = report.Columns.Select(x => new ReportColumnDto { Key = x.Key, Label = x.Label, Type = x.Type, Decimals = x.Decimals, Total = x.Total }).ToList()
    };

    /// <summary>The reports the caller may run, in the order they are listed: by group, then title.</summary>
    public async Task<List<Report>> AllowedAsync()
    {
        if (!await _permissions.IsGrantedAsync(WellStrapPermissions.Reports))
        {
            return new List<Report>();
        }

        var allowed = new List<Report>();
        foreach (var report in _reports.OrderBy(x => x.Group).ThenBy(x => x.Title, StringComparer.OrdinalIgnoreCase))
        {
            if (await _permissions.IsGrantedAsync(report.DataPermission))
            {
                allowed.Add(report);
            }
        }

        return allowed;
    }

    /// <summary>What a filter's value is called when the thing it names is gone.</summary>
    public const string NotFound = ": not found";

    /// <summary>The report of that key, whether or not the caller may run it; null when there is none.</summary>
    public Report? Find(string key) => _reports.FirstOrDefault(x => x.Key == key);

    /// <summary>Runs the report and shows at most <paramref name="cap"/> rows of it. Totals are of every row.</summary>
    public async Task<ReportResultDto> RunAsync(RunReportDto input, int cap)
    {
        var run = await RowsAsync(input);
        var moment = await _tenantClock.NowAsync();
        var result = new ReportResultDto
        {
            Info = Describe(run.Report), RanAt = moment.Utc, Zone = moment.ZoneName,
            RanAtText = $"{moment.Now.ToString("MMM d, yyyy h:mm tt", System.Globalization.CultureInfo.InvariantCulture)} {moment.ShortName}",
            FiltersText = run.FiltersText, Dates = run.Dates,
            From = run.Dates == ReportDates.None ? null : run.From, To = run.Dates == ReportDates.None ? null : run.To,
            Sheet = run.Sheet, Notes = run.Notes?.ToList() ?? new List<string>()
        };
        result.Info.GroupLabel = run.GroupLabel ?? result.Info.GroupLabel;
        ReportTable.Fill(result, run.Report.Columns, run.Rows, cap);
        return result;
    }

    /// <summary>A report's rows as it gave them, each still naming the well or battery it is about.</summary>
    public record Run(Report Report, IReadOnlyList<ReportRow> Rows, string FiltersText, ReportDates Dates, DateOnly From, DateOnly To, ReportSheetDto? Sheet = null, string? GroupLabel = null,
        IReadOnlyList<string>? Notes = null);

    /// <summary>Checks the caller and the request, and has the report list its rows.</summary>
    /// <param name="asReport">
    /// False when the rows are for the Today page, which shows a count and a few lines of them to
    /// anyone who may see the data, whether or not they may run reports.
    /// </param>
    public async Task<Run> RowsAsync(RunReportDto input, bool asReport = true)
    {
        var report = _reports.FirstOrDefault(x => x.Key == input.Key) ?? throw new EntityNotFoundException(typeof(Report), input.Key);
        foreach (var permission in asReport ? new[] { WellStrapPermissions.Reports, report.DataPermission } : new[] { report.DataPermission })
        {
            if (!await _permissions.IsGrantedAsync(permission))
            {
                throw new AbpAuthorizationException(code: AbpAuthorizationErrorCodes.GivenPolicyHasNotGrantedWithPolicyName).WithData("PolicyName", permission);
            }
        }

        var option = input.Option.IsNullOrWhiteSpace() ? report.Options.Select(x => x.Value).FirstOrDefault() : input.Option;
        if (option != null && report.Options.All(x => x.Value != option))
        {
            throw new BusinessException(UnknownOption);
        }

        var today = _tenantClock.Today;
        var dates = report.DatesFor(option);
        var (from, to) = ReportDatesRule.Resolve(dates, input.From, input.To, today);

        await _world.LoadAsync(await _scope.VisibleWellIdsAsync(), await _scope.VisibleBatteryIdsAsync());

        // Only the filters the report takes count; a value sent for another is as if it were not sent.
        var filters = new RunReportDto
        {
            Key = report.Key,
            OperatorId = report.Filters.HasFlag(ReportFilterSet.Operator) ? input.OperatorId : null,
            LeaseId = report.Filters.HasFlag(ReportFilterSet.Lease) ? input.LeaseId : null,
            BatteryId = report.Filters.HasFlag(ReportFilterSet.Battery) ? input.BatteryId : null,
            RouteId = report.Filters.HasFlag(ReportFilterSet.Route) ? input.RouteId : null,
            ForemanId = report.Filters.HasFlag(ReportFilterSet.Foreman) ? input.ForemanId : null,
            SuperintendentId = report.Filters.HasFlag(ReportFilterSet.Superintendent) ? input.SuperintendentId : null,
            WellId = report.NeedsWell ? input.WellId : null,
            RecordId = report.NeedsRecord != null ? input.RecordId : null
        };

        if (report.NeedsWell)
        {
            if (filters.WellId == null)
            {
                throw new BusinessException(WellRequired);
            }

            // Outside the caller's access is the same as not there at all.
            if (!_world.Wells.ContainsKey(filters.WellId.Value))
            {
                throw new EntityNotFoundException(typeof(Well), filters.WellId);
            }

            if (report.NeedsRecord != null && filters.RecordId == null)
            {
                throw new BusinessException(RecordRequired);
            }
        }

        var context = new ReportContext(_world, filters, from, to, today, option);

        // A report changes nothing, so nothing it reads is put under watch for changes: not what it
        // reads itself, and not what the readers it calls read for it.
        IReadOnlyList<ReportRow> rows;
        using (_tracking.Change(false))
        {
            rows = await report.RunAsync(context);
        }

        return new Run(report, rows, Words(report, filters, dates, from, to, option, context.About), dates, from, to, context.Sheet, context.GroupLabel, context.Notes);
    }

    private string Words(Report report, RunReportDto filters, ReportDates dates, DateOnly from, DateOnly to, string? option, string? about)
    {
        var parts = new List<string?> { ReportDatesRule.Describe(dates, from, to) };
        if (filters.WellId != null)
        {
            parts.Add(_world.Wells[filters.WellId.Value].Name);
            parts.Add(about);
        }

        void Add(string label, Guid? id, bool known = true)
        {
            if (id != null)
            {
                parts.Add((known ? _world.Name(id) : null) is { } name ? $"{label}: {name}" : $"{label}{NotFound}");
            }
        }

        // An id sent by hand for something outside a limited user's wells and batteries is not named back to them.
        var all = !_world.Limited;
        Add("Operator", filters.OperatorId, all || _world.Wells.Values.Any(x => x.Lease.OperatorId == filters.OperatorId)
                                            || _world.Batteries.Values.Any(x => x.OperatorId == filters.OperatorId));
        Add("Lease", filters.LeaseId, all || _world.Wells.Values.Any(x => x.Lease.Id == filters.LeaseId));
        Add("Battery", filters.BatteryId, all || _world.Batteries.ContainsKey(filters.BatteryId ?? Guid.Empty));
        Add("Route", filters.RouteId);
        Add("Foreman", filters.ForemanId);
        Add("Superintendent", filters.SuperintendentId);
        if (option != null && report.Options.Count > 1)
        {
            parts.Add(report.Options.First(x => x.Value == option).Label);
        }

        return string.Join(" · ", parts.Where(x => !x.IsNullOrWhiteSpace()));
    }
}
