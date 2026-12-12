using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Wells;
using WellheadDynamics.WellStrap.Timing;

namespace WellheadDynamics.WellStrap.Production;

[Authorize(WellStrapPermissions.Production.Default)]
public class ProductionAppService : WellStrapAppService, IProductionAppService
{
    /// <summary>How far back a well's months go.</summary>
    public const int MaxWellMonths = 36;

    private readonly IRepository<Battery, Guid> _batteries;
    private readonly IRepository<BatteryDailyProduction, Guid> _production;
    private readonly IRepository<BatteryAllocationDay, Guid> _batteryDays;
    private readonly IRepository<WellDailyAllocation, Guid> _wellDays;
    private readonly IRepository<Well, Guid> _wells;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IRepository<CompletionStatus, Guid> _statuses;
    private readonly EntryCompletions _completions;
    private readonly AllocationCalculator _calculator;
    private readonly IPermissionChecker _permissions;

    public ProductionAppService(
        IRepository<Battery, Guid> batteries,
        IRepository<BatteryDailyProduction, Guid> production,
        IRepository<BatteryAllocationDay, Guid> batteryDays,
        IRepository<WellDailyAllocation, Guid> wellDays,
        IRepository<Well, Guid> wells,
        IRepository<ListItem, Guid> items,
        IRepository<CompletionStatus, Guid> statuses,
        EntryCompletions completions,
        AllocationCalculator calculator,
        IPermissionChecker permissions)
    {
        _batteries = batteries;
        _production = production;
        _batteryDays = batteryDays;
        _wellDays = wellDays;
        _wells = wells;
        _items = items;
        _statuses = statuses;
        _completions = completions;
        _calculator = calculator;
        _permissions = permissions;
    }

    private DateOnly Today => TenantClock.Today;

    public async Task<ProductionMonthDto> GetMonthAsync(GetMonthInput input)
    {
        var (from, to) = Range(input.Month);
        var figures = (await _production.GetListAsync(x => x.Date >= from && x.Date <= to)).ToLookup(x => x.BatteryId);
        var days = (await _batteryDays.GetListAsync(x => x.Date >= from && x.Date <= to)).ToLookup(x => x.BatteryId);

        // Active batteries, and any other that made something in the month.
        var visible = await Scope.VisibleBatteryIdsAsync();
        var batteries = (await _batteries.GetListAsync())
            .Where(x => (x.IsActive || figures.Contains(x.Id)) && (visible == null || visible.Contains(x.Id))).ToList();
        var routes = await RouteNamesAsync(batteries);
        var rows = batteries.Select(battery => new BatteryMonthSummaryDto
        {
            Id = battery.Id,
            Name = battery.Name,
            RouteId = battery.RouteId,
            RouteName = battery.RouteId == null ? null : routes.GetValueOrDefault(battery.RouteId.Value),
            Wells = days[battery.Id].OrderByDescending(x => x.Date).FirstOrDefault()?.Participants ?? 0,
            Oil = figures[battery.Id].Sum(x => x.Oil),
            Water = figures[battery.Id].Sum(x => x.Water),
            Gas = figures[battery.Id].Sum(x => x.Gas),
            DaysGauged = figures[battery.Id].Count(),
            DaysNotAllocated = days[battery.Id].Count(x => !IsAllocated(x))
        });
        return new ProductionMonthDto
        {
            Month = input.Month,
            Days = DaysSoFar(from, to),
            Batteries = rows
                .OrderBy(x => x.RouteName == null).ThenBy(x => x.RouteName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Name, NaturalOrder.Instance).ToList()
        };
    }

    public async Task<BatteryMonthDto> GetBatteryMonthAsync(Guid id, GetMonthInput input)
    {
        var battery = await Scope.BatteryAsync(id);
        var (from, to) = Range(input.Month);
        return await BuildBatteryMonthAsync(battery, input.Month, from, to);
    }

