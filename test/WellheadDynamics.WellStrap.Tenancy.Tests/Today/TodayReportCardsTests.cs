using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Permissions;
using WellheadDynamics.WellStrap.Production;
using WellheadDynamics.WellStrap.PumpingUnits;
using WellheadDynamics.WellStrap.Reports;
using WellheadDynamics.WellStrap.Today;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Today;

/// <summary>
/// The Today page's answer, and the three cards made from the rows of the report each leads to:
/// under target, pumping units due, failed again.
/// </summary>
public class TodayReportCardsTests : TodayTestBase
{
    private static int Col(ReportResultDto result, string key) => result.Info.Columns.FindIndex(x => x.Key == key);

    [Fact]
    public async Task The_answer_says_the_day_the_limits_and_the_cards_in_their_order()
    {
        var tenant = await NewTenantAsync("td-answer");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            await AddWellAsync(b, "1");
            await AddWellAsync(b, "2");
            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 3, DaysBetweenTests = 45, PercentUnderTarget = 10 });

            var today = await Service.GetAsync();

            today.Date.ShouldBe(Today);
            today.WorkedOutAtText.ShouldNotBeNullOrWhiteSpace();
            (today.Limits.DaysDown, today.Limits.DaysBetweenTests, today.Limits.PercentUnderTarget).ShouldBe((3, 45, 10));
            today.Wells.ShouldBe(2);
            today.Cards.Select(x => x.Key).ShouldBe(new[] { "down-now", "no-gauge", "tests-overdue", "under-target", "units-due", "failed-again" });
            today.Things.ShouldBe(today.Cards.Sum(x => x.Count));
            today.MayRunReports.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task The_host_side_has_no_Today()
    {
        (await Should.ThrowAsync<BusinessException>(() => Service.GetAsync())).Code.ShouldBe("WellStrap:Today:TenantOnly");
    }

    [Fact]
    public async Task A_card_is_there_only_for_someone_who_may_see_what_it_counts()
    {
        var tenant = await NewTenantAsync("td-cards");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            await AddWellAsync(b, "1");

            using (Permissions.Deny(WellStrapPermissions.Production.Default))
            {
                (await Service.GetAsync()).Cards.Select(x => x.Key).ShouldBe(new[] { "down-now", "no-gauge", "tests-overdue", "units-due", "failed-again" });
            }

            using (Permissions.Deny(WellStrapPermissions.Gauging.Default, WellStrapPermissions.Production.Default))
            {
                (await Service.GetAsync()).Cards.Select(x => x.Key).ShouldBe(new[] { "down-now", "units-due", "failed-again" });
            }

            using (Permissions.Deny(WellStrapPermissions.Wells.Default))
            {
                (await Service.GetAsync()).Cards.Select(x => x.Key).ShouldBe(new[] { "no-gauge", "tests-overdue", "under-target" });
            }

            using (Permissions.Deny(WellStrapPermissions.Wells.Default, WellStrapPermissions.Gauging.Default, WellStrapPermissions.Production.Default))
            {
                var none = await Service.GetAsync();
                (none.Cards.Count, none.Things).ShouldBe((0, 0));
            }

            // The cards need no leave to run reports; only the way to the full report does.
            using (Permissions.Deny(WellStrapPermissions.Reports))
            {
                var without = await Service.GetAsync();
                without.Cards.Count.ShouldBe(6);
                without.MayRunReports.ShouldBeFalse();
            }
        });
    }

    /// <summary>
    /// Three wells share a battery that made 24 bbl a day for the seven days to yesterday: 8 each.
    /// Against targets of 10, 10.2 and 16 they are 20%, 22% (21.6) and 50% under.
    /// </summary>
    [Fact]
    public async Task Under_target_lists_what_is_more_than_the_limit_under_over_seven_days()
    {
        var tenant = await NewTenantAsync("td-target");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var wells = new[] { await AddWellAsync(b, "1"), await AddWellAsync(b, "2"), await AddWellAsync(b, "3"), await AddWellAsync(b, "4") };
            foreach (var (_, completion) in wells)
            {
                await TestAsync(completion, 20, 1m);
            }

            // The fourth well is shut in throughout, so the battery's oil is the other three's.
            await ChangeAsync(wells[3].Item2, 19, b.ActiveValues with { StatusId = b.ShutIn });
            for (var ago = 8; ago >= 1; ago--)
            {
                await DirectAsync(b.BatteryId, ago, 24m, 0, 0);
            }

            var targets = GetRequiredService<ITargetsAppService>();
            await targets.AddToCompletionAsync(wells[0].Item2.Id, new SaveTargetDto { From = Day(30), Oil = 10m });
            await targets.AddToCompletionAsync(wells[1].Item2.Id, new SaveTargetDto { From = Day(30), Oil = 10.2m });
            await targets.AddToCompletionAsync(wells[2].Item2.Id, new SaveTargetDto { From = Day(30), Oil = 16m });

            var card = await CardAsync("under-target");

            // Exactly 20% under is not more than 20%. Most under first.
            Lines(card).ShouldBe(new[] { "Arroyo State # 3 | 56 of 112 bbl · 50% under", "Arroyo State # 2 | 56 of 71 bbl · 22% under" });
            card.Count.ShouldBe(2);
            (card.From, card.To).ShouldBe((Day(7), Day(1)));
            card.Lines.Select(x => x.WellId).ShouldBe(new Guid?[] { wells[2].Item1.Id, wells[1].Item1.Id });

            // The same wells the report gives for the same seven days.
            var report = await RunAsync("production-against-target", x => (x.From, x.To, x.Option) = (Day(7), Day(1), "gross"));
            var rows = report.Groups.SelectMany(x => x.Rows).ToList();
            rows.Count.ShouldBe(3);
            rows.Count(x => (decimal)x.Cells[Col(report, "oilTarget")]! > 0
                            && Math.Round(((decimal)x.Cells[Col(report, "oilTarget")]! - (decimal)x.Cells[Col(report, "oil")]!) / (decimal)x.Cells[Col(report, "oilTarget")]! * 100) > 20)
                .ShouldBe(card.Count);

            // The tenant's own limit decides.
            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 7, DaysBetweenTests = 90, PercentUnderTarget = 19 });
            (await CardAsync("under-target")).Count.ShouldBe(3);
            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 7, DaysBetweenTests = 90, PercentUnderTarget = 49 });
            (await CardAsync("under-target")).Count.ShouldBe(1);
            await Service.UpdateLimitsAsync(new TodayLimitsDto { DaysDown = 7, DaysBetweenTests = 90, PercentUnderTarget = 50 });
            (await CardAsync("under-target")).Count.ShouldBe(0);
        });
    }

    [Fact]
    public async Task Under_target_is_empty_when_the_week_has_no_production_yet()
    {
        var tenant = await NewTenantAsync("td-noalloc");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var (_, completion) = await AddWellAsync(b, "1");
            await GetRequiredService<ITargetsAppService>().AddToCompletionAsync(completion.Id, new SaveTargetDto { From = Day(30), Oil = 10m });

            var card = await CardAsync("under-target");

            (card.Count, card.Lines.Count).ShouldBe((0, 0));
        });
    }

    [Fact]
    public async Task Pumping_units_due_lists_units_due_on_or_before_today()
    {
        var tenant = await NewTenantAsync("td-units");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var months = PumpingUnitConsts.DefaultIntervalMonths;
            var long_ = await AddWellAsync(b, "1");
            var today = await AddWellAsync(b, "2");
            var tomorrow = await AddWellAsync(b, "3");
            var yesterday = await AddWellAsync(b, "4");
            await SetUnitAsync(long_.Item1, long_.Item2, Today.AddMonths(-months).AddDays(-40));
            await SetUnitAsync(today.Item1, today.Item2, Today.AddMonths(-months));
            await SetUnitAsync(tomorrow.Item1, tomorrow.Item2, Today.AddDays(1).AddMonths(-months));
            await SetUnitAsync(yesterday.Item1, yesterday.Item2, Today.AddDays(-1).AddMonths(-months));
            DateOnly Due(int daysBack) => Today.AddMonths(-months).AddDays(-daysBack).AddMonths(months);
            // Month ends can move a due date by a day or two; the test asks the rule what it gave.
            Due(0).ShouldBe(Today);

            var card = await CardAsync("units-due");

            card.Count.ShouldBe(3);
            var over = Today.DayNumber - Due(40).DayNumber;
            Lines(card).ShouldBe(new[]
            {
                $"Arroyo State # 1 | due {Due(40):MMM d} · {over} days over",
                $"Arroyo State # 4 | due {Today.AddDays(-1).AddMonths(-months).AddMonths(months):MMM d} · {Today.DayNumber - Today.AddDays(-1).AddMonths(-months).AddMonths(months).DayNumber} day over".Replace(" 1 day over", " 1 day over"),
                "Arroyo State # 2 | due today"
            });
            card.Lines[0].WellId.ShouldBe(long_.Item1.Id);

            var report = await RunAsync("pumping-units-due", x => x.To = Today);
            report.Groups.Sum(x => x.Rows.Count).ShouldBe(card.Count);
        });
    }

    [Fact]
    public async Task Failed_again_lists_a_last_failure_in_thirty_days_within_ninety_of_the_one_before()
    {
        var tenant = await NewTenantAsync("td-again");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var soon = (await AddWellAsync(b, "1")).well;
            var ninety = (await AddWellAsync(b, "2")).well;
            var stale = (await AddWellAsync(b, "3")).well;
            var once = (await AddWellAsync(b, "4")).well;
            var edge = (await AddWellAsync(b, "5")).well;
            await FailAsync(soon, 10, "Rods", "Corrosion");
            await FailAsync(soon, 99, "Rods", "Wear");
            await FailAsync(ninety, 10, "Pump", "Wear");
            await FailAsync(ninety, 100, "Pump", "Wear");
            // Thirty days counting today: the 29th day back is in, the 30th is not.
            await FailAsync(stale, 30, "Tubing", "Wear");
            await FailAsync(stale, 40, "Tubing", "Wear");
            await FailAsync(once, 5, "Pump", null);
            await FailAsync(edge, 29, null, "Scale");
            await FailAsync(edge, 35, "Tubing", "Wear");

            var card = await CardAsync("failed-again");

            // The latest failure first.
            Lines(card).ShouldBe(new[]
            {
                "Arroyo State # 1 · Rods, corrosion | 89 days after the one before",
                "Arroyo State # 5 · Scale | 6 days after the one before"
            });
            card.Count.ShouldBe(2);
            (card.From, card.To).ShouldBe((Day(29), Today));

            var report = await RunAsync("failure-frequency", x => (x.From, x.To) = (Day(29), Today));
            report.Groups.SelectMany(x => x.Rows).Count(x => x.Note != null).ShouldBe(card.Count);
        });
    }

    [Fact]
    public async Task A_card_shows_five_and_counts_them_all()
    {
        var tenant = await NewTenantAsync("td-five");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            for (var n = 1; n <= 7; n++)
            {
                var well = (await AddWellAsync(b, n.ToString())).well;
                await FailAsync(well, n, "Rods", "Wear");
                await FailAsync(well, n + 20, "Rods", "Wear");
            }

            var card = await CardAsync("failed-again");

            (card.Count, card.Lines.Count, card.More).ShouldBe((7, 5, 2));
            card.Lines.Select(x => x.Name).ShouldBe(Enumerable.Range(1, 5).Select(n => $"Arroyo State # {n}"));
            (await Service.GetAsync()).Things.ShouldBeGreaterThanOrEqualTo(7);
        });
    }
}
