using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.DemoData;
using WellheadDynamics.WellStrap.Gauging;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Tenancy.Gauging;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.DemoData;

[Collection(SharedDemoLoad.Collection)]
public class DemoGaugingTests : GaugingTestBase
{
    private IDemoDataAppService Demo => GetRequiredService<IDemoDataAppService>();

    /// <summary>Days into the demo period, as the plan counts them, turned into "days ago".</summary>
    private static int Ago(int planDay) => DemoGaugingPlanBuilder.Days - planDay;

    private async Task<Dictionary<string, Guid>> BatteryIdsAsync() =>
        (await GetRequiredService<IRepository<Battery, Guid>>().GetListAsync()).ToDictionary(x => x.Name, x => x.Id);

    // Loading the whole demo tenant takes over a minute, so the checks that only read it share one load.
    [Fact]
    public async Task Load_fills_wells_detail_and_gauging_and_results_match_a_rebuild()
    {
        var tenant = await LoadedDemoTenantAsync();
        await InTenantAsync(tenant, async () =>
        {
            var status = await Demo.GetStatusAsync();
            status.WellCount.ShouldBe(300);
            status.CanAddDetail.ShouldBeFalse();
            status.CanAddGauging.ShouldBeFalse();
            status.CanAddTests.ShouldBeFalse();
            (await GetRequiredService<IRepository<WellTest, Guid>>().GetCountAsync()).ShouldBeGreaterThan(1500);
            (await GetRequiredService<IRepository<InjectionDailyVolume, Guid>>().GetCountAsync()).ShouldBeGreaterThan(1500);

            var ids = await BatteryIdsAsync();
            ids.Count.ShouldBe(12);
            foreach (var (name, id) in ids)
            {
                (await Calculator.MatchesRebuildAsync(id)).ShouldBeTrue(name);
            }

            await Daily_oil_is_never_negative_and_is_in_line_with_the_wells_on_the_battery(ids);
            await The_named_cases_read_back_through_the_sheet(ids);
            await Yesterday_is_done_everywhere_and_batteries_are_on_routes();

            (await Should.ThrowAsync<BusinessException>(() => Demo.AddGaugingAsync())).Code.ShouldBe("WellStrap:DemoData:GaugingAlreadyLoaded");
        });
    }

    private async Task Daily_oil_is_never_negative_and_is_in_line_with_the_wells_on_the_battery(Dictionary<string, Guid> ids)
    {
        var rows = await GetRequiredService<IRepository<BatteryDailyProduction, Guid>>().GetListAsync();
        rows.Where(x => x.Oil < 0 || x.Water < 0 || x.Gas < 0)
            .Select(x => $"{ids.Single(b => b.Value == x.BatteryId).Key} {x.Date}: {x.Oil}/{x.Water}/{x.Gas}")
            .ShouldBeEmpty();

        var infos = await GetRequiredService<DemoGaugingLoader>().ReadBatteriesAsync();
        infos.Count.ShouldBe(12);
        infos.Count(x => x.ActiveOilWells > 0).ShouldBeGreaterThan(8);
        foreach (var info in infos.Where(x => x.ActiveOilWells > 0))
        {
            var days = rows.Where(x => x.BatteryId == ids[info.Name]).ToList();
            days.Count.ShouldBeInRange(DemoGaugingPlanBuilder.Days - 1, DemoGaugingPlanBuilder.Days, info.Name);
            var perWell = days.Sum(x => x.Oil) / DemoGaugingPlanBuilder.Days / info.ActiveOilWells;
            perWell.ShouldBeInRange(0.8m, 7m, $"{info.Name}: {info.ActiveOilWells} oil wells");
        }

        // Estimates exist but are the exception.
        var estimated = rows.Count(x => x.IsOilEstimated);
        estimated.ShouldBeInRange(4, rows.Count / 5);
    }