    [Authorize(WellStrapPermissions.Wells.Default)]
    public async Task<WellProductionDto> GetForWellAsync(Guid id)
    {
        await Scope.WellAsync(id);
        var completions = await _completions.OfWellAsync(id);
        var names = await _completions.NamesAsync(completions);
        var ids = completions.Select(x => x.Id).ToList();
        var order = completions.ToDictionary(x => x.Id, x => x.Number);
        var since = new DateOnly(Today.Year, Today.Month, 1).AddMonths(1 - MaxWellMonths);
        var rows = await _wellDays.GetListAsync(x => ids.Contains(x.CompletionId) && x.Date >= since);
        var batteries = await BatteryNamesAsync(rows.Select(x => x.BatteryId));

        var interests = await InterestReader.ForAsync(ids);
        var targets = await TargetReader.OfCompletionsAsync(ids);
        return new WellProductionDto
        {
            Completions = completions.OrderBy(x => x.Number)
                .Select(x => CompletionOf(x.Id, names[x.Id], interests[x.Id], targets[x.Id].Any(), since, Today)).ToList(),
            Months = rows
                .GroupBy(x => (Month: MonthOf(x.Date), x.CompletionId))
                .OrderByDescending(x => x.Key.Month, StringComparer.Ordinal).ThenBy(x => order[x.Key.CompletionId])
                .Select(x => WithNet(new WellMonthDto
                {
                    Month = x.Key.Month,
                    CompletionId = x.Key.CompletionId,
                    BatteryNames = x.OrderBy(r => r.Date).Select(r => batteries.GetValueOrDefault(r.BatteryId) ?? "").Distinct().ToList(),
                    Oil = x.Sum(r => r.Oil ?? 0),
                    Water = x.Sum(r => r.Water ?? 0),
                    Gas = x.Sum(r => r.Gas ?? 0),
                    Days = x.Count(),
                    DaysAllocated = x.Count(r => r.Oil != null && r.Water != null && r.Gas != null),
                    DaysProducing = x.Count(r => r.IsProducing)
                }, x, interests[x.Key.CompletionId].ToList(), targets[x.Key.CompletionId])).ToList()
        };
    }

    [Authorize(WellStrapPermissions.Wells.Default)]
    public async Task<WellHistoryDto> GetWellHistoryAsync(Guid id, GetWellHistoryInput input)
    {
        await Scope.WellAsync(id);
        var completions = await _completions.OfWellAsync(id);
        var names = await _completions.NamesAsync(completions);
        var ids = completions.Select(x => x.Id).ToList();
        var order = completions.ToDictionary(x => x.Id, x => x.Number);
        var interests = await InterestReader.ForAsync(ids);
        var targets = await TargetReader.OfCompletionsAsync(ids);

        var monthly = input.Range is WellHistoryRange.Years3 or WellHistoryRange.All;
        var thisMonth = new DateOnly(Today.Year, Today.Month, 1);
        DateOnly from;
        List<WellDailyAllocation> rows;
        if (input.Range == WellHistoryRange.All)
        {
            rows = await _wellDays.GetListAsync(x => ids.Contains(x.CompletionId));
            from = rows.Count == 0 ? thisMonth : FirstOfMonth(rows.Min(x => x.Date));
        }
        else
        {
            from = input.Range switch
            {
                WellHistoryRange.Days90 => Today.AddDays(-89),
                WellHistoryRange.Year1 => Today.AddYears(-1).AddDays(1),
                _ => thisMonth.AddMonths(-35)
            };
            rows = await _wellDays.GetListAsync(x => ids.Contains(x.CompletionId) && x.Date >= from);
        }

        var points = monthly
            ? rows.GroupBy(x => (Month: FirstOfMonth(x.Date), x.CompletionId))
                .Select(x => MonthPoint(x.Key.Month, x.Key.CompletionId, x.Select(r => WithNet(Volumes(r), InterestRules.On(interests[x.Key.CompletionId], r.Date))).ToList()))
            : rows.Select(x => DayPoint(WithNet(Volumes(x), InterestRules.On(interests[x.CompletionId], x.Date))));

        return new WellHistoryDto
        {
            Range = input.Range,
            Monthly = monthly,
            From = from,
            To = Today,
            Completions = completions.OrderBy(x => x.Number)
                .Select(x => CompletionOf(x.Id, names[x.Id], interests[x.Id], targets[x.Id].Any(), from, Today)).ToList(),
            Points = points.OrderBy(x => x.Date).ThenBy(x => order[x.CompletionId]).ToList(),
            Targets = completions.OrderBy(x => x.Number)
                .SelectMany(x => targets[x.Id].Where(t => t.From <= Today && (t.To == null || t.To >= from)).OrderBy(t => t.From))
                .Select(x => new TargetDto
                {
                    Id = x.Id, CompletionId = x.CompletionId, CompletionName = names[x.CompletionId], From = x.From, To = x.To,
                    Oil = x.Figures.Oil, Water = x.Figures.Water, Gas = x.Figures.Gas, Comment = x.Comment
                }).ToList()
        };
    }

