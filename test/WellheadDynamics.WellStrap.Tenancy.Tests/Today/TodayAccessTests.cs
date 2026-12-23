using System;
using System.Linq;
using System.Threading.Tasks;
using Shouldly;
using WellheadDynamics.WellStrap.Access;
using WellheadDynamics.WellStrap.Wells;
using Xunit;

namespace WellheadDynamics.WellStrap.Tenancy.Today;

/// <summary>Today counts things and names wells, so it must keep to the wells the person may see.</summary>
public class TodayAccessTests : TodayTestBase
{
    [Fact]
    public async Task Today_counts_only_the_wells_the_user_can_see()
    {
        var tenant = await NewTenantAsync("td-access");
        await InTenantAsync(tenant, async () =>
        {
            var b = await SeedBasicsAsync();
            var mine = await AddWellAsync(b, "1");
            var theirs = await AddWellAsync(b, "1", On(b, b.Active, place: 2), leaseId: b.Lease2Id);
            foreach (var (well, completion) in new[] { mine, theirs })
            {
                await FailAsync(well, 3, "Rods", "Wear");
                await FailAsync(well, 20, "Rods", "Wear");
                await SetUnitAsync(well, completion, Today.AddYears(-3));
                await Events.CreateAsync(well, new WellEventValues(WellEventCategory.Surface, "Down", DownFrom: DateTime.Now.AddDays(-2)));
            }

            var everything = await Service.GetAsync();
            everything.Wells.ShouldBe(2);
            foreach (var key in new[] { "down-now", "units-due", "failed-again", "tests-overdue" })
            {
                everything.Cards.Single(x => x.Key == key).Count.ShouldBe(2, key);
            }

            var user = Guid.NewGuid();
            await LimitAsync(user, (AccessKind.Route, b.RouteId));
            await AsUserAsync(user, async () =>
            {
                var today = await Service.GetAsync();
                today.Wells.ShouldBe(1);
                today.Cards.Count.ShouldBe(6);
                foreach (var card in today.Cards)
                {
                    card.Count.ShouldBeLessThanOrEqualTo(1, card.Key);
                    card.Lines.ShouldAllBe(x => x.WellId == null || x.WellId == mine.well.Id, card.Key);
                    card.Lines.ShouldAllBe(x => !x.Name.StartsWith("Bluff Unit"), card.Key);
                }

                foreach (var key in new[] { "down-now", "units-due", "failed-again", "tests-overdue" })
                {
                    today.Cards.Single(x => x.Key == key).Count.ShouldBe(1, key);
                }
            });

            var nobody = Guid.NewGuid();
            await LimitAsync(nobody);
            await AsUserAsync(nobody, async () =>
            {
                var today = await Service.GetAsync();
                (today.Wells, today.Things, today.Cards.Count).ShouldBe((0, 0, 6));
                today.Cards.ShouldAllBe(x => x.Count == 0 && x.Lines.Count == 0);
            });
        });
    }
}