    private async Task The_named_cases_read_back_through_the_sheet(Dictionary<string, Guid> ids)
    {
        // A tank strapped again: the day before and the day of the new table show different tables.
        var strapped = ids[DemoGaugingPlanBuilder.StrapTableCase];
        var before = (await SheetAsync(strapped, Ago(DemoGaugingPlanBuilder.RestrapDay - 1))).Tanks[0];
        var after = (await SheetAsync(strapped, Ago(DemoGaugingPlanBuilder.RestrapDay))).Tanks[0];
        before.StrapRows.ShouldNotBeNull();
        after.StrapRows![0].Barrels.ShouldBeGreaterThan(before.StrapRows![0].Barrels);
        (await SheetAsync(strapped, 1)).Tanks.Count.ShouldBe(4);

        // A day with two tickets, the second starting where the first stopped.
        var tickets = await GetRequiredService<IRepository<RunTicket, Guid>>().GetListAsync(x => x.BatteryId == strapped && x.OpeningHeight != null);
        var splitDay = tickets.GroupBy(x => (x.Date, x.TankId)).Single(x => x.Count() == 2).Key.Date;
        var split = (await Gauging.GetSheetAsync(strapped, new GetSheetInput { Date = splitDay }));
        var oilTickets = split.Tickets.Where(x => x.OpeningHeight != null).ToList();
        oilTickets.Count.ShouldBe(2);
        split.Production!.OilTickets.ShouldBe(oilTickets.Sum(x => x.ComputedBarrels));
        split.Production.Oil.ShouldBeGreaterThan(0);

        // Direct entry and no tanks.
        var direct = await SheetAsync(ids[DemoGaugingPlanBuilder.DirectEntryCase], 1);
        direct.Tanks.ShouldBeEmpty();
        direct.Meters.ShouldBeEmpty();
        direct.Direct.ShouldNotBeNull();
        direct.Production!.Oil.ShouldBe(direct.Direct!.Oil);

        // Two missed days: nothing entered, volumes estimated, and the day after shares the change.
        var missedId = ids[DemoGaugingPlanBuilder.MissedDaysCase];
        foreach (var day in DemoGaugingPlanBuilder.MissedDays)
        {
            var missed = await SheetAsync(missedId, Ago(day));
            missed.Tanks.ShouldAllBe(x => x.Height == null && x.Volume != null && x.IsEstimated);
            missed.Meters.ShouldAllBe(x => x.Reading == null && x.IsEstimated);
            missed.Production!.IsOilEstimated.ShouldBeTrue();
            missed.Production.IsGasEstimated.ShouldBeTrue();
        }

        var back = await SheetAsync(missedId, Ago(DemoGaugingPlanBuilder.MissedDays[^1] + 1));
        back.Tanks.ShouldAllBe(x => x.Height != null && x.PreviousDate == Day(Ago(DemoGaugingPlanBuilder.MissedDays[0] - 1)));
        back.Production!.IsOilEstimated.ShouldBeTrue();
        (await SheetAsync(missedId, Ago(DemoGaugingPlanBuilder.MissedDays[^1] + 2))).Production!.IsOilEstimated.ShouldBeFalse();

        // A replaced meter: the reading drops, and the day's volume is still an ordinary day's.
        var replaced = (await SheetAsync(ids[DemoGaugingPlanBuilder.ReplacedMeterCase], Ago(DemoGaugingPlanBuilder.ReplacementDay)))
            .Meters.Single(x => x.Name == "Gas sales");
        replaced.Reading!.Value.ShouldBeLessThan(replaced.PreviousReading!.Value);
        replaced.Adjustment.ShouldBe(replaced.PreviousReading);
        replaced.Volume.ShouldBe(replaced.Reading);
        replaced.Comments.ShouldNotBeNull();

        // Water in the oil.
        (await SheetAsync(ids[DemoGaugingPlanBuilder.WaterInOilCase], 1)).Tanks.ShouldContain(x => x.WaterInOil > 0);

        // Closed through the end of last month.
        var closedId = ids[DemoGaugingPlanBuilder.ClosedCase];
        var closedThrough = Today.AddDays(-Today.Day);
        var closed = await Gauging.GetSheetAsync(closedId, new GetSheetInput { Date = closedThrough });
        closed.IsClosed.ShouldBeTrue();
        closed.ClosedThrough.ShouldBe(closedThrough);
        closed.Production.ShouldNotBeNull();
        (await Gauging.GetSheetAsync(closedId, new GetSheetInput { Date = Today })).IsClosed.ShouldBeFalse();
    }

