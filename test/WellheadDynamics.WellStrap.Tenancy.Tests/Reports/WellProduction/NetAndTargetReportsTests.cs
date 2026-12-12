using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Partners;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Tenancy.Production;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Reports.WellProduction;

/// <summary>
/// The site of the net production tests, and beside it: a well on the second lease and route at 50%
/// with three days at 4.00 against a target of 5; a producing well on no battery with no target; and
/// partners in two of the wells.
/// </summary>
public class NetAndTargetReportsTests : NetTestBase
{
    private static int Col(ReportResultDto result, string key) => result.Info.Columns.FindIndex(x => x.Key == key);
    private static void Month(RunReportDto x) => (x.From, x.To) = (LastMonth(1), LastMonth(1).AddMonths(1).AddDays(-1));
    private static object?[][] Rows(ReportResultDto result, params string[] keys) =>
        result.Groups.SelectMany(g => g.Rows.Select(r => keys.Select(k => r.Cells[Col(result, k)]).ToArray())).ToArray();
    private const string LeftOut = "1 well has an interest missing. Its net figures are blank and are not in the net totals.";
    private static readonly string[] Production = { "net-production-monthly", "production-against-target", "targets", "missing-targets" };

    private async Task<Site> SeedReportsAsync()
    {
        var s = await SeedAsync();
        var b = s.B;
        var (far, farCompletion) = await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id);
        await SetInterestsAsync(farCompletion, 0.5m, 0.5m, 0.5m);
        await TestAsync(farCompletion, Ago(LastMonth(1)), 4.00m);
        foreach (var day in new[] { 1, 2, 3 })
        {
            await DirectAsync(b.Battery2Id, Ago(LastMonth(day)), 4.00m, 0, 0);
        }

        await Targets.AddToCompletionAsync(farCompletion.Id, new SaveTargetDto { From = LastMonth(1), Oil = 5m });
        await AddWellAsync(b, "3", b.ActiveValues with { BatteryId = null });

        var partners = GetRequiredService<IPartnersAppService>();
        async Task InAsync(Guid wellId, string name, decimal? interest, string? comment = null)
        {
            var partner = await partners.CreateAsync(new SavePartnerDto { Name = name });
            await partners.AddToWellAsync(wellId, new SaveWellPartnerDto { PartnerId = partner.Id, WorkingInterest = interest, Comment = comment });
        }

