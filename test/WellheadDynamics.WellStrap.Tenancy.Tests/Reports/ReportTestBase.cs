using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Tenancy.Access;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Tenancy.Reports;

public abstract class ReportTestBase : AccessTestBase
{
    protected IReportsAppService Reports => GetRequiredService<IReportsAppService>();

    protected Task<ReportResultDto> RunAsync(string key, Action<RunReportDto>? set = null)
    {
        var input = new RunReportDto { Key = key };
        set?.Invoke(input);
        return Reports.RunAsync(input);
    }

    /// <summary>Every row shown, with its group's heading in front, each cell as text.</summary>
    protected static List<string> Lines(ReportResultDto result) =>
        result.Groups.SelectMany(g => g.Rows.Select(r => string.Join(" | ", new[] { g.Heading }.Where(x => x != null).Concat(r.Cells.Select(Text))))).ToList();

    protected static string Text(object? cell) => cell switch
    {
        null => "",
        DateOnly date => date.ToString("yyyy-MM-dd"),
        // Without the trailing zeros a stored scale leaves: 10.00 and 10 are the same figure.
        decimal number => number.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture),
        _ => cell.ToString() ?? ""
    };

    /// <summary>Records a change of assignment from a given date on.</summary>
    protected async Task ChangeOnAsync(Completion completion, DateOnly date, AssignmentValues values)
    {
        await GetRequiredService<CompletionManager>().RecordChangeAsync(completion, date, values);
        await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Completion, Guid>>().UpdateAsync(completion, autoSave: true);
    }

    protected static AssignmentValues On(Basics b, Guid status, int place = 1, Guid? lift = null, Guid? superintendent = null, Guid? engineer = null) => new(
        status, b.Oil, lift ?? b.Rod, place == 1 ? b.BatteryId : b.Battery2Id, SuperintendentId: superintendent,
        ForemanId: place == 1 ? b.ForemanId : b.Foreman2Id, EngineerId: engineer, RouteId: place == 1 ? b.RouteId : b.Route2Id);

    protected IWellDetailAppService Detail => GetRequiredService<IWellDetailAppService>();

    // Entries on a given date, saved the way the sheet saves them: the entry, then the calculator.

    protected async Task GaugeOnAsync(Guid tankId, DateOnly date, decimal height, decimal waterInOil = 0, string? comments = null)
    {
        var tank = await TankAsync(tankId);
        await Entries.SetGaugeAsync(await BatteryAsync(tank.BatteryId), tank, date, new GaugeValues(height, waterInOil, Comments: comments), true);
        await Calculator.TankChangedAsync(tankId, date);
    }

    protected async Task ReadOnAsync(Guid meterId, DateOnly date, decimal reading, decimal adjustment = 0)
    {
        var meter = await MeterAsync(meterId);
        await Entries.SetReadingAsync(await BatteryAsync(meter.BatteryId), meter, date, new ReadingValues(reading, adjustment), true);
        await Calculator.MeterChangedAsync(meterId, date);
    }

    protected async Task DirectOnAsync(Guid batteryId, DateOnly date, decimal oil, decimal water, decimal gas, string? comments = null)
    {
        await Entries.SetDirectAsync(await BatteryAsync(batteryId), date, new DirectValues(oil, water, gas, comments), true);
        await Calculator.BatteryDayChangedAsync(batteryId, date);
    }

    protected async Task TicketOnAsync(Guid tankId, DateOnly date, TicketValues values)
    {
        var tank = await TankAsync(tankId);
        await Entries.SetTicketAsync(await BatteryAsync(tank.BatteryId), tank, date, null, values, true);
        await Calculator.BatteryDayChangedAsync(tank.BatteryId, date);
    }

    protected Task<List<T>> StoredAsync<T>(System.Linq.Expressions.Expression<Func<T, bool>> where) where T : class, Volo.Abp.Domain.Entities.IEntity<Guid> =>
        GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<T, Guid>>().GetListAsync(where);

    protected record Gauged(Guid TankId, Guid MeterId);

    /// <summary>
    /// Four days of gauging from <paramref name="first"/>: the first battery has an oil tank gauged on days
    /// 1, 2 and 4 (day 3 is estimated between its neighbours) and a gas meter read every day; the second
    /// has its production typed in directly, 10 oil, 5 water and 20 gas a day.
    /// </summary>
    protected async Task<Gauged> SeedGaugingAsync(Basics b, DateOnly first)
    {
        var tank = (await AddTankAsync(b.BatteryId, "Tank 1")).Id;
        var meter = (await AddMeterAsync(b.BatteryId, "Gas sales")).Id;
        await GaugeOnAsync(tank, first, 60);
        await GaugeOnAsync(tank, first.AddDays(1), 72, comments: "Gate was locked until noon.");
        await GaugeOnAsync(tank, first.AddDays(3), 96);
        await ReadOnAsync(meter, first, 1000);
        await ReadOnAsync(meter, first.AddDays(1), 1100);
        await ReadOnAsync(meter, first.AddDays(2), 1250);
        await ReadOnAsync(meter, first.AddDays(3), 1300);
        for (var day = 0; day < 4; day++)
        {
            await DirectOnAsync(b.Battery2Id, first.AddDays(day), 10, 5, 20, day == 1 ? "Hauled water." : null);
        }

        return new Gauged(tank, meter);
    }

    protected record Downhole(Guid Surface, Guid Production, Guid Tubing, Guid PulledTubing, Guid Rods, Guid EmptyString);

    /// <summary>
    /// Puts a known set of records in a well: surface and production casing, a tubing string pulled on
    /// 2024-06-01 and its replacement, rods, a string with nothing in it yet, a cement job, two
    /// perforations (one since closed), a plug and a fluid level.
    /// </summary>
    protected async Task<Downhole> SeedDownholeAsync(Well well, Completion completion)
    {
        var lists = GetRequiredService<IListsAppService>();
        var types = (await lists.GetStringTypesAsync()).Items;
        var parts = (await lists.GetComponentTypesAsync()).Items;
        var plug = (await lists.GetPlugTypesAsync()).Items.Single(x => x.Name == "Cast iron bridge plug").Id;
        var circulated = (await lists.GetCementTopMethodsAsync()).Items.Single(x => x.Name == "Circulated").Id;
        var boreId = well.Wellbores.Single().Id;
        var id = well.Id;
        Guid Type(string code) => types.Single(x => x.Code == code).Id;
        Guid Part(StringKind kind, string name) => parts.Single(x => x.Kind == kind && x.Name == name).Id;

        async Task<Guid> RunAsync(string code, string date, decimal top = 0, bool onCompletion = false)
        {
            var strings = GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<TubularString, Guid>>();
            var before = (await strings.GetListAsync(x => x.WellId == id)).Select(x => x.Id).ToHashSet();
            await Detail.RunStringAsync(id, new RunStringDto
            {
                WellboreId = boreId, CompletionId = onCompletion ? completion.Id : null, StringTypeId = Type(code), RunDate = DateOnly.Parse(date), TopDepth = top
            });
            return (await strings.GetListAsync(x => x.WellId == id)).Select(x => x.Id).Single(x => !before.Contains(x));
        }

        Task PartAsync(Guid stringId, Guid partId, int quantity, decimal length, decimal? size = null, decimal? weight = null, string? grade = null) =>
            Detail.AddComponentAsync(id, stringId, new SaveComponentDto { ComponentTypeId = partId, Quantity = quantity, Length = length, OutsideDiameter = size, Weight = weight, Grade = grade });

        await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Well, Guid>>().UpdateAsync(
            Depths(await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Well, Guid>>().GetAsync(id), boreId), autoSave: true);

        var surface = await RunAsync("SURF", "2019-08-01");
        await PartAsync(surface, Part(StringKind.Casing, "Casing"), 28, 1150, 8.625m, 24, "J-55");
        var production = await RunAsync("PROD", "2019-08-08");
        await PartAsync(production, Part(StringKind.Casing, "Casing"), 150, 6228.5m, 5.5m, 17, "J-55");
        await PartAsync(production, Part(StringKind.Casing, "Float shoe"), 1, 1.5m, 5.5m);

        var pulled = await RunAsync("TBG", "2019-08-12", 14, onCompletion: true);
        await PartAsync(pulled, Part(StringKind.Tubing, "Tubing"), 180, 5650, 2.875m, 6.5m, "J-55");
        await Detail.PullStringAsync(id, pulled, new PullStringDto { PulledDate = new DateOnly(2024, 6, 1) });
        var tubing = await RunAsync("TBG", "2024-06-02", 14, onCompletion: true);
        await PartAsync(tubing, Part(StringKind.Tubing, "Tubing"), 186, 5840.4m, 2.875m, 6.5m, "J-55");
        await PartAsync(tubing, Part(StringKind.Tubing, "Packer"), 1, 7.2m, 5.5m);
        var rods = await RunAsync("RODS", "2024-06-03", onCompletion: true);
        await PartAsync(rods, Part(StringKind.Rods, "Rods"), 237, 5925, 0.875m);
        var empty = await RunAsync("LINER", "2024-07-01", 6000);

        await Detail.AddCementJobAsync(id, new SaveCementJobDto
        {
            WellboreId = boreId, StringId = surface, Top = 0, Bottom = 1150, TopMethodId = circulated, JobDate = new DateOnly(2019, 8, 2), Comments = "Returns to surface.",
            Stages = { new CementStageDto { Kind = CementStageKind.Lead, Sacks = 300, CementClass = "C" }, new CementStageDto { Kind = CementStageKind.Tail, Sacks = 150, CementClass = "C" } }
        });
        await Detail.AddPerforationAsync(id, new SavePerforationDto { CompletionId = completion.Id, Top = 5990, Bottom = 6040, OpenedDate = new DateOnly(2019, 8, 20), ShotsPerFoot = 4 });
        await Detail.AddPerforationAsync(id, new SavePerforationDto
        {
            CompletionId = completion.Id, Top = 6075, Bottom = 6110, OpenedDate = new DateOnly(2019, 8, 20), ClosedDate = new DateOnly(2023, 3, 1), ShotsPerFoot = 2
        });
        await Detail.AddPlugAsync(id, new SavePlugDto { WellboreId = boreId, PlugTypeId = plug, Top = 6060, SetDate = new DateOnly(2023, 3, 1), Comments = "Isolates lower set." });
        await Detail.AddFluidLevelAsync(id, new SaveFluidLevelDto { CompletionId = completion.Id, Date = Today, Depth = 4180 });
        return new Downhole(surface, production, tubing, pulled, rods, empty);
    }

    private static Well Depths(Well well, Guid boreId)
    {
        var bore = well.GetWellbore(boreId);
        bore.SetDepths(6240, 6180);
        bore.KellyBushingHeight = 14;
        return well;
    }

    /// <summary>The cells of one column, by its key, over every row shown.</summary>
    protected static List<object?> Column(ReportResultDto result, string key)
    {
        var index = result.Info.Columns.FindIndex(x => x.Key == key);
        index.ShouldBeGreaterThanOrEqualTo(0, $"no column '{key}'");
        return result.Groups.SelectMany(g => g.Rows.Select(r => r.Cells[index])).ToList();
    }

    /// <summary>
    /// A tenant with something for every report: wells on two routes flowing to two batteries, one of
    /// each a user limited to the first route can see and one they cannot.
    /// </summary>
    protected record World(Basics Basics, Guid WellId, Guid CompletionId, Guid OtherWellId)
    {
        /// <summary>What a report is asked for here: its default dates, and the first route's well when it is about one.</summary>
        public RunReportDto InputFor(Report report) => new()
        {
            Key = report.Key,
            WellId = report.NeedsWell ? WellId : null,
            RecordId = report.NeedsRecord == null ? null : Records.GetValueOrDefault(report.NeedsRecord)
        };

        /// <summary>A record of the first route's well for each kind a report may be about.</summary>
        public Dictionary<string, Guid> Records { get; } = new();
    }

    protected async Task<World> SeedEverythingAsync()
    {
        var b = await SeedBasicsAsync();
        var (well, completion) = await AddWellAsync(b, "1");
        var (other, otherCompletion) = await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id);

        // A well on each route whose status and foreman change today, the one day sure to be in any report's default dates.
        var (changedWell, changed) = await AddWellAsync(b, "2");
        await ChangeOnAsync(changed, Today, On(b, b.ShutIn) with { ForemanId = b.Foreman2Id });
        var (changedElsewhereWell, changedElsewhere) = await AddWellAsync(b, "2", On(b, b.Active, place: 2), leaseId: b.Lease2Id);

        // A pumping unit on a well of each route inspected today, and one on another well of each route never inspected, so due.
        var units = GetRequiredService<WellheadDynamics.WellStrap.PumpingUnits.PumpingUnitManager>();
        WellheadDynamics.WellStrap.PumpingUnits.PumpingUnitValues UnitValues() => new(
            new DateOnly(2015, 1, 1), null, "Halvorsen", null, "C-228D-213-86", null, null, null, Array.Empty<decimal>(), null, null, null, null, null, null, null,
            Enumerable.Repeat(new WellheadDynamics.WellStrap.PumpingUnits.CounterweightValues(null, null, null), 4).ToList(),
            null, null, null, null, null, null, null, null, null, null, null);
        foreach (var (unitWell, unitCompletion, inspected) in new[] { (well, completion, true), (other, otherCompletion, true), (changedWell, changed, false), (changedElsewhereWell, changedElsewhere, false) })
        {
            var unit = await units.CreateAsync(unitWell, unitCompletion.Id, UnitValues());
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.PumpingUnits.PumpingUnit, Guid>>().InsertAsync(unit, autoSave: true);
            if (inspected)
            {
                var visit = await units.AddInspectionAsync(unit, new WellheadDynamics.WellStrap.PumpingUnits.InspectionValues(
                    Today, null, null, null, null, null, null, Enumerable.Repeat(WellheadDynamics.WellStrap.PumpingUnits.PartGrade.Good, 12).ToList(), false, null));
                await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.PumpingUnits.PumpingUnitInspection, Guid>>().InsertAsync(visit, autoSave: true);
            }
        }
        await ChangeOnAsync(changedElsewhere, Today, On(b, b.ShutIn, place: 2) with { ForemanId = b.ForemanId });

        var downhole = await SeedDownholeAsync(well, completion);
        await SeedDownholeAsync(other, otherCompletion);

        // Gauging on both batteries, through today: a tank gauged yesterday and today, another last gauged three
        // days ago (so it is missing today), a meter read both days, and a run ticket today.
        foreach (var batteryId in new[] { b.BatteryId, b.Battery2Id })
        {
            var tank = (await AddTankAsync(batteryId, "Tank 1")).Id;
            var idle = (await AddTankAsync(batteryId, "Tank 2")).Id;
            var meter = (await AddMeterAsync(batteryId, "Gas sales")).Id;
            await GaugeOnAsync(idle, Today.AddDays(-3), 40);
            await GaugeOnAsync(tank, Today.AddDays(-1), 60);
            await GaugeOnAsync(tank, Today, 72);
            await ReadOnAsync(meter, Today.AddDays(-1), 1000);
            await ReadOnAsync(meter, Today, 1100);
            await TicketOnAsync(tank, Today, new TicketValues("T-1", Barrels: 5));
        }

        // A test and allocated production for a well on each route, today (the downhole seeding already shot a fluid level).
        foreach (var (tested, batteryId) in new[] { (completion, b.BatteryId), (otherCompletion, b.Battery2Id) })
        {
            await Tests.SetAsync(tested, Today.AddDays(-1), new WellTestValues(Oil: 5, Water: 1, Gas: 10, UseForAllocation: true), true);
            await DirectOnAsync(batteryId, Today, 10, 2, 20);
            await Allocations.RebuildAsync(batteryId);
        }

        // An injector on each route, read yesterday and today.
        foreach (var place in new[] { 1, 2 })
        {
            var (_, injector) = await AddWellAsync(b, "9", On(b, b.Active, place) with { ClassId = b.Injection, LiftTypeId = null }, leaseId: place == 1 ? null : b.Lease2Id);
            foreach (var (date, reading) in new[] { (Today.AddDays(-1), 100m), (Today, 160m) })
            {
                await GetRequiredService<InjectionManager>().SetAsync(injector, InjectionProduct.Water, date, new InjectionValues(reading, TubingPressure: 900), true);
                await GetRequiredService<InjectionCalculator>().ChangedAsync(injector.Id, InjectionProduct.Water, date);
            }
        }

        // An event on a well of each route, down for the first minute of today: dated today whenever this runs.
        foreach (var down in new[] { well, other })
        {
            var midnight = Today.ToDateTime(TimeOnly.MinValue);
            var e = await GetRequiredService<WellEventManager>().CreateAsync(down, new WellEventValues(
                WellEventCategory.Surface, "Breaker tripped", DownFrom: midnight, BackOn: midnight.AddMinutes(1),
                // A failure, for the two reports that count them.
                WhatFailedId: (await StoredAsync<ListItem>(x => x.Kind == ListKind.FailedItem && x.Name == "Electrical")).Single().Id));

            // A partner in the well, and a target that began after the well had already made something without one.
            var partner = new WellheadDynamics.WellStrap.Partners.Partner(Guid.NewGuid(), $"Partner {Guid.NewGuid():N}", CurrentTenant.Id);
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.Partners.Partner, Guid>>().InsertAsync(partner, autoSave: true);
            await GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<WellheadDynamics.WellStrap.Partners.WellPartner, Guid>>()
                .InsertAsync(new WellheadDynamics.WellStrap.Partners.WellPartner(Guid.NewGuid(), down.Id, partner.Id, 0.25m, null, CurrentTenant.Id), autoSave: true);
            foreach (var targeted in await StoredAsync<Completion>(x => x.WellId == down.Id))
            {
                await GetRequiredService<WellheadDynamics.WellStrap.Production.TargetManager>()
                    .AddAsync(targeted, new WellheadDynamics.WellStrap.Production.TargetValues(Today.AddDays(-1), null, 5, 5, 5));
            }

            // And a cost on it, worked today.
            var day = await GetRequiredService<WellEventManager>().SetDayAsync(e, null, Today, 2, "Reset the breaker.");
            var item = (await StoredAsync<WellheadDynamics.WellStrap.JobCosts.ExpenseItem>(x => x.Name == "Electrical")).Single().Id;
            await GetRequiredService<WellheadDynamics.WellStrap.JobCosts.JobCostManager>().AddAsync(e, day.Id, new WellheadDynamics.WellStrap.JobCosts.CostValues(item, 185m));
        }

        // A drilling job on each, with a day today that has a log line and a bit that ran.
        foreach (var drilled in new[] { well, other })
        {
            var events = GetRequiredService<WellEventManager>();
            var job = await events.CreateAsync(drilled, new WellEventValues(
                WellEventCategory.Drilling, "Deepen", Drilling: new WellheadDynamics.WellStrap.Drilling.DrillingJobValues(drilled.Wellbores.First().Id)));
            var day = await events.SetDayAsync(job, null, Today, null, null);
            var drilling = GetRequiredService<WellheadDynamics.WellStrap.Drilling.DrillingManager>();
            var operation = (await StoredAsync<WellheadDynamics.WellStrap.Drilling.DrillingOperation>(x => x.Name == "Drilling")).Single().Id;
            await drilling.SetLineAsync(job, day.Id, null, new WellheadDynamics.WellStrap.Drilling.TimeLineValues(new TimeOnly(18, 0), operation));
            var bit = await drilling.SetBitAsync(job, null, new WellheadDynamics.WellStrap.Drilling.BitValues(1));
            await drilling.SetRunAsync(job, day.Id, null, new WellheadDynamics.WellStrap.Drilling.BitRunValues(bit.Id, 12, 300));
        }

        var world = new World(b, well.Id, completion.Id, other.Id);
        world.Records["string"] = downhole.Tubing;
        return world;
    }
}