    private static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static WellHistoryPointDto DayPoint(WellVolumesDto x) => new()
    {
        Date = x.Date, CompletionId = x.CompletionId, Oil = x.Oil, Water = x.Water, Gas = x.Gas,
        NetOil = x.NetOil, NetWater = x.NetWater, NetGas = x.NetGas,
        OilDays = x.Oil == null ? 0 : 1, WaterDays = x.Water == null ? 0 : 1, GasDays = x.Gas == null ? 0 : 1, Days = 1
    };

    /// <summary>A month as a rate: what was allocated over the days it was allocated on. A product allocated on no day has no figure.</summary>
    private static WellHistoryPointDto MonthPoint(DateOnly month, Guid completionId, IReadOnlyCollection<WellVolumesDto> days)
    {
        static decimal? Rate(IEnumerable<decimal?> values, int over) => over == 0 ? null : NetRules.Round2(values.Sum(x => x ?? 0) / over);

        var (oil, water, gas) = (days.Count(x => x.Oil != null), days.Count(x => x.Water != null), days.Count(x => x.Gas != null));
        return new WellHistoryPointDto
        {
            Date = month, CompletionId = completionId, Days = days.Count, OilDays = oil, WaterDays = water, GasDays = gas,
            Oil = Rate(days.Select(x => x.Oil), oil), Water = Rate(days.Select(x => x.Water), water), Gas = Rate(days.Select(x => x.Gas), gas),
            NetOil = days.Any(x => x.NetOil != null) ? Rate(days.Select(x => x.NetOil), oil) : null,
            NetWater = days.Any(x => x.NetWater != null) ? Rate(days.Select(x => x.NetWater), water) : null,
            NetGas = days.Any(x => x.NetGas != null) ? Rate(days.Select(x => x.NetGas), gas) : null
        };
    }

    private TargetReader TargetReader => LazyServiceProvider.LazyGetRequiredService<TargetReader>();

    private InterestReader InterestReader => LazyServiceProvider.LazyGetRequiredService<InterestReader>();

    /// <summary>
    /// A completion as the production views head it: its interests in force today, which of them are
    /// missing, and the date of the latest change of interest within the days shown, if there was one.
    /// </summary>
    private static WellProductionCompletionDto CompletionOf(
        Guid id, string name, IEnumerable<InterestEntry> entries, bool hasTargets, DateOnly from, DateOnly to)
    {
        var list = entries.ToList();
        var now = InterestRules.On(list, to);
        var changes = list.Where(x => x.From > from && x.From <= to).Select(x => x.From).ToList();
        return new WellProductionCompletionDto
        {
            CompletionId = id, Name = name, WorkingInterest = now.Working, NetOilInterest = now.NetOil, NetGasInterest = now.NetGas,
            MissingInterests = NetRules.MissingInterests(now), HasTargets = hasTargets, InterestChangedOn = changes.Count == 0 ? null : changes.Max()
        };
    }

    /// <summary>A day's net volumes, from the one rule every screen and report uses.</summary>
    private static T WithNet<T>(T dto, Interests interests)
        where T : WellVolumesDto
    {
        var net = NetRules.Net(new Volumes(dto.Oil, dto.Water, dto.Gas), interests);
        (dto.NetOil, dto.NetWater, dto.NetGas) = (net.Oil, net.Water, net.Gas);
        return dto;
    }

    /// <summary>A month's net volumes and its oil against target, from the same rule as the reports.</summary>
    private static WellMonthDto WithNet(
        WellMonthDto dto, IEnumerable<WellDailyAllocation> days, IReadOnlyCollection<InterestEntry> entries, IEnumerable<ProductionTarget> targets)
    {
        // In date order, so that the interests the month is said to have are those it ended on.
        var period = NetRules.Period(days.OrderBy(x => x.Date).Select(x => new DayFigures(
            new Volumes(x.Oil, x.Water, x.Gas), NetRules.DayTarget(TargetReader.Covering(targets, x.Date), x.IsProducing), InterestRules.On(entries, x.Date))));
        var interests = period.Known;
        (dto.NetOil, dto.NetWater, dto.NetGas) = (
            NetRules.NetTotal(period.Net.Oil, interests.NetOil), NetRules.NetTotal(period.Net.Water, interests.Working), NetRules.NetTotal(period.Net.Gas, interests.NetGas));
        dto.OilTarget = NetRules.Round2(period.Target.Oil);
        dto.NetOilTarget = NetRules.Round2(period.NetTarget.Oil);
        var (difference, percent) = NetRules.Against(period.Targeted.Oil, period.Target.Oil);
        (dto.OilDifference, dto.OilPercent) = (NetRules.Round2(difference), percent);
        (difference, percent) = NetRules.Against(period.NetTargeted.Oil, period.NetTarget.Oil);
        (dto.NetOilDifference, dto.NetOilPercent) = (NetRules.Round2(difference), percent);
        dto.DaysWithoutTarget = period.DaysWithoutTarget;
        return dto;
    }