    private async Task Yesterday_is_done_everywhere_and_batteries_are_on_routes()
    {
        var yesterday = (await Gauging.GetBatteriesAsync(new GetGaugingBatteriesInput { Date = Day(1) })).Items;
        yesterday.Count.ShouldBe(12);
        // One battery's pumper has not turned yesterday in, which gives the Today page a gauge to chase.
        var late = yesterday.Single(x => x.Name == DemoGaugingPlanBuilder.MissedDaysCase);
        (late.State, late.Entered).ShouldBe((DayState.NotStarted, 0));
        yesterday.Where(x => x != late).ShouldAllBe(x => x.State == DayState.Done);
        (await Gauging.GetBatteriesAsync(new GetGaugingBatteriesInput { Date = Day(2) })).Items.ShouldAllBe(x => x.State == DayState.Done);
        yesterday.Count(x => x.RouteName != null).ShouldBeGreaterThan(8);
        yesterday.Count(x => x.Oil > 0).ShouldBeGreaterThan(8);

        // Today is left for the user.
        var today = (await Gauging.GetBatteriesAsync(new GetGaugingBatteriesInput { Date = Today })).Items;
        today.ShouldAllBe(x => x.State == DayState.NotStarted && x.Oil == null);
    }

    [Fact]
    public async Task Add_gauging_completes_a_tenant_loaded_before_this_stage()
    {
        var tenant = await NewTenantAsync("gauging-add");
        var loadedOn = new DateOnly(2026, 6, 1);
        Guid ownBattery = default;

        // Wells and detail only, the way the previous stages loaded them, and on an earlier day.
        await InTenantAsync(tenant, () => GetRequiredService<DemoDataLoader>().LoadAsync(DemoDataPlanBuilder.Build(loadedOn)));
        await InTenantAsync(tenant, async () =>
        {
            var detail = GetRequiredService<DemoDetailLoader>();
            await detail.LoadAsync(DemoDetailPlanBuilder.Build(await detail.ReadWellsAsync(), loadedOn));
        });

        string wellsBefore = null!;
        await InTenantAsync(tenant, async () =>
        {
            var b = await BatteryIdsAsync();
            var operatorId = (await GetRequiredService<IRepository<Battery, Guid>>().GetAsync(b.Values.First())).OperatorId;
            ownBattery = (await GetRequiredService<IBatteriesAppService>().CreateAsync(new SaveBatteryDto { OperatorId = operatorId, Name = "My Own Battery" })).Id;
            wellsBefore = await WellsFingerprintAsync();

            (await Demo.GetStatusAsync()).CanAddGauging.ShouldBeTrue();
            await Demo.AddGaugingAsync();
        });
        await InTenantAsync(tenant, async () =>
        {
            (await Demo.GetStatusAsync()).CanAddGauging.ShouldBeFalse();
            var ids = await BatteryIdsAsync();
            (await Equipment.GetAsync(ids[DemoGaugingPlanBuilder.StrapTableCase])).Tanks.Count.ShouldBe(4);
            (await SheetAsync(ids[DemoGaugingPlanBuilder.StrapTableCase], 1)).Production!.Oil.ShouldBeGreaterThan(0);
            foreach (var id in ids.Values)
            {
                (await Calculator.MatchesRebuildAsync(id)).ShouldBeTrue();
            }

            // The tenant's own battery, and every well and its detail, are as they were.
            var own = await Equipment.GetAsync(ownBattery);
            own.Tanks.ShouldBeEmpty();
            own.Meters.ShouldBeEmpty();
            (await WellsFingerprintAsync()).ShouldBe(wellsBefore);
        });
    }

    /// <summary>Counts and last-change times of wells and their downhole records: unchanged means untouched.</summary>
    private async Task<string> WellsFingerprintAsync()
    {
        var wells = await GetRequiredService<IRepository<Well, Guid>>().GetListAsync();
        var completions = await GetRequiredService<IRepository<Completion, Guid>>().GetListAsync();
        var strings = await GetRequiredService<IRepository<TubularString, Guid>>().GetListAsync();
        var perforations = await GetRequiredService<IRepository<Perforation, Guid>>().GetListAsync();
        return string.Join(
            "|", wells.Count, wells.Max(x => x.LastModificationTime ?? x.CreationTime).Ticks,
            completions.Count, completions.Max(x => x.LastModificationTime ?? x.CreationTime).Ticks,
            strings.Count, strings.Max(x => x.LastModificationTime ?? x.CreationTime).Ticks,
            perforations.Count, perforations.Max(x => x.LastModificationTime ?? x.CreationTime).Ticks);
    }

    [Fact]
    public async Task Add_gauging_without_demo_batteries_is_refused()
    {
        var tenant = await NewTenantAsync("gauging-none");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            await AddWellAsync(b, "1");
            (await Demo.GetStatusAsync()).CanAddGauging.ShouldBeFalse();
            (await Should.ThrowAsync<BusinessException>(() => Demo.AddGaugingAsync())).Code.ShouldBe("WellStrap:DemoData:NoDemoBatteries");
        });
    }
}
