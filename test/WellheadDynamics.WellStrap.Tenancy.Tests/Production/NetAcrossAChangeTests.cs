using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Reports;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Production;

/// <summary>
/// A completion whose interests changed part way through a month: every view of its net figures uses
/// each day's own interests. The site is the usual one; well 1 goes from 82.5% net to 50% net and
/// from 100% to 60% working on the 7th.
/// </summary>
public class NetAcrossAChangeTests : NetTestBase
{
    private async Task<Site> SeedChangeAsync()
    {
        var s = await SeedAsync();
        await SetInterestsAsync(s.C1, 0.6m, 0.5m, 0.5m, LastMonth(7));
        return s;
    }

    [Fact]
    public async Task The_wells_month_days_and_history_use_each_days_interests()
    {
        var tenant = await NewTenantAsync("net-change");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedChangeAsync();

            // Days 1 to 3 made 5.40 at 82.5%; 6 to 8 nothing; 9 and 10 made 5.40 at 50%.
            var production = await Production.GetForWellAsync(s.One.Id);
            var month = production.Months.Single(x => x.Month == Month);
            (month.Oil, month.NetOil).ShouldBe((27.00m, NetRules.Round2((3 * 5.40m * 0.825m) + (2 * 5.40m * 0.5m))));
            month.NetOil.ShouldBe(18.77m);
            // Water goes by the working interest: three days at 100% and two at 60%.
            month.NetWater.ShouldBe(NetRules.Round2((3 * 16.60m) + (2 * 16.60m * 0.6m)));
            // The target of 5.5 a day: six days at 82.5% and two at 50% (the 1st to 3rd and 6th at the old, the 7th to 10th at the new).
            month.NetOilTarget.ShouldBe(NetRules.Round2((4 * 5.5m * 0.825m) + (4 * 5.5m * 0.5m)));

            var completion = production.Completions.Single();
            (completion.WorkingInterest, completion.NetOilInterest, completion.NetGasInterest, completion.MissingInterests)
                .ShouldBe((0.6m, 0.5m, 0.5m, null));
            completion.InterestChangedOn.ShouldBe(LastMonth(7));

            var days = (await Production.GetWellMonthAsync(s.One.Id, new GetMonthInput { Month = Month })).Items;
            days.Single(x => x.Date == LastMonth(3)).NetOil.ShouldBe(5.40m * 0.825m);
            days.Single(x => x.Date == LastMonth(9)).NetOil.ShouldBe(5.40m * 0.5m);
            NetRules.Round2(days.Sum(x => x.NetOil)).ShouldBe(month.NetOil);

            var history = await Production.GetWellHistoryAsync(s.One.Id, new GetWellHistoryInput { Range = WellHistoryRange.Days90 });
            history.Points.Single(x => x.Date == LastMonth(2)).NetOil.ShouldBe(5.40m * 0.825m);
            history.Points.Single(x => x.Date == LastMonth(10)).NetOil.ShouldBe(5.40m * 0.5m);
            history.Completions.Single().InterestChangedOn.ShouldBe(LastMonth(7));
        });
    }

    [Fact]
    public async Task Days_before_the_first_entry_have_no_net_and_no_change_is_reported_outside_what_is_shown()
    {
        var tenant = await NewTenantAsync("net-late");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedAsync();
            // Well 2 gets its only interests on the 9th.
            await SetInterestsAsync(s.C2, 1m, 0.5m, null, LastMonth(9));

            var production = await Production.GetForWellAsync(s.Two.Id);
            var month = production.Months.Single(x => x.Month == Month);
            // Eight days at 2.70 gross; only the 9th and 10th are net.
            (month.Oil, month.NetOil, month.NetGas).ShouldBe((21.60m, 2.70m, null));
            production.Completions.Single().MissingInterests.ShouldBe("net gas");

            var days = (await Production.GetWellMonthAsync(s.Two.Id, new GetMonthInput { Month = Month })).Items;
            days.Where(x => x.Date < LastMonth(9)).ShouldAllBe(x => x.NetOil == null && x.NetWater == null);
            days.Single(x => x.Date == LastMonth(9)).NetWater.ShouldBe(8.30m);

            // Well 1's interests have stood since long before anything shown: no change to speak of.
            (await Production.GetForWellAsync(s.One.Id)).Completions.Single().InterestChangedOn.ShouldBeNull();
        });
    }

    [Fact]
    public async Task The_net_reports_use_each_days_interests()
    {
        var tenant = await NewTenantAsync("net-change-reports");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedChangeAsync();
            void Range(RunReportDto x) => (x.From, x.To) = (LastMonth(1), LastMonth(28));

            // Well 1 is the first line of each report.
            var monthly = await RunAsync("net-production-monthly", Range);
            Column(monthly, "well")[0].ShouldBe("1");
            Column(monthly, "netOil")[0].ShouldBe(18.77m);
            // The interests shown are those the month ended on.
            Column(monthly, "nriOil")[0].ShouldBe(50m);

            var against = await RunAsync("production-against-target", x => { Range(x); x.Option = "net"; });
            Column(against, "well")[0].ShouldBe("1");
            Column(against, "oil")[0].ShouldBe(18.77m);
            Column(against, "oilTarget")[0].ShouldBe(NetRules.Round2((4 * 5.5m * 0.825m) + (4 * 5.5m * 0.5m)));
        });
    }
}