    [Authorize(WellStrapPermissions.Wells.Default)]
    public async Task<ListResultDto<WellDayDto>> GetWellMonthAsync(Guid id, GetMonthInput input)
    {
        await Scope.WellAsync(id);
        var (from, to) = Range(input.Month);
        var completions = await _completions.OfWellAsync(id);
        var ids = completions.Select(x => x.Id).ToList();
        var order = completions.ToDictionary(x => x.Id, x => x.Number);
        var rows = await _wellDays.GetListAsync(x => ids.Contains(x.CompletionId) && x.Date >= from && x.Date <= to);
        var batteryIds = rows.Select(x => x.BatteryId).Distinct().ToList();
        var batteries = await BatteryNamesAsync(batteryIds);
        var days = (await _batteryDays.GetListAsync(x => batteryIds.Contains(x.BatteryId) && x.Date >= from && x.Date <= to))
            .ToDictionary(x => (x.BatteryId, x.Date));
        var interests = await InterestReader.ForAsync(ids);

        return new ListResultDto<WellDayDto>(rows
            .OrderByDescending(x => x.Date).ThenBy(x => order[x.CompletionId])
            .Select(x =>
            {
                days.TryGetValue((x.BatteryId, x.Date), out var day);
                return WithNet(new WellDayDto
                {
                    Date = x.Date,
                    CompletionId = x.CompletionId,
                    Oil = x.Oil,
                    Water = x.Water,
                    Gas = x.Gas,
                    BatteryId = x.BatteryId,
                    BatteryName = batteries.GetValueOrDefault(x.BatteryId) ?? "",
                    OilShare = x.OilShare,
                    OilStatus = day?.OilStatus ?? AllocationStatus.NotGauged,
                    WaterStatus = day?.WaterStatus ?? AllocationStatus.NotGauged,
                    GasStatus = day?.GasStatus ?? AllocationStatus.NotGauged,
                    TestDate = x.TestDate,
                    TestOilRate = x.TestOilRate,
                    TestWaterRate = x.TestWaterRate,
                    TestGasRate = x.TestGasRate,
                    IsProducing = x.IsProducing,
                    HoursDown = x.HoursDown
                }, InterestRules.On(interests[x.CompletionId], x.Date));
            }).ToList());
    }

    [Authorize(WellStrapPermissions.Gauging.Close)]
    public async Task<BatteryMonthDto> RecalculateAsync(Guid id, RecalculateInput input)
    {
        var battery = await Scope.BatteryAsync(id);
        var (from, to) = Range(input.Month);
        await _calculator.DaysChangedAsync(id, from, to, input.IncludeClosed);
        return await BuildBatteryMonthAsync(battery, input.Month, from, to);
    }