        await InAsync(s.One.Id, "Llano Estacado Minerals", 0.25m);
        await InAsync(s.One.Id, "Caprock Ridge Energy", 0.625m, "Operator");
        await InAsync(far.Id, "Dry Fork Partners LP", 0.5m);
        return s;
    }

    [Fact]
    public async Task Production_against_target_is_gross_or_net_with_percents_from_sums()
    {
        var tenant = await NewTenantAsync("rnt-against");
        await InTenantAsync(tenant, SeedReportsAsync);
        await InTenantAsync(tenant, async () =>
        {
            var keys = new[] { "well", "days", "noTarget", "oil", "oilTarget", "oilDiff", "oilPct", "water", "waterTarget", "waterPct", "gasTarget" };
            var gross = await RunAsync("production-against-target", Month);
            (gross.Info.Group, gross.Info.GroupLabel).ShouldBe((ReportGroup.WellProduction, "Lease"));
            gross.Groups.Select(x => x.Heading).ShouldBe(new[] { "Arroyo State", "Bluff Unit" });
            Rows(gross, keys).ShouldBe(new[]
            {
                // The same figures as the well's own tab.
                new object?[] { "1", 8, 0, 27m, 44m, -17m, 61.4m, 83m, 136m, 61m, null },
                new object?[] { "2", 8, 4, 10.8m, 12m, -1.2m, 90m, null, null, null, null },
                new object?[] { "1", 3, 0, 12m, 15m, -3m, 80m, null, null, null, null }
            });
            gross.Groups[0].Subtotals![Col(gross, "oil")].ShouldBe(37.80m);
            // 37.80 of 56.00, not the average of 61.4 and 90.0.
            gross.Groups[0].Subtotals![Col(gross, "oilPct")].ShouldBe(67.5m);
            (gross.Totals![Col(gross, "oil")], gross.Totals[Col(gross, "oilTarget")], gross.Totals[Col(gross, "oilDiff")], gross.Totals[Col(gross, "oilPct")])
                .ShouldBe((49.80m, 71.00m, -21.20m, 70.1m));
            gross.Notes.ShouldBeEmpty();

            var net = await RunAsync("production-against-target", x => { Month(x); x.Option = "net"; });
            Rows(net, keys).ShouldBe(new[]
            {
                new object?[] { "1", 8, 0, 22.28m, 36.3m, -14.03m, 61.4m, 83m, 136m, 61m, null },
                // No interest entered: blank, never the gross figure and never nothing.
                new object?[] { "2", 8, 4, null, null, null, null, null, null, null, null },
                new object?[] { "1", 3, 0, 6m, 7.5m, -1.5m, 80m, null, null, null, null }
            });
            (net.Totals![Col(net, "oil")], net.Totals[Col(net, "oilTarget")], net.Totals[Col(net, "oilDiff")], net.Totals[Col(net, "oilPct")])
                .ShouldBe((28.28m, 43.80m, -15.53m, 64.6m));
            net.Notes.ShouldBe(new[] { LeftOut });

            // A range with no targeted day has no rows; a filter narrows it.
            (await RunAsync("production-against-target", x => (x.From, x.To) = (LastMonth(4), LastMonth(5)))).RowCount.ShouldBe(0);
            Rows(await RunAsync("production-against-target", x => (x.From, x.To) = (LastMonth(1), LastMonth(3))), "well", "days", "oil", "oilTarget")
                .ShouldBe(new[] { new object?[] { "1", 3, 16.2m, 16.5m }, new object?[] { "1", 3, 12m, 15m } });
        });
    }

    [Fact]
    public async Task Net_production_monthly_lists_gross_beside_net_with_the_interests_used()
    {
        var tenant = await NewTenantAsync("rnt-monthly");
        await InTenantAsync(tenant, async () =>
        {
            var site = await SeedReportsAsync();
            var result = await RunAsync("net-production-monthly", Month);
            Rows(result, "month", "well", "oil", "netOil", "gas", "netGas", "water", "netWater", "wi", "nriOil", "nriGas").ShouldBe(new[]
            {
                new object?[] { LastMonth(1), "1", 27m, 22.28m, 55m, 45.38m, 83m, 83m, 100m, 82.5m, 82.5m },
                new object?[] { LastMonth(1), "2", 21.6m, null, 44m, null, 66.4m, null, null, null, null },
                new object?[] { LastMonth(1), "1", 12m, 6m, 0m, 0m, 0m, 0m, 50m, 50m, 50m }
            });
            (result.Totals![Col(result, "oil")], result.Totals[Col(result, "netOil")], result.Totals[Col(result, "netGas")], result.Totals[Col(result, "netWater")])
                .ShouldBe((60.60m, 28.28m, 45.38m, 83.00m));
            result.Totals[Col(result, "wi")].ShouldBeNull();
            result.Notes.ShouldBe(new[] { LeftOut });

            // The month's net is what the well's own tab says.
            (await GetRequiredService<IProductionAppService>().GetForWellAsync(site.One.Id)).Months.Single(x => x.Month == LastMonth(1).ToString("yyyy-MM")).NetOil.ShouldBe(22.28m);
        });
    }

    [Fact]
    public async Task Targets_and_missing_targets_follow_the_periods()
    {
        var tenant = await NewTenantAsync("rnt-targets");
        await InTenantAsync(tenant, async () =>
        {
            var site = await SeedReportsAsync();
            var targets = await RunAsync("targets", Month);
            Rows(targets, "well", "from", "to", "oil", "water", "gas").ShouldBe(new[]
            {
                new object?[] { "1", LastMonth(1), null, 5.5m, 17m, null }, new object?[] { "2", LastMonth(7), null, 3m, null, null },
                new object?[] { "1", LastMonth(1), null, 5m, null, null }
            });
            (await RunAsync("targets", x => (x.From, x.To) = (LastMonth(0), LastMonth(0)))).RowCount.ShouldBe(0);
            // In force on some day of the range, however little of it.
            Rows(await RunAsync("targets", x => (x.From, x.To) = (LastMonth(-5), LastMonth(1))), "well").Length.ShouldBe(2);

            // Well 2 was producing with no target until the 7th: its run crosses the month's start as one run.
            // The other two were producing before their targets began on the 1st.
            var missing = await RunAsync("missing-targets", x => (x.From, x.To) = (LastMonth(-2), LastMonth(10)));
            Rows(missing, "well", "from", "to", "days").ShouldBe(new[]
            {
                new object?[] { "1", LastMonth(-2), LastMonth(0), 3 }, new object?[] { "2", LastMonth(-2), LastMonth(6), 9 },
                new object?[] { "1", LastMonth(-2), LastMonth(0), 3 }
            });
            missing.Totals![Col(missing, "days")].ShouldBe(15L);

            // Every producing well: the one that has never had a target is listed too. Well 1 was shut in for three days with a target: not missing.
            missing = await RunAsync("missing-targets", x => { (x.From, x.To) = (LastMonth(1), LastMonth(10)); x.Option = "all"; });
            Rows(missing, "well", "from", "to", "days").ShouldBe(new[]
            {
                new object?[] { "2", LastMonth(1), LastMonth(6), 6 }, new object?[] { "3", LastMonth(1), LastMonth(10), 10 }
            });

            // A gap between two targets is a run of its own, and days after today are not missing yet.
            await Targets.AddToCompletionAsync(site.C2.Id, new SaveTargetDto { From = LastMonth(2), To = LastMonth(3), Oil = 1m });
            missing = await RunAsync("missing-targets", x => (x.From, x.To) = (LastMonth(1), Today.AddDays(30)));
            Rows(missing, "from", "to", "days").ShouldBe(new[] { new object?[] { LastMonth(1), LastMonth(1), 1 }, new object?[] { LastMonth(4), LastMonth(6), 3 } });
        });
    }

    [Fact]
    public async Task Interests_and_partners_by_well_list_what_is_entered()
    {
        var tenant = await NewTenantAsync("rnt-interests");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedReportsAsync();
            var interests = await RunAsync("interests");
            (interests.Info.Group, interests.Info.Dates).ShouldBe((ReportGroup.Wells, ReportDates.AsOf));
            var first = (await CompletionAsync(s.C1.Id)).Assignments.Min(x => x.EffectiveDate);
            Rows(interests, "well", "status", "wi", "nriOil", "nriGas", "partners").ShouldBe(new[]
            {
                new object?[] { "1", "Active", 100m, 82.5m, 82.5m, 2 }, new object?[] { "2", "Active", null, null, null, 0 },
                new object?[] { "3", "Active", null, null, null, 0 }, new object?[] { "1", "Active", 50m, 50m, 50m, 1 }
            });
            // Since when: the date of the entry in force, blank where there is none.
            Column(interests, "since").Take(2).ShouldBe(new object?[] { first, null });

            // Well 1's interests changed on the 7th of last month; it was shut in from the 6th to the 8th.
            await SetInterestsAsync(s.C1, 0.6m, 0.5m, 0.5m, LastMonth(7));
            async Task<object?[]> AsOfAsync(DateOnly day) =>
                Rows(await RunAsync("interests", x => x.To = day), "well", "status", "wi", "nriOil", "since")[0];
            (await AsOfAsync(LastMonth(5))).ShouldBe(new object?[] { "1", "Active", 100m, 82.5m, first });
            (await AsOfAsync(LastMonth(6))).ShouldBe(new object?[] { "1", "Shut-in", 100m, 82.5m, first });
            (await AsOfAsync(LastMonth(7))).ShouldBe(new object?[] { "1", "Shut-in", 60m, 50m, LastMonth(7) });
            (await AsOfAsync(Today)).ShouldBe(new object?[] { "1", "Active", 60m, 50m, LastMonth(7) });
            // Before the completion's first entry there is nothing to show for it.
            (await AsOfAsync(first.AddDays(-1))).Skip(2).ShouldBe(new object?[] { null, null, null });

            // The net reports say when the interests changed inside what they cover.
            Column(await RunAsync("net-production-monthly", Month), "interestChanged").Take(2).ShouldBe(new object?[] { LastMonth(7), null });
            Column(await RunAsync("production-against-target", x => { Month(x); x.Option = "net"; }), "interestChanged")[0].ShouldBe(LastMonth(7));
            Column(await RunAsync("production-against-target", x => (x.From, x.To) = (LastMonth(8), LastMonth(10))), "interestChanged")[0].ShouldBeNull();

            var partners = await RunAsync("partners-by-well");
            Lines(partners).ShouldBe(new[]
            {
                "Arroyo State | 1 | Caprock Ridge Energy | 62.5 | Operator", "Arroyo State | 1 | Llano Estacado Minerals | 25 | ", "Bluff Unit | 1 | Dry Fork Partners LP | 50 | "
            });
        });
    }

    [Fact]
    public async Task The_reports_keep_to_permissions_and_to_what_the_user_can_see()
    {
        var tenant = await NewTenantAsync("rnt-access");
        await InTenantAsync(tenant, async () =>
        {
            var s = await SeedReportsAsync();
            using (Permissions.Deny(WellStrapPermissions.Production.Default))
            {
                var listed = (await Reports.GetListAsync()).Select(x => x.Key).ToList();
                listed.ShouldContain("interests");
                listed.ShouldContain("partners-by-well");
                foreach (var key in Production)
                {
                    listed.ShouldNotContain(key);
                    await Should.ThrowAsync<AbpAuthorizationException>(() => RunAsync(key, Month));
                }
            }

            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, s.B.RouteId));
            await AsUserAsync(user, async () =>
            {
                var against = await RunAsync("production-against-target", Month);
                against.Groups.Select(x => x.Heading).ShouldBe(new[] { "Arroyo State" });
                against.Totals![Col(against, "oil")].ShouldBe(37.80m);
                var monthly = await RunAsync("net-production-monthly", Month);
                (monthly.Totals![Col(monthly, "oil")], monthly.Totals[Col(monthly, "netOil")]).ShouldBe((48.60m, 22.28m));
                (await RunAsync("targets", Month)).RowCount.ShouldBe(2);
                (await RunAsync("interests")).RowCount.ShouldBe(3);
                Lines(await RunAsync("partners-by-well")).ShouldAllBe(x => x.StartsWith("Arroyo State"));
                (await RunAsync("missing-targets", x => { Month(x); x.Option = "all"; })).Groups.Select(x => x.Heading).ShouldBe(new[] { "Arroyo State" });
            });
        });
    }
}
