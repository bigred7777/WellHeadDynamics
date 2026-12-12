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

/// <summary>
/// Two wells on one battery for the first ten days of last month. Well 1 tests 5.40 oil, 16.60 water and
/// 11 gas; well 2 half that. Days 4 and 5 are not gauged. Well 1 is shut in on days 6 to 8, when the
/// battery makes only well 2's share. Well 1 is 100% working and 82.5% net with a target of 5.5 oil and
/// 17 water from the 1st; well 2 has no interests and a target of 3 oil from the 7th.
/// </summary>
public abstract class NetTestBase : ReportTestBase
{
    protected IProductionAppService Production => GetRequiredService<IProductionAppService>();
    protected ITargetsAppService Targets => GetRequiredService<ITargetsAppService>();
    protected static DateOnly LastMonth(int day) => new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1).AddDays(day - 1);
    protected static string Month => LastMonth(1).ToString("yyyy-MM");
    protected static int Ago(DateOnly date) => Today.DayNumber - date.DayNumber;

    protected record Site(Basics B, Well One, Completion C1, Well Two, Completion C2);

    protected async Task<Site> SeedAsync()
    {
        var b = await SeedBasicsAsync();
        var (one, c1) = await AddWellAsync(b, "1");
        var (two, c2) = await AddWellAsync(b, "2");
        await SetInterestsAsync(c1, 1m, 0.825m, 0.825m);
        await TestAsync(c1, Ago(LastMonth(1)), 5.40m, 16.60m, 11);
        await TestAsync(c2, Ago(LastMonth(1)), 2.70m, 8.30m, 5.5m);
        await ChangeAsync(c1, Ago(LastMonth(6)), b.ActiveValues with { StatusId = b.ShutIn });
        await ChangeAsync(c1, Ago(LastMonth(9)), b.ActiveValues);
        foreach (var day in new[] { 1, 2, 3, 6, 7, 8, 9, 10 })
        {
            var down = day is >= 6 and <= 8;
            await DirectAsync(b.BatteryId, Ago(LastMonth(day)), down ? 2.70m : 8.10m, down ? 8.30m : 24.90m, down ? 5.5m : 16.5m);
        }

        await Targets.AddToCompletionAsync(c1.Id, new SaveTargetDto { From = LastMonth(1), Oil = 5.5m, Water = 17m });
        await Targets.AddToCompletionAsync(c2.Id, new SaveTargetDto { From = LastMonth(7), Oil = 3m });
        return new Site(b, one, c1, two, c2);
    }

}