    private async Task<BatteryMonthDto> BuildBatteryMonthAsync(Battery battery, string month, DateOnly from, DateOnly to)
    {
        var id = battery.Id;
        var figures = (await _production.GetListAsync(x => x.BatteryId == id && x.Date >= from && x.Date <= to)).OrderBy(x => x.Date).ToList();
        var days = (await _batteryDays.GetListAsync(x => x.BatteryId == id && x.Date >= from && x.Date <= to)).ToDictionary(x => x.Date);
        var rows = await _wellDays.GetListAsync(x => x.BatteryId == id && x.Date >= from && x.Date <= to);

        // The month is the battery's, so every well on it is listed; only those the user can open are linked.
        var openable = await Scope.VisibleWellIdsAsync();

        // A completion deleted since still has the rows of its closed days; it is named as what it is.
        var completions = (await _completions.ByIdsAsync(rows.Select(x => x.CompletionId).Distinct().ToList())).ToDictionary(x => x.Id);
        var names = await _completions.NamesAsync(completions.Values);
        var statuses = (await _statuses.GetListAsync()).ToDictionary(x => x.Id, x => x.Name);

        static decimal? TotalOf(AllocationStatus status, decimal total) => status == AllocationStatus.Allocated && total != 0 ? total : null;

        return new BatteryMonthDto
        {
            BatteryId = id,
            BatteryName = battery.Name,
            RouteName = battery.RouteId == null ? null : (await _items.FindAsync(battery.RouteId.Value))?.Name,
            Month = month,
            Days = DaysSoFar(from, to),
            ClosedThrough = battery.ClosedThrough,
            CanRecalculate = await _permissions.IsGrantedAsync(WellStrapPermissions.Gauging.Close),
            BatteryDays = figures.Select(x =>
            {
                days.TryGetValue(x.Date, out var day);
                return new BatteryDayDto
                {
                    Date = x.Date,
                    Oil = x.Oil,
                    Water = x.Water,
                    Gas = x.Gas,
                    OilStatus = day?.OilStatus ?? AllocationStatus.NotGauged,
                    WaterStatus = day?.WaterStatus ?? AllocationStatus.NotGauged,
                    GasStatus = day?.GasStatus ?? AllocationStatus.NotGauged,
                    Participants = day?.Participants ?? 0,
                    Producing = day?.Producing ?? 0,
                    LackingTest = day?.LackingTest ?? 0,
                    OilTestTotal = day == null ? null : TotalOf(day.OilStatus, day.OilTestTotal),
                    WaterTestTotal = day == null ? null : TotalOf(day.WaterStatus, day.WaterTestTotal),
                    GasTestTotal = day == null ? null : TotalOf(day.GasStatus, day.GasTestTotal)
                };
            }).ToList(),
            Wells = rows
                .GroupBy(x => x.CompletionId)
                .Select(x =>
                {
                    completions.TryGetValue(x.Key, out var completion);
                    var last = x.OrderByDescending(r => r.Date).First();
                    var statusId = completion == null ? null : EntryDay.AssignmentOn(completion, last.Date)?.StatusId;
                    return new BatteryMonthWellDto
                    {
                        CompletionId = x.Key,
                        WellId = completion != null && (openable == null || openable.Contains(completion.WellId)) ? completion.WellId : null,
                        Name = completion == null ? "(deleted well)" : names[x.Key],
                        StatusName = statusId == null ? null : statuses.GetValueOrDefault(statusId.Value),
                        IsProducing = last.IsProducing,
                        TestDate = last.TestDate,
                        TestOilRate = last.TestOilRate,
                        TestWaterRate = last.TestWaterRate,
                        TestGasRate = last.TestGasRate,
                        OilShare = last.OilShare,
                        Days = x.OrderBy(r => r.Date).Select(Volumes).ToList()
                    };
                })
                .OrderBy(x => x.Name, NaturalOrder.Instance).ToList()
        };
    }

    private static WellVolumesDto Volumes(WellDailyAllocation x) =>
        new() { Date = x.Date, CompletionId = x.CompletionId, Oil = x.Oil, Water = x.Water, Gas = x.Gas, HoursDown = x.HoursDown };

    private static bool IsAllocated(BatteryAllocationDay day) =>
        day.OilStatus == AllocationStatus.Allocated && day.WaterStatus == AllocationStatus.Allocated && day.GasStatus == AllocationStatus.Allocated;

    private static string MonthOf(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>The first and last day of a month written as 2026-12.</summary>
    private static (DateOnly From, DateOnly To) Range(string month)
    {
        if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Production.InvalidMonth);
        }

        return (from, from.AddMonths(1).AddDays(-1));
    }

    /// <summary>How many of the month's days have come.</summary>
    private int DaysSoFar(DateOnly from, DateOnly to)
    {
        var last = to < Today ? to : Today;
        return last < from ? 0 : last.DayNumber - from.DayNumber + 1;
    }

    private async Task<Dictionary<Guid, string>> RouteNamesAsync(IEnumerable<Battery> batteries)
    {
        var ids = batteries.Select(x => x.RouteId).Where(x => x != null).Distinct().ToList();
        return (await _items.GetListAsync(x => ids.Contains(x.Id))).ToDictionary(x => x.Id, x => x.Name);
    }

    private async Task<Dictionary<Guid, string>> BatteryNamesAsync(IEnumerable<Guid> batteryIds)
    {
        var ids = batteryIds.Distinct().ToList();
        return (await _batteries.GetListAsync(x => ids.Contains(x.Id))).ToDictionary(x => x.Id, x => x.Name);
    }
}
