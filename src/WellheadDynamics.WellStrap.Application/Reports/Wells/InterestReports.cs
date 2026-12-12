using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WellheadDynamics.WellStrap.Partners;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;

namespace WellheadDynamics.WellStrap.Reports.Wells;

/// <summary>Each completion's interests and status as they stood on a day, and how many partners its well has.</summary>
public class InterestsReport : Report
{
    public override string Key => "interests";
    public override ReportGroup Group => ReportGroup.Wells;
    public override string Title => "Interests";
    public override string Description => "Each well's working, net oil and net gas interest as of a date, since when, and how many partners it has.";
    public override string DataPermission => WellStrapPermissions.Wells.Default;
    public override ReportDates Dates => ReportDates.AsOf;
    public override string GroupLabel => "Lease";

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("well", "Well"), new("status", "Status"), new("wi", "Working int. %", ColumnType.Number, 4), new("nriOil", "Net oil int. %", ColumnType.Number, 4),
        new("nriGas", "Net gas int. %", ColumnType.Number, 4), new("since", "Since", ColumnType.Date), new("partners", "Partners", ColumnType.Integer)
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var day = context.To;
        var wellIds = context.WellIds.ToList();
        var partners = (await context.World.ListAsync<WellPartner>(x => wellIds.Contains(x.WellId))).ToLookup(x => x.WellId);
        var ids = context.World.Completions.Keys.ToList();
        var entries = (await context.World.ListAsync<WellheadDynamics.WellStrap.Wells.CompletionInterest>(x => ids.Contains(x.CompletionId)))
            .ToLookup(x => x.CompletionId, x => new InterestEntry(x.EffectiveDate, x.ToInterests()));
        return context.Completions.Where(x => context.Includes(x.Id, day)).Select(x =>
        {
            // The interests and the status are both the day's, so the line reads as the well stood then.
            var inForce = InterestRules.InForce(entries[x.Id], day);
            var interests = inForce?.Interests ?? InterestRules.None;
            var status = x.On(day) is { } then && context.World.Statuses.TryGetValue(then.StatusId, out var found) ? found.Name : null;
            return new ReportRow(
                new object?[]
                {
                    x.OnlyOne ? x.Well.Well.WellNumber : $"{x.Well.Well.WellNumber} · {x.Label}", status, interests.Working * 100,
                    interests.NetOil * 100, interests.NetGas * 100, inForce?.From, partners[x.Well.Id].Count()
                },
                WellId: x.Well.Id, Group: x.Well.Lease.Name);
        }).ToList();
    }
}

/// <summary>Who is in each well, with the working interest entered for each.</summary>
public class PartnersByWellReport : Report
{
    public override string Key => "partners-by-well";
    public override ReportGroup Group => ReportGroup.Wells;
    public override string Title => "Partners by well";
    public override string Description => "Each well's partners with their working interest and comment.";
    public override string DataPermission => WellStrapPermissions.Wells.Default;
    public override ReportDates Dates => ReportDates.None;
    public override string GroupLabel => "Lease";

    public override IReadOnlyList<ReportColumn> Columns { get; } = new ReportColumn[]
    {
        new("well", "Well"), new("partner", "Partner"), new("wi", "Working int. %", ColumnType.Number, 4), new("comment", "Comment")
    };

    public override async Task<IReadOnlyList<ReportRow>> RunAsync(ReportContext context)
    {
        var wellIds = context.WellIds.ToList();
        var rows = await context.World.ListAsync<WellPartner>(x => wellIds.Contains(x.WellId));
        var names = (await context.World.AllAsync<Partner>()).ToDictionary(x => x.Id, x => x.Name);
        var byWell = rows.ToLookup(x => x.WellId);
        return context.Wells.SelectMany(well => byWell[well.Id]
                .OrderByDescending(x => x.WorkingInterest ?? -1).ThenBy(x => names.GetValueOrDefault(x.PartnerId), StringComparer.OrdinalIgnoreCase)
                .Select(x => new ReportRow(
                    new object?[] { well.Well.WellNumber, names.GetValueOrDefault(x.PartnerId), x.WorkingInterest * 100, x.Comment },
                    WellId: well.Id, Group: well.Lease.Name)))
            .ToList();
    }
}
