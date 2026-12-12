using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Tenancy.Reports;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Production;

public class NetProductionTests : NetTestBase
{
    [Fact]
    public async Task A_wells_month_reads_gross_and_net_against_its_target()
    {
        var tenant = await NewTenantAsync("net-month");
        Site s = null!;
        await InTenantAsync(tenant, async () => s = await SeedAsync());
        await InTenantAsync(tenant, async () =>
        {
            var production = await Production.GetForWellAsync(s.One.Id);
            var completion = production.Completions.Single();
            (completion.WorkingInterest, completion.NetOilInterest, completion.NetGasInterest, completion.MissingInterests, completion.HasTargets)
                .ShouldBe((1m, 0.825m, 0.825m, null, true));

            var month = production.Months.Single(x => x.Month == Month);
            // Five producing days at 5.40 and three shut in at nothing: the shut-in days count against the target.
            (month.Oil, month.Water, month.Gas, month.Days).ShouldBe((27.00m, 83.00m, 55m, 8));
            (month.NetOil, month.NetWater, month.NetGas).ShouldBe((22.28m, 83.00m, 45.38m));
            (month.OilTarget, month.OilDifference, month.OilPercent).ShouldBe((44.00m, -17.00m, 61.4m));
            (month.NetOilTarget, month.NetOilDifference, month.NetOilPercent).ShouldBe((36.30m, -14.03m, 61.4m));
            month.DaysWithoutTarget.ShouldBe(0);

            // The days say the same, and add up to the month.
            var days = (await Production.GetWellMonthAsync(s.One.Id, new GetMonthInput { Month = Month })).Items;
            days.Count.ShouldBe(8);
            days.Single(x => x.Date == LastMonth(1)).ShouldSatisfyAllConditions(
                x => (x.Oil, x.NetOil, x.NetWater, x.NetGas).ShouldBe((5.40m, 4.455m, 16.60m, 9.075m)));
            days.Single(x => x.Date == LastMonth(7)).ShouldSatisfyAllConditions(x => (x.Oil, x.NetOil).ShouldBe((0m, 0m)));
            NetRules.Round2(days.Sum(x => x.NetOil)).ShouldBe(month.NetOil);
            NetRules.Round2(days.Sum(x => x.NetGas)).ShouldBe(month.NetGas);
        });
    }

    [Fact]
    public async Task A_completion_without_interests_has_blank_net_and_production_is_set_against_the_days_that_have_a_target()
    {
        var tenant = await NewTenantAsync("net-blank");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            var production = await Production.GetForWellAsync(s.Two.Id);
            var completion = production.Completions.Single();
            (completion.WorkingInterest, completion.MissingInterests, completion.HasTargets).ShouldBe((null, "working, net oil and net gas", true));

            var month = production.Months.Single(x => x.Month == Month);
            (month.Oil, month.NetOil, month.NetWater, month.NetGas).ShouldBe((21.60m, null, null, null));
            // Days 1 to 3 were producing with no target; 7 to 10 had one. Four days at 2.70 against four at 3.
            (month.OilTarget, month.OilDifference, month.OilPercent, month.DaysWithoutTarget).ShouldBe((12.00m, -1.20m, 90.0m, 4));
            (month.NetOilTarget, month.NetOilDifference, month.NetOilPercent).ShouldBe((null, null, null));
            (await Production.GetWellMonthAsync(s.Two.Id, new GetMonthInput { Month = Month })).Items.ShouldAllBe(x => x.NetOil == null && x.Oil == 2.70m);

            // Only the net oil interest: oil is net, the others stay blank and are named.
            await SetInterestsAsync(s.C2, null, 0.5m, null);
            production = await Production.GetForWellAsync(s.Two.Id);
            production.Completions.Single().MissingInterests.ShouldBe("working and net gas");
            month = production.Months.Single(x => x.Month == Month);
            (month.NetOil, month.NetWater, month.NetGas, month.NetOilTarget, month.NetOilDifference).ShouldBe((10.80m, null, null, 6.00m, -0.60m));
        });
    }

    [Fact]
    public async Task A_well_with_no_target_has_blank_target_columns_and_a_shut_in_day_expects_nothing()
    {
        var tenant = await NewTenantAsync("net-none");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            foreach (var target in (await Targets.GetForWellAsync(s.One.Id)).Items)
            {
                await Targets.DeleteAsync(target.Id);
            }

            var production = await Production.GetForWellAsync(s.One.Id);
            production.Completions.Single().HasTargets.ShouldBeFalse();
            var month = production.Months.Single(x => x.Month == Month);
            // The three shut-in days expect nothing, which is a target of nothing met by nothing; the five producing days have none.
            (month.OilTarget, month.OilDifference, month.OilPercent, month.DaysWithoutTarget).ShouldBe((0m, 0m, null, 5));
            (month.Oil, month.NetOil).ShouldBe((27.00m, 22.28m));

            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, s.B.Route2Id));
            await AsUserAsync(user, async () =>
            {
                (await Should.ThrowAsync<EntityNotFoundException>(() => Production.GetForWellAsync(s.One.Id))).Id.ShouldBe(s.One.Id);
                (await Should.ThrowAsync<EntityNotFoundException>(() => Production.GetWellMonthAsync(s.One.Id, new GetMonthInput { Month = Month }))).Id.ShouldBe(s.One.Id);
            });
        });
    }
}
